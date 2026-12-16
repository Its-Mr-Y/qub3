// Self-staged disposable authoritative station integration. Run with Node24; no live data or test hooks.
'use strict';
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const net = require('node:net');
const { spawn } = require('node:child_process');
const { createRequire } = require('node:module');
const assert = require('node:assert/strict');
const SOURCE = process.env.QUB3_SOURCE || path.resolve(__dirname, '../..');
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-station-review-'));
const stage = path.join(root, 'source');
fs.mkdirSync(stage);
// Equivalent source staging to test-support/run.cjs: server runs only from a disposable directory.
for (const e of fs.readdirSync(SOURCE, { withFileTypes: true }))
  if (e.isFile() && (/\.(?:c?js)$/.test(e.name) || e.name === 'package.json'))
    fs.copyFileSync(path.join(SOURCE, e.name), path.join(stage, e.name));
fs.mkdirSync(path.join(stage, 'public'));
fs.copyFileSync(path.join(SOURCE, 'public', 'index.html'), path.join(stage, 'public', 'index.html'));
// Server imports the public MMO source modules; stage code only, never persistent data.
fs.cpSync(path.join(SOURCE, 'mmo'), path.join(stage, 'mmo'), {
  recursive: true,
  filter: file => fs.statSync(file).isDirectory() || /\.(?:c?js)$/.test(file),
});
fs.cpSync(path.join(SOURCE, 'test-support'), path.join(stage, 'test-support'), { recursive: true });
fs.symlinkSync(
  path.join(SOURCE, 'node_modules'),
  path.join(stage, 'node_modules'),
  process.platform === 'win32' ? 'junction' : 'dir',
);
const fromStage = createRequire(path.join(stage, 'server.js'));
const WebSocket = fromStage('ws');
const T = fromStage('three');
const S = fromStage('./shared.js')(T);
const N = fromStage('./native-protocol.cjs');
const { isolatedEnvironment } = fromStage('./test-support/environment.cjs');
const data = path.join(root, 'data', 'qub3.json');
const ledger = path.join(root, 'data', 'ledger.jsonl');
const env = {
  ...isolatedEnvironment(process.env, root),
  HOST: '127.0.0.1',
  QUB3_DATA: data,
  QUB3_LEDGER: ledger,
  QUB3_ALLOW_FRESH: '1',
  QUB3_ACCOUNTS: 'on',
  QUB3_NATIVE: '1',
  QUB3_TEST: '0',
  QUB3_PLAY_PASS: 'station-disposable-only',
  STEAM_KEY: '',
  REQUIRE_STEAM: '',
  QUB3_MONITOR_USERS: '',
  QUB3_SMTP_HOST: '',
};
const delay = ms => new Promise(r => setTimeout(r, ms));
const sockets = [],
  trace = [];
let actorSequence = 0;
let server,
  log = '',
  base;
