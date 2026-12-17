// Staged suite: node test-support/run.cjs --suite=pilot-style
// Real account routes, native WebSockets, Hub landing and store.js; only disposable local data.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const net = require('node:net');
const { spawn } = require('node:child_process');
const { once } = require('node:events');
const { randomBytes } = require('node:crypto');
const WebSocket = require('ws');
const T = require('three');
const S = require('./shared.js')(T);
const { until } = require('./hub-fixture.cjs');

const host = '127.0.0.1';
const dir = fs.mkdtempSync(path.join(require('node:os').tmpdir(), 'qub3-pilot-style-'));
const data = path.join(dir, 'pilots.json');
const verify = path.join(dir, 'store-verify.log');
const read = () => JSON.parse(fs.readFileSync(data));
const sockets = new Set();
let base, server, log;

async function start(exposedFixture = false) {
  const ports = [net.createServer(), net.createServer()];
  let port, admin;
  try {
    await Promise.all(ports.map(s => once(s.listen(0, host), 'listening')));
    [port, admin] = ports.map(s => String(s.address().port));
  } finally {
    ports.forEach(s => s.close());
  }
  base = `http://${host}:${port}`;
  log = '';
  // The live catalog has no FFA sector. Also exercise the dormant reclaim
  // policy in a separate disposable child: change the sector property in
  // memory, never the server source or any save, event, command or assertion.
  const args = exposedFixture
    ? [
        '-e',
        `const src = require.resolve('./shared.js');
       const factory = require(src);
       require.cache[src].exports = (...args) => {
         const game = factory(...args); game.SECTORS.rim.pvp = true; return game;
       };
       require('./server.js');`,
      ]
    : ['server.js'];
  server = spawn(process.execPath, args, {
    cwd: __dirname,
    windowsHide: true,
    env: {
      HOST: host,
      PORT: port,
      ADMIN_PORT: admin,
      QUB3_ACCOUNTS: 'on',
      QUB3_NATIVE: '1',
      QUB3_MIN_CLIENT_VERSION: 'local-test',
      QUB3_STORE_VERIFY: '1',
      QUB3_STORE_VERIFY_LOG: verify,
      QUB3_DATA: data,
      QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
      PIRATES: '0',
      RIM_HUNTERS: '0',
    },
  });
  for (const stream of [server.stdout, server.stderr]) stream.on('data', chunk => (log += chunk));
  await until(
    () => {
      assert.equal(server.exitCode, null, log.slice(-1500));
      return log.includes(`QUB3 server on ${host}:${port}`) && log.includes(`admin API on ${host}:${admin}`);
    },
    'fixture startup',
    30000,
  );
}
async function stop() {
  for (const ws of sockets) ws.terminate();
  sockets.clear();
  if (!server) return;
  if (server.exitCode === null && !server.signalCode) {
    const done = once(server, 'exit');
    server.kill('SIGTERM');
    await done;
  }
  const code = server.exitCode;
  server = null;
  assert.equal(code, 0, log.slice(-1500));
  assert.doesNotMatch(log, /handler error|hello error|match step error|save failed|ledger flush failed|rate limit:/i);
  assert.equal(fs.existsSync(verify) && fs.statSync(verify).size > 0, false, 'store verification findings');
}

const account = user => ({ user, pass: randomBytes(18).toString('hex') });
const rookie = account('OrbitMint');
const veteran = account('KiteBlue');
async function auth(p, op) {
  const res = await fetch(`${base}/api/account/${op}`, {
    method: 'POST',
    headers: { 'content-type': 'application/json', ...(op === 'logout' ? { cookie: p.cookie } : {}) },
    body: JSON.stringify(op === 'logout' ? {} : { user: p.user, pass: p.pass, name: p.user, invite: 'alpha' }),
  });
  const body = await res.json();
  assert.equal(res.status, 200, body.error);
  if (op === 'signup') assert.equal(body.carried, false);
  if (op !== 'logout') p.cookie = res.headers.get('set-cookie').split(';')[0];
}

const style = 'pilot-style',
  market = 'hub-market',
  correlation = 'station-correlation';
const native = (minor = 13, capabilities = [style, market, correlation]) => ({
  name: 'qub3-native',
  major: 1,
  minor,
  capabilities,
});
const setPilot = look => ({ t: 'setPilot', look });
const equip = (hull, id) => ({ t: 'equipDashboard', hull, id });
const all = ['crumbpod', 'whale', 'hub', 'hula'];
const standard = '000023',
  human = '012543',
  alien = '121504',
  robot = '222555';

async function connect(p, protocol = native(), token, refused = false) {
  const ws = new WebSocket(base.replace('http:', 'ws:') + '/ws', { headers: p.cookie ? { cookie: p.cookie } : {} });
  sockets.add(ws);
  const messages = [];
  const c = { ws, messages, events: [], cid: 0, send: packet => ws.send(JSON.stringify(packet)) };
  ws.on('message', raw => {
    const m = JSON.parse(raw);
    if (m.t === 'm') c.flight = m;
    else if (m.t === 's') c.snapshot = m;
    else if (m.t === 'e') c.events.push(...m.e);
    else if (m.t !== 'nw') messages.push(m);
  });
  await once(ws, 'open');
  c.request = (packet, type) => {
    const start = messages.length;
    c.send(packet);
    return until(() => messages.slice(start).find(m => m.t === type), `${p.user} ${packet.t} → ${type}`);
  };
  c.send({ t: 'hello', protocol: protocol || undefined, clientVersion: 'local-test', token });
  const w = await until(() => messages.find(m => ['welcome', 'refused'].includes(m.t)), 'hello reply');
  if (refused) {
    assert.equal(w.t, 'refused');
    assert.ok(!messages.some(m => m.t === 'welcome'));
    return;
  }
  assert.equal(w.t, 'welcome', w.msg);
  assert.equal(w.token, null);
  assert.equal(w.acct.user, p.user.toLowerCase());
  if (p.pid) assert.equal(w.pid, p.pid);
  p.pid = w.pid;
  c.welcome = w;
  return c;
}

async function command(c, packet, type = 'prof') {
  const cid = ++c.cid;
  const start = c.messages.length;
  const done = await c.request({ ...packet, cid }, 'cdone');
  assert.deepEqual(done, { t: 'cdone', cid });
  const frames = c.messages.slice(start, c.messages.indexOf(done)).filter(m => m.cid === cid);
  const reply = frames.find(m => m.t === type);
  assert.ok(reply, `${JSON.stringify(packet)} expected ${type}: ${frames.find(m => m.msg)?.msg || 'no reply'}`);
  if (packet.t === 'setPilot' || packet.t === 'equipDashboard')
    assert.deepEqual(
      frames.map(m => m.t),
      [type],
    );
  if (type === 'note') assert.ok(reply.msg.trim());
  if (type === 'prof') assert.ok(reply.prof?.lo && reply.prof.owned && reply.prof.vault, 'full station profile');
  return reply.prof || reply;
}
const reject = (c, packet) => command(c, packet, 'note');

function check(p, look, confirmed, owned = ['crumbpod'], byHull = {}) {
  assert.equal(p.pilotLook, look);
  assert.equal(p.pilotConfirmed, confirmed);
  assert.deepEqual([...p.dashboardOwned].sort(), [...owned].sort());
  assert.deepEqual(p.dashboardByHull, byHull);
}