async function port() {
  const s = net.createServer();
  await new Promise((resolve, reject) => s.once('error', reject).listen(0, '127.0.0.1', resolve));
  const n = s.address().port;
  await new Promise(r => s.close(r));
  return n;
}
async function wait(fn, ms = 10000) {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    const value = fn();
    if (value) return value;
    await delay(20);
  }
  throw Error('Timed out waiting for server response; log tail: ' + log.slice(-900));
}
async function start() {
  env.PORT = String(await port());
  env.ADMIN_PORT = String(await port());
  base = 'http://127.0.0.1:' + env.PORT;
  log = '';
  // Windows kill('SIGTERM') terminates Node without running its save handler.
  // Use the fixture's private IPC channel to invoke the real shutdown path.
  const windows = process.platform === 'win32';
  const args = windows
    ? ['-e', "require('./server.js'); process.once('disconnect', () => process.emit('SIGTERM'));"]
    : ['server.js'];
  server = spawn(process.execPath, args, {
    cwd: stage,
    env,
    stdio: windows ? ['ignore', 'pipe', 'pipe', 'ipc'] : ['ignore', 'pipe', 'pipe'],
  });
  server.stdout.on('data', b => {
    log += b;
  });
  server.stderr.on('data', b => {
    log += b;
  });
  await wait(() => log.includes('QUB3 server on'), 25000);
}
async function stop() {
  for (const o of sockets) o.ws.terminate();
  if (server && server.exitCode === null) {
    const exited = new Promise(r => server.once('exit', r));
    if (server.connected) server.disconnect();
    else server.kill('SIGTERM');
    const timer = setTimeout(() => server?.kill('SIGKILL'), 10000);
    const code = await exited;
    clearTimeout(timer);
    assert.equal(code, 0, 'disposable station server must flush saves and shut down cleanly');
  }
  server = null;
}
async function account(op, body, cookie) {
  const r = await fetch(base + '/api/account/' + op, {
    method: 'POST',
    headers: { 'content-type': 'application/json', ...(cookie ? { cookie } : {}) },
    body: JSON.stringify(body),
  });
  return { status: r.status, cookie: r.headers.get('set-cookie')?.split(';')[0], body: await r.json() };
}
async function connect(cookie, minor) {
  const ws = new WebSocket(base.replace('http', 'ws') + '/ws', { headers: { cookie } });
  const actor = 'synthetic-client-' + ++actorSequence;
  const o = {
    ws,
    messages: [],
    send(msg) {
      if (msg.t !== 'in') trace.push({ actor, direction: 'client', message: msg });
      ws.send(JSON.stringify(msg));
    },
    since(index, type) {
      return this.messages.slice(index).find(m => m.t === type);
    },
  };
  sockets.push(o);
  ws.on('message', raw => {
    const message = JSON.parse(raw);
    o.messages.push(message);
    if (['welcome', 'cg', 'prof', 'orderBook', 'note', 'liveryEquipped'].includes(message.t))
      trace.push({ actor, direction: 'server', message });
  });
  ws.on('error', () => {});
  await wait(() => ws.readyState === 1);
  o.send({ t: 'hello', ...(minor === null ? {} : { protocol: { name: 'qub3-native', major: 1, minor } }) });
  o.welcome = await wait(() => o.messages.find(m => m.t === 'welcome' || m.t === 'refused'));
  assert.equal(o.welcome.t, 'welcome', JSON.stringify(o.welcome));
  return o;
}
async function request(o, message, type) {
  const index = o.messages.length;
  o.send(message);
  return wait(() => o.since(index, type));
}
async function denied(o, message, phrase) {
  const before = o.messages.length;
  o.send(message);
  const m = await wait(() => o.messages.slice(before).find(x => x.t === 'note' && x.msg.includes(phrase)));
  assert.match(m.msg, new RegExp(phrase));
}
async function flyToDock(o) {
  o.send({ t: 'sector', s: 'hub' });
  await wait(() => o.messages.find(m => m.t === 'match'));
  await wait(() => o.messages.find(m => m.t === 'm'));
  let seq = 0;
  // The station now docks on six orbiting discs, not the retired static ring.
  // Choose the closest physical deck, then follow shared authoritative orbit position/velocity.
  const position = new T.Vector3(...[...o.messages].reverse().find(x => x.t === 'm').p);
  const clock = () => (Date.now() % 86400000) / 1000;
  let disc = 0,
    closest = Infinity;
  for (let i = 0; i < 6; i++) {
    const d = S.hubDiscPos(i, clock());
    const distance = position.distanceTo(new T.Vector3(d.x, d.y, d.z));
    if (distance < closest) {
      closest = distance;
      disc = i;
    }
  }
  const deadline = performance.now() + 60000;
  let nextInput = performance.now();
  while (performance.now() < deadline) {
    const m = [...o.messages].reverse().find(x => x.t === 'm');
    if (m.park > 0) return m;
    const time = clock(),
      deck = S.hubDiscPos(disc, time),
      drift = S.hubDiscVel(disc, time);
    // Fly to the same clear berth as the native protocol suite, above the deck
    // and away from the central spire. The server still decides when to dock.
    const outward = new T.Vector3(deck.x, 0, deck.z).normalize().multiplyScalar(100);
    const target = new T.Vector3(deck.x, deck.y + 24, deck.z).add(outward);
    const velocity = target
      .clone()
      .sub(new T.Vector3(...m.p))
      .multiplyScalar(0.5)
      .clampLength(0, 65)
      .add(new T.Vector3(drift.x, drift.y, drift.z))
      .applyQuaternion(new T.Quaternion(...m.q).invert());
    const clamp = (v, low = -1) => Math.max(low, Math.min(1, v));
    o.send({
      t: 'in',
      sp: m.sp,
      c: [
        [
          ++seq,
          0,
          0,
          0,
          clamp(velocity.x / (m.nativeFlight.speed * 0.7)),
          clamp(velocity.y / (m.nativeFlight.speed * 0.7)),
          clamp(-velocity.z / m.nativeFlight.speed, -0.35),
          false,
          256,
        ],
      ],
    });
    // A 17 ms Windows timer may sleep 31 ms. Pace at the authoritative step
    // and allow at most one catch-up input following a slow timer.
    nextInput = Math.max(nextInput + S.STEP * 1000, performance.now());
    await delay(Math.max(1, nextInput - performance.now()));
  }
  const last = [...o.messages].reverse().find(x => x.t === 'm');
  assert.fail(
    'Native physical approach must reach a moving Hub docking disc: ' +
      JSON.stringify({
        p: last.p,
        v: last.v,
        gd: last.gd,
        park: last.park,
        ack: last.ack,
        seq,
        hp: last.hp,
        q: last.q,
        log: log.slice(-400),
      }),
  );
}
async function main() {
  // Precondition on negotiated capability; do not silently pass 1.1 as 1.2.
  assert.equal(
    N.negotiate({ name: N.NAME, major: 1, minor: 2 }, true).protocol.minor,
    2,
    'Source has not implemented hub-services 1.2 yet',
  );
  assert.ok(N.negotiate({ name: N.NAME, major: 1, minor: 2 }, true).protocol.features.includes('hub-services'));
  await start();
  const signup = await account('signup', {
    user: 'stationfixture',
    name: 'Station Fixture',
    pass: 'fixture-station-password',
    invite: env.QUB3_PLAY_PASS,
  });
  assert.equal(signup.status, 200, JSON.stringify(signup.body));
  const sellerSignup = await account('signup', {
    user: 'sellerfixture',
    name: 'Seller Fixture',
    pass: 'fixture-seller-password',
    invite: env.QUB3_PLAY_PASS,
  });
  assert.equal(sellerSignup.status, 200, JSON.stringify(sellerSignup.body));
  await stop();
  // Source-based fixture: start with the actual account-created pilot and S.VAULT_KEYS/REFINE;
  // edit ONLY this disposable copy, before the process starts. No test hooks or player saves.
  const db = JSON.parse(fs.readFileSync(data, 'utf8'));
  const pilots = Object.values(db.players);
  assert.equal(pilots.length, 2);
  const pilot = pilots.find(p => p.callsign === 'Station Fixture');
  const sellerPilot = pilots.find(p => p.callsign === 'Seller Fixture');
  assert.ok(pilot && sellerPilot);
  const ore = S.REFINE.plate.from;
  assert.ok(S.VAULT_KEYS.includes(ore));
  pilot.cargo[ore] = S.REFINE.plate.n * 3;
  pilot.cargo.scrap = 2;
  pilot.credits = 5000;
  sellerPilot.vault[ore] = 4;
  sellerPilot.credits = 100;
  fs.writeFileSync(data, JSON.stringify(db));
  await start();
  const login = await account('login', { user: 'stationfixture', pass: 'fixture-station-password' });
  assert.equal(login.status, 200);
  const cookie = login.cookie;
  assert.ok(cookie);
  for (const minor of [0, 1]) {
    const o = await connect(cookie, minor);
    assert.equal(o.welcome.protocol.minor, minor);
    assert.ok(!o.welcome.protocol.features.includes('hub-services'));
    await denied(o, { t: 'postBook' }, 'Hub flight only');
    await denied(o, { t: 'upgrade', k: 'engine' }, 'Hub flight only');
    o.ws.terminate();
    await delay(120);
  }
  const o = await connect(cookie, 2);
  assert.equal(o.welcome.protocol.minor, 2);
  assert.ok(o.welcome.protocol.features.includes('hub-services'));
  assert.equal(o.welcome.token, null);
  const id = o.welcome.pid;
  const undocked = o.welcome.prof;
  for (const msg of [
    { t: 'postBook', page: 0 },
    { t: 'postOrder', seq: undocked.tradeSeq + 1, action: 'post', item: ore, side: 'sell', n: 1, price: 100 },
    { t: 'upgrade', k: 'engine' },
    { t: 'refine', r: 'plate', n: 1 },
    { t: 'equipLivery', id: '' },
  ]) {
    const at = o.messages.length;
    o.send(msg);
    const response = await wait(() => o.messages.slice(at).find(m => m.t === 'note' || m.t === 'liveryEquipped'));
    assert.match(response.error || response.msg, /Dock on the Hub ring/);
  }
  // Never treat the preliminary message denial as a cargo receipt.
  const docked = await flyToDock(o);
  const initialShip = o.messages
    .find(x => x.t === 'match')
    .ships.find(x => x.id === o.messages.find(m => m.t === 'match').you);
  assert.equal(docked.park, 1);
  const hpRow = await wait(() =>
    [...o.messages]
      .reverse()
      .find(x => x.t === 's')
      ?.s.find(x => x[0] === initialShip.id),
  );
  assert.ok(hpRow[11] > 0, 'server ship remains alive on dock');
  assert.equal(hpRow[11], Math.round(initialShip.st.hp), 'Hub docking repairs hull to source maximum');
  const cargo = await wait(() => o.messages.find(m => m.t === 'cg' && m.receipt));
  assert.deepEqual(cargo.receipt.items, { [ore]: 15, scrap: 2 });
  assert.equal(cargo.cargo[ore], 0);
  assert.equal(cargo.cargo.scrap, 0);
  assert.equal(cargo.vault[ore], (undocked.vault[ore] || 0) + 15);
  await wait(() => fs.existsSync(ledger) && fs.readFileSync(ledger, 'utf8').includes('\"unload\"'), 5000);
  const entries = fs
    .readFileSync(ledger, 'utf8')
    .trim()
    .split('\n')
    .map(JSON.parse)
    .filter(x => x.k === 'unload');
  assert.equal(entries.length, 1);
  assert.deepEqual(entries[0].vault, { [ore]: 15, scrap: 2 });
  assert.deepEqual(entries[0].cargo, { [ore]: -15, scrap: -2 });
  const book = await request(
    o,
    { t: 'postBook', item: ore, side: 'sell', mine: true, search: '', sort: 'newest', page: 0 },
    'orderBook',
  );
  assert.equal(book.page, 0);
  assert.equal(book.pages, 1);
  assert.deepEqual(book.rows, []);
  const sanitized = await request(
    o,
    {
      t: 'postBook',
      orderId: 'x'.repeat(100),
      item: '__proto__',
      side: 'not-a-side',
      category: 'y'.repeat(50),
      search: 'z'.repeat(100),
      sort: 'bogus-sort-long',
      page: 1e20,
    },
    'orderBook',
  );
  assert.equal(sanitized.orderId, 'x'.repeat(64));
  assert.equal(sanitized.page, 0);
  assert.equal(sanitized.pages, 1);
  assert.deepEqual(sanitized.rows, []);
  const invalid = [
    { action: 'post', side: 'sell', item: ore, n: 0, price: 2 },
    { action: 'post', side: 'sell', item: ore, n: 1.5, price: 2 },
    { action: 'post', side: 'sell', item: ore, n: 1, price: 0 },
    { action: 'post', side: 'sell', item: '__proto__', n: 1, price: 2 },
    { action: 'post', side: 'sell', item: ore, n: 10001, price: 2 },
    { action: 'post', side: 'sell', item: ore, n: 1, price: 1000001 },
  ];
  let current = cargo;
  for (const fields of invalid) {
    const i = o.messages.length;
    o.send({ t: 'postOrder', seq: current.tradeSeq + 1, ...fields });
    const note = await wait(() => o.messages.slice(i).find(m => m.t === 'note'));
    assert.equal(note.msg, 'Choose a valid item, quantity and unit price.');
    current = await wait(() => o.messages.slice(i).find(m => m.t === 'cg'));
    assert.deepEqual(current.vault, cargo.vault);
    assert.equal(current.credits, cargo.credits);
  }
  const i = o.messages.length;
  o.send({ t: 'postOrder', seq: current.tradeSeq, action: 'post', side: 'sell', item: ore, n: 1, price: 20 });
  current = await wait(() => o.messages.slice(i).find(m => m.t === 'cg'));
  assert.equal(current.tradeSeq, cargo.tradeSeq + invalid.length, 'stale seq must not execute');
  const posted = await request(
    o,
    { t: 'postOrder', seq: current.tradeSeq + 1, action: 'post', side: 'sell', item: ore, n: 2, price: 20 },
    'note',
  );
  assert.match(posted.msg, /Order posted for seven days/);
  current = await wait(() =>
    [...o.messages].reverse().find(m => m.t === 'cg' && m.tradeSeq === cargo.tradeSeq + invalid.length + 1),
  );
  assert.equal(current.vault[ore], cargo.vault[ore] - 2);
  assert.equal(current.credits, cargo.credits - S.marketTax(40));
  const mine = await request(o, { t: 'postBook', mine: true, item: ore }, 'orderBook');
  assert.equal(mine.rows.length, 1);
  assert.equal(mine.rows[0].left, 2);
  assert.equal(mine.rows[0].mine, true);
  const orderId = mine.rows[0].id;
  const beforeCancel = o.messages.length;
  o.send({ t: 'postOrder', seq: current.tradeSeq + 1, action: 'cancel', id: orderId });
  assert.match((await wait(() => o.messages.slice(beforeCancel).find(m => m.t === 'note'))).msg, /Order cancelled/);
  const restored = await wait(() =>
    o.messages.slice(beforeCancel).find(m => m.t === 'cg' && m.tradeSeq === current.tradeSeq + 1),
  );
  assert.equal(restored.vault[ore], cargo.vault[ore]);
  assert.equal((await request(o, { t: 'postBook', mine: true }, 'orderBook')).rows.length, 0);
  // A second account makes fill a genuine cross-pilot trade. The server alone owns escrow and tax.
  const secondLogin = await account('login', { user: 'sellerfixture', pass: 'fixture-seller-password' });
  assert.equal(secondLogin.status, 200);
  const seller = await connect(secondLogin.cookie, 2);
  const sellerPid = seller.welcome.pid;
  assert.notEqual(sellerPid, id);
  await denied(
    seller,
    { t: 'postOrder', seq: seller.welcome.prof.tradeSeq + 1, action: 'fill', id: orderId, n: 1 },
    'Dock on the Hub ring',
  );
  await flyToDock(seller);
  const buyAt = o.messages.length;
  o.send({ t: 'postOrder', seq: restored.tradeSeq + 1, action: 'post', side: 'buy', item: ore, n: 2, price: 20 });
  assert.match((await wait(() => o.messages.slice(buyAt).find(x => x.t === 'note'))).msg, /Order posted/);
  const buyCg = await wait(() =>
    o.messages.slice(buyAt).find(x => x.t === 'cg' && x.tradeSeq === restored.tradeSeq + 1),
  );
  assert.equal(buyCg.credits, restored.credits - 40 - S.marketTax(40));
  const buyBook = await request(seller, { t: 'postBook', side: 'buy', item: ore }, 'orderBook');
  assert.equal(buyBook.rows.length, 1);
  assert.equal(buyBook.rows[0].mine, false);
  assert.equal(buyBook.rows[0].price, 20);
  const bid = buyBook.rows[0].id;
  let sellerSeq = seller.welcome.prof.tradeSeq;
  const badFillAt = seller.messages.length;
  seller.send({ t: 'postOrder', action: 'fill', seq: ++sellerSeq, id: bid, n: 1.5 });
  assert.match(
    (await wait(() => seller.messages.slice(badFillAt).find(x => x.t === 'note'))).msg,
    /quantity is no longer available/,
  );
  const invalidFillCg = await wait(() =>
    seller.messages.slice(badFillAt).find(x => x.t === 'cg' && x.tradeSeq === sellerSeq),
  );
  assert.equal(invalidFillCg.vault[ore], 4);
  assert.equal(invalidFillCg.credits, 100);
  const quoteAt = seller.messages.length;
  seller.send({ t: 'postOrder', action: 'fill', seq: ++sellerSeq, id: bid, n: 2, minProceeds: 39 });
  assert.match((await wait(() => seller.messages.slice(quoteAt).find(x => x.t === 'note'))).msg, /payout changed/);
  const refusedFill = await wait(() =>
    seller.messages.slice(quoteAt).find(x => x.t === 'cg' && x.tradeSeq === sellerSeq),
  );
  assert.equal(refusedFill.credits, 100);
  assert.equal(refusedFill.vault[ore], 4);
  const acceptableAt = seller.messages.length;
  seller.send({ t: 'postOrder', action: 'fill', seq: ++sellerSeq, id: bid, n: 2, minProceeds: 38 });
  assert.match(
    (await wait(() => seller.messages.slice(acceptableAt).find(x => x.t === 'note'))).msg,
    /Sold for 38 cr after 2 cr tax/,
  );
  const paid = await wait(() =>
    seller.messages.slice(acceptableAt).find(x => x.t === 'cg' && x.tradeSeq === sellerSeq),
  );
  assert.equal(paid.credits, 138);
  assert.equal(paid.vault[ore], 2);
  const settled = await wait(() =>
    o.messages
      .slice(buyAt)
      .find(x => x.t === 'cg' && x.tradeSeq === buyCg.tradeSeq && x.vault[ore] === buyCg.vault[ore] + 2),
  );
  assert.equal(settled.credits, buyCg.credits);
  assert.equal((await request(o, { t: 'postBook', mine: true, item: ore }, 'orderBook')).rows.length, 0);
  seller.ws.terminate();
  await delay(120);
  // Each negotiated station operation passes the native gate but keeps its server-side validation.
  const deniedFlight = [
    'queue',
    'practice',
    'tutorial',
    'trial',
    'duelchallenge',
    'chat',
    'name',
    'tutdone',
    'fishKeep',
    'hack',
    'rimok',
    'tp',
    'worldtest',
  ];
  for (const type of deniedFlight) await denied(o, { t: type }, 'Hub flight only');
  const baseCredits = settled.credits;
  const upgrade = await request(o, { t: 'upgrade', k: 'engine' }, 'prof');
  assert.equal(upgrade.prof.up.engine, undocked.up.engine + 1);
  assert.equal(upgrade.prof.credits, baseCredits - S.upCost(undocked.up.engine));
  const selected = await request(o, { t: 'project', key: 'collector' }, 'prof');
  assert.equal(selected.prof.project.selected, 'collector');
  const noLicense = await request(o, { t: 'license', hull: 'interceptor' }, 'prof');
  assert.ok(!noLicense.prof.owned.hull.includes('interceptor'));
  const noBuy = await request(o, { t: 'buy', cat: 'hull', key: '__proto__' }, 'prof');
  assert.equal(noBuy.prof.credits, upgrade.prof.credits);
  const loadout = await request(o, { t: 'lo', lo: { ...noBuy.prof.lo, wep: '__proto__' } }, 'prof');
  assert.equal(loadout.prof.lo.wep, noBuy.prof.lo.wep);
  const starter = await request(o, { t: 'starter', hull: 'fighter' }, 'prof');
  assert.deepEqual(starter.prof.owned.hull, noBuy.prof.owned.hull);
  const mountInvalid = await request(o, { t: 'mount', hold: 'invalid', winch: 'center' }, 'note');
  assert.match(mountInvalid.msg, /valid hold and winch/);
  const noFish = await request(o, { t: 'sell', k: '__proto__', n: 1 }, 'note');
  assert.match(noFish.msg, /No fish in your vault/);
  const cantCraft = await request(o, { t: 'craft', item: 'mlaser2' }, 'note');
  assert.match(cantCraft.msg, /needs Engineering 5/);
  const refineAt = o.messages.length;
  o.send({ t: 'refine', r: 'plate', n: 2 });
  assert.match((await wait(() => o.messages.slice(refineAt).find(m => m.t === 'note'))).msg, /Refined 2 Ferrite plate/);
  const refined = await wait(() => o.messages.slice(refineAt).find(m => m.t === 'cg'));
  assert.equal(refined.vault[ore], settled.vault[ore] - 10);
  assert.equal(refined.vault.plate, (restored.vault.plate || 0) + 2);
  assert.equal(refined.skills.engineering, restored.skills.engineering + 2 * S.REFINE.plate.xp);
  const fitAt = o.messages.length;
  o.send({ t: 'fit', slot: 'tool', item: null });
  const fitCg = await wait(() => o.messages.slice(fitAt).find(m => m.t === 'cg'));
  assert.deepEqual(fitCg.fit, restored.fit);
  const livery = await request(o, { t: 'equipLivery', id: '__proto__' }, 'liveryEquipped');
  assert.match(livery.error, /Choose a livery you own/);
  const invalidItemAt = o.messages.length;
  o.send({ t: 'workshopItem', seq: buyCg.tradeSeq + 1, action: 'unlock', item: '__proto__' });
  assert.match(
    (await wait(() => o.messages.slice(invalidItemAt).find(m => m.t === 'note'))).msg,
    /unavailable in your vault/,
  );
  const itemCg = await wait(() => o.messages.slice(invalidItemAt).find(m => m.t === 'cg'));
  assert.equal(itemCg.tradeSeq, buyCg.tradeSeq + 1);
  // Reconnect via the account session; pilot id, stored progress and tradeSeq must persist.
  o.ws.terminate();
  await delay(200);
  const again = await connect(cookie, 2);
  assert.equal(again.welcome.pid, id);
  assert.equal(again.welcome.token, null);
  assert.equal(again.welcome.prof.tradeSeq, itemCg.tradeSeq);
  assert.equal(again.welcome.prof.credits, upgrade.prof.credits);
  assert.deepEqual(again.welcome.prof.vault, refined.vault);
  assert.deepEqual(again.welcome.prof.skills, refined.skills);
  assert.equal(again.welcome.prof.up.engine, upgrade.prof.up.engine);
  assert.equal(again.welcome.prof.project.selected, 'collector');
  assert.equal(again.welcome.prof.cargo[ore], 0);
  const sellerAgain = await connect(secondLogin.cookie, 2);
  assert.equal(sellerAgain.welcome.pid, sellerPid);
  assert.equal(sellerAgain.welcome.prof.vault[ore], paid.vault[ore]);
  assert.equal(sellerAgain.welcome.prof.credits, paid.credits);
  assert.equal(sellerAgain.welcome.prof.tradeSeq, sellerSeq);
  again.ws.terminate();
  await delay(200);
  const browser = await connect(cookie, null);
  assert.equal(browser.welcome.protocol, undefined, 'legacy browser hello remains unchanged');
  assert.equal(browser.welcome.pid, id);
  for (const key of ['vault', 'credits', 'skills', 'up', 'lo', 'fit', 'tradeSeq', 'project'])
    assert.deepEqual(
      browser.welcome.prof[key],
      again.welcome.prof[key],
      'browser/native authoritative ' + key + ' parity',
    );
  await denied(browser, { t: 'refine', r: 'plate', n: 1 }, 'Dock on the Hub ring');
  assert.equal(fs.existsSync(env.QUB3_STORE_VERIFY_LOG), false, 'store verification found missed saves');
  if (process.env.QUB3_STATION_TRACE) {
    const crypto = require('node:crypto');
    const hashes = Object.fromEntries(
      ['shared.js', 'native-protocol.cjs', 'server.js', 'trading.js'].map(f => [
        f,
        crypto
          .createHash('sha256')
          .update(fs.readFileSync(path.join(stage, f)))
          .digest('hex'),
      ]),
    );
    fs.writeFileSync(
      process.env.QUB3_STATION_TRACE,
      JSON.stringify(
        { kind: 'recorded-disposable-station', synthetic: true, sourceHashes: hashes, frames: trace },
        null,
        2,
      ) + '\n',
    );
  }
  console.log(
    'PASS native 1.0/1.1 denial, 1.2 hub-services, undocked denial, real dock receipt, exact Exchange validation/escrow/cancel, same-pilot reconnect and legacy-browser profile parity',
  );
}
main()
  .catch(e => {
    console.error(e.stack);
    process.exitCode = 1;
  })
  .finally(async () => {
    await stop();
    if (fs.existsSync(env.QUB3_STORE_VERIFY_LOG)) {
      console.error(
        'Store verification findings in disposable fixture:',
        fs.readFileSync(env.QUB3_STORE_VERIFY_LOG, 'utf8'),
      );
      process.exitCode = 1;
    }
    fs.rmSync(root, { recursive: true, force: true });
  });