async function creation() {
  await start();
  await auth(rookie, 'signup');
  await auth(veteran, 'signup');
  await connect({}, native(), undefined, true);
  // Legacy clients can still fly before confirmation. A ping is an ordered barrier for ignored verbs.
  for (const protocol of [null, native(11), native(13, [style]), native(13, [market, correlation])]) {
    const c = await connect(rookie, protocol);
    if (protocol) assert.ok(!c.welcome.protocol.features.includes(style));
    else assert.equal(c.welcome.protocol, undefined);
    c.send({ ...setPilot(robot), cid: 1 });
    c.send({ ...equip('fighter', 'none'), cid: 2 });
    await c.request({ t: 'ping' }, 'pong');
    assert.ok(!c.messages.some(m => m.t === 'prof'));
    if (!protocol) {
      await c.request({ t: 'sector' }, 'match');
      await until(() => c.snapshot?.s.length, 'browser snapshot');
      assert.ok(c.snapshot.s.every(row => row.length === 22));
    }
    c.ws.close();
  }
  let c = await connect(rookie);
  const fresh = c.welcome.prof;
  assert.equal(fresh.named, true);
  assert.equal(fresh.picked, true);
  check(fresh, standard, false);
  for (const look of [
    undefined,
    null,
    121504,
    [alien],
    {},
    '',
    '12345',
    '000023\n',
    '００００２３',
    '300000',
    '030000',
    '003000',
    '000600',
    '000060',
    '000006',
  ])
    await reject(c, setPilot(look));
  await reject(c, { ...setPilot(alien), pilotConfirmed: true });
  for (const cid of [undefined, -1, 'bad id', {}]) {
    const note = await c.request({ ...setPilot(alien), cid }, 'note');
    assert.equal(note.err, 'bad-cid');
  }
  await reject(c, equip('fighter', 'none'));
  // Interrupt setup. A new connection must not silently accept the default.
  const interrupted = c;
  c = await connect(rookie);
  await until(() => interrupted.messages.some(m => m.t === 'refused'), 'replaced connection');
  check(c.welcome.prof, standard, false);
  const selected = await command(c, setPilot(standard));
  check(selected, standard, true);
  assert.equal(selected.credits, fresh.credits);
  assert.equal(selected.tutDone, fresh.tutDone);
  check(await command(c, setPilot(human)), human, true);
  await auth(rookie, 'logout');
  await until(() => c.messages.some(m => m.t === 'refused'), 'logout revocation');
  await connect(rookie, native(), undefined, true);
  await stop();
  console.log('PASS new account, legacy flight, capability gates, malformed writes, interruption and explicit default');
}

// Stopped fixture only: roll one account back to a pre-feature save, seed a collector and damaged records.
function fixtures() {
  const db = read();
  for (const [index, p] of [rookie, veteran].entries()) {
    const a = db.accounts[db.users[p.user.toLowerCase()]];
    p.token = a.pilot;
    const pilot = db.players[p.token];
    check(pilot, p === rookie ? human : standard, p === rookie);
    pilot.owned.hull = ['fighter', 'interceptor'];
    // Resume near separate moving decks. The server still requires real gear inputs to park.
    const d = S.hubDiscPos(index * 3);
    pilot.loc = { s: 'hub', p: [d.x * 1.12, d.y + 25, d.z * 1.12] };
    if (p === veteran) {
      a.named = pilot.named = false;
      pilot.credits = 837;
      pilot.vault.haven_crumbpod = 2;
      for (const k of ['pilotLook', 'pilotConfirmed', 'dashboardOwned', 'dashboardByHull']) delete pilot[k];
    } else {
      pilot.dashboardOwned = ['hub', 'hub', 'whale', 'hula', 'fake', 'none', null, ['crumbpod']];
      pilot.dashboardByHull = { fighter: 'fake', interceptor: ['hub'], frigate: 'hula', constructor: 'none' };
    }
  }
  db.players['c'.repeat(48)] = {
    pilotLook: '322555',
    pilotConfirmed: true,
    dashboardOwned: 'whale',
    dashboardByHull: { fighter: 'whale' },
  };
  db.players['d'.repeat(48)] = { pilotLook: alien, pilotConfirmed: 'true', dashboardByHull: ['none'] };
  fs.writeFileSync(data, JSON.stringify(db));
}

async function launch(c) {
  const m = await c.request({ t: 'sector' }, 'match');
  assert.equal(m.mode, 'hub');
  c.match = m;
  await until(() => c.flight && c.snapshot, 'flight data');
  assert.equal(c.flight.park, 0);
  return m;
}
// As in native-protocol.test.cjs, follow the moving ring with real native controls.
async function park(c, disc) {
  let seq = 0;
  await until(() => {
    const m = c.flight;
    if (m.park) return true;
    const d = S.hubDiscPos(disc);
    const target = new T.Vector3(d.x * 1.1, d.y + 24, d.z * 1.1);
    const { x, y, z } = S.hubDiscVel(disc);
    const v = target
      .sub(new T.Vector3(...m.p))
      .multiplyScalar(0.5)
      .clampLength(0, 65)
      .add(new T.Vector3(x, y, z))
      .applyQuaternion(new T.Quaternion(...m.q).invert());
    const axis = (v, min = -1) => Math.max(min, Math.min(1, v / m.nativeFlight.speed));
    const input = [++seq, 0, 0, 0, axis(v.x / 0.7), axis(v.y / 0.7), axis(-v.z, -0.35), false, 256];
    c.send({ t: 'in', mid: c.match.mid, sp: m.sp, c: [input] });
  }, 'landing on disc ' + disc);
  c.seq = seq;
}
function publicStyle(o, look) {
  assert.equal(o.pilotLook, look);
  assert.doesNotMatch(JSON.stringify(o), /dashboardOwned|dashboardByHull|pilotConfirmed/);
}
async function pair() {
  await start();
  await auth(rookie, 'login');
  await auth(veteran, 'login');
  // A tester gate alone plus a legacy token is not native auth. With a cookie it can't select another pilot.
  await connect({ cookie: 'q3play=t1' }, native(), veteran.token, true);
  const a = await connect(rookie, native(), veteran.token);
  const b = await connect(veteran, native(12, [style, correlation]));
  assert.deepEqual(a.welcome.protocol.features.slice(-3), [style, market, correlation]);
  assert.deepEqual(b.welcome.protocol.features.slice(-2), [style, correlation]);
  assert.notEqual(rookie.pid, veteran.pid);
  check(a.welcome.prof, human, true, all);
  check(b.welcome.prof, standard, false);
  assert.equal(b.welcome.prof.named, false);
  await reject(b, setPilot(alien));
  const name = callsign => b.request({ t: 'pname', callsign }, 'pname');
  assert.equal((await name(rookie.user)).ok, false);
  const named = await name('Kite Gold');
  assert.ok(named.ok && named.prof.named);
  check(named.prof, standard, false);
  check(await command(b, setPilot(alien)), alien, true);
  const party = await a.request({ t: 'pcreate' }, 'party');
  const joined = await b.request({ t: 'pjoin', code: party.code }, 'party');
  publicStyle(
    joined.members.find(m => m.pid === rookie.pid),
    human,
  );
  publicStyle(
    joined.members.find(m => m.pid === veteran.pid),
    alien,
  );

  const first = await launch(a);
  const second = await launch(b);
  assert.equal(first.mid, second.mid);
  publicStyle(
    second.ships.find(s => s.id === first.you),
    human,
  );
  const add = await until(() => a.events.find(e => e[0] === 'add' && e[1].id === second.you), 'remote ship');
  publicStyle(add[1], alien);
  await reject(b, setPilot(robot));
  await reject(b, equip('fighter', 'none'));
  await Promise.all([park(a, 0), park(b, 3)]);
  check(await command(b, setPilot(robot)), robot, true);
  await reject(b, setPilot('222556'));
  const update = await until(() => a.events.find(e => e[0] === 'pilotLook'), 'pilot change event');
  assert.deepEqual(update, ['pilotLook', second.you, robot]);
  const member = await until(
    () => a.messages.flatMap(m => m.members || []).find(m => m.pid === veteran.pid && m.pilotLook === robot),
    'party change',
  );
  publicStyle(member, robot);
  assert.ok(a.snapshot.s.some(row => row[0] === second.you && row.length === 23));
  assert.doesNotMatch(
    JSON.stringify([a.snapshot, b.flight]),
    /pilotLook|dashboardOwned|dashboardByHull|pilotConfirmed/,
  );
  console.log('PASS migration, account identity, naming, two distinct Hub pilots, ship and party propagation');
  return { a, b };
}

async function dashboards({ a, b }) {
  const missingId = await b.request(equip('fighter', 'none'), 'note');
  assert.equal(missingId.err, 'bad-cid');
  for (const id of ['whale', 'hub', 'hula', 'haven_crumbpod', 'constructor', '', undefined, null, ['crumbpod'], {}])
    await reject(b, equip('fighter', id));
  await reject(b, { ...equip('fighter', 'whale'), dashboardOwned: all });
  await reject(b, { ...equip('fighter', 'none'), pid: rookie.pid });
  for (const hull of [undefined, 'constructor', 'frigate', 'interceptor', ['fighter']])
    await reject(b, equip(hull, 'none'));
  // An idempotent profile readback catches any mutation despite a rejection.
  check(await command(b, setPilot(robot)), robot, true);
  check(await command(b, equip('fighter', 'none')), robot, true, ['crumbpod'], { fighter: 'none' });
  // Cosmetic Crumbpod isn't the fish. Selling the real fish cannot remove the cosmetic.
  await reject(b, { t: 'sell', k: 'crumbpod', n: 1 });
  const sold = await command(b, { t: 'sell', k: 'haven_crumbpod', n: 2 });
  assert.equal(sold.vault.haven_crumbpod, 0);
  assert.equal(sold.credits, 837 + 2 * S.fishPrice('haven_crumbpod'));
  check(sold, robot, true, ['crumbpod'], { fighter: 'none' });
  const swap = await command(b, { t: 'lo', lo: { ...sold.lo, hull: 'interceptor' } });
  assert.equal(swap.lo.hull, 'interceptor');
  check(swap, robot, true, ['crumbpod'], { fighter: 'none' });
  await reject(b, equip('fighter', 'crumbpod')); // stale selection for a still-owned hull
  check(await command(b, equip('interceptor', 'none')), robot, true, ['crumbpod'], {
    fighter: 'none',
    interceptor: 'none',
  });
  check(await command(b, equip('interceptor', 'crumbpod')), robot, true, ['crumbpod'], {
    fighter: 'none',
    interceptor: 'crumbpod',
  });
  const remote = await until(() => a.events.find(e => e[0] === 'lo' && e[1] === b.match.you), 'remote hull swap');
  assert.equal(remote[2].hull, 'interceptor');

  for (const id of ['none', ...all]) {
    const p = await command(a, equip('fighter', id));
    check(p, human, true, all, { fighter: id });
    assert.deepEqual(p.owned, a.welcome.prof.owned);
    assert.deepEqual(p.vault, a.welcome.prof.vault);
    assert.equal(p.credits, a.welcome.prof.credits);
  }
  const other = await command(a, { t: 'lo', lo: { ...a.welcome.prof.lo, hull: 'interceptor' } });
  assert.equal(other.lo.hull, 'interceptor');
  await reject(a, equip('fighter', 'hub'));
  check(await command(a, equip('interceptor', 'whale')), human, true, all, { fighter: 'hula', interceptor: 'whale' });
  const back = await command(a, { t: 'lo', lo: a.welcome.prof.lo });
  assert.equal(back.lo.hull, 'fighter');
  check(back, human, true, all, { fighter: 'hula', interceptor: 'whale' });
  a.send({ t: 'in', mid: a.match.mid, sp: a.flight.sp, c: [[++a.seq, 0, 0, 0, 0, 0, 0, false, 0]] });
  await until(() => a.flight.ack === a.seq && !a.flight.park, 'takeoff');
  await reject(a, equip('fighter', 'none'));
  await reject(a, setPilot(alien));
  assert.deepEqual(
    a.events.filter(e => e[0] === 'pilotLook'),
    [['pilotLook', b.match.you, robot]],
  );
  assert.doesNotMatch(JSON.stringify(a.events), /dashboardOwned|dashboardByHull|pilotConfirmed/);
  await until(() => {
    const p = read().players[rookie.token];
    return p.dashboardByHull.interceptor === 'whale' && p.lo.hull === 'fighter';
  }, 'scheduled save before shutdown');
  audit(read());
  await stop();
  console.log(
    'PASS locked and synthetic dashboards, fish separation, free changes, per-hull clear, stale and flight writes',
  );
}

function audit(db) {
  const p = db.players;
  check(p[rookie.token], human, true, all, { fighter: 'hula', interceptor: 'whale' });
  const old = p[veteran.token];
  assert.equal(old.lo.hull, 'interceptor');
  assert.equal(old.callsign, 'Kite Gold');
  assert.equal(old.vault.haven_crumbpod, 0);
  assert.equal(old.credits, 837 + 2 * S.fishPrice('haven_crumbpod'));
  check(old, robot, true, ['crumbpod'], { fighter: 'none', interceptor: 'crumbpod' });
  check(p['c'.repeat(48)], standard, false);
  check(p['d'.repeat(48)], alien, false);
}
async function reclaim(exposedFixture) {
  // Skipped creator, no existing match. Disconnect and reconnect for real.
  const db = read();
  const pilot = db.players[veteran.token];
  pilot.loc = { s: 'rim', p: null };
  pilot.pilotConfirmed = false;
  fs.writeFileSync(data, JSON.stringify(db));
  await start(exposedFixture);
  await auth(veteran, 'login');
  const first = await connect(veteran);
  assert.equal(first.welcome.pilotResume, undefined);
  const m = await first.request({ t: 'sector' }, 'match');
  assert.equal(m.mode, 'rim');
  const closed = once(first.ws, 'close');
  first.ws.close();
  await closed;
  const second = await connect(veteran);
  if (!exposedFixture) {
    assert.equal(second.welcome.pilotResume, undefined);
    assert.equal(second.welcome.prof.pilotConfirmed, false);
    assert.equal((await command(second, setPilot(robot))).pilotConfirmed, true);
    await stop();
    console.log('PASS current PvE Rim: disconnected ship removed, unconfirmed pilot can use setup again');
    return;
  }
  assert.equal(second.welcome.pilotResume, true);
  assert.equal(second.welcome.prof.pilotConfirmed, false);
  await reject(second, setPilot(human));
  const resumed = await second.request({ t: 'sector' }, 'match');
  assert.equal(resumed.mid, m.mid);
  assert.equal(resumed.you, m.you);
  publicStyle(
    resumed.ships.find(s => s.id === resumed.you),
    robot,
  );
  await stop();
  console.log(
    'PASS synthetic FFA: reconnect marker only for a live Rim ship, preflight edit denied and same pilot reclaimed',
  );
}

async function main() {
  await creation();
  fixtures();
  await dashboards(await pair());
  const saved = read();
  audit(saved);
  await start();
  for (const p of [veteran, rookie]) {
    await auth(p, 'login');
    const c = await connect(p);
    const old = saved.players[p.token];
    check(c.welcome.prof, old.pilotLook, true, old.dashboardOwned, old.dashboardByHull);
    assert.equal(c.welcome.prof.lo.hull, old.lo.hull);
    assert.equal(c.welcome.prof.callsign, old.callsign);
  }
  await stop();
  audit(read());
  console.log('PASS unedited restart, repeat login, exact persisted choices, damaged saves and store verification');
  await reclaim(false);
  await reclaim(true);
}
main()
  .finally(async () => {
    try {
      await stop();
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  })
  .catch(err => {
    console.error(err);
    process.exitCode = 1;
  });
