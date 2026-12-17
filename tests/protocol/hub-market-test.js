// Standalone staged suite: node test-support/run.cjs --suite=hub-market
// Real accounts, player escrow, docking, wall clock and server restarts. Only synthetic data.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { randomBytes } = require('node:crypto');
const { once } = require('node:events');
const { spawn } = require('node:child_process');
const { setTimeout: sleep } = require('node:timers/promises');
const WebSocket = require('ws');
const T = require('three');
const S = require('./shared.js')(T);
const { parkProtocol } = require('./dock-pilot.cjs');
const host = '127.0.0.1';
const dir = fs.mkdtempSync(path.join(require('node:os').tmpdir(), 'qub3-hub-market-'));
const data = path.join(dir, 'pilots.json');
const ledger = path.join(dir, 'ledger.jsonl');
const verify = path.join(dir, 'verify.log');
const sockets = new Set();
let server, base, log;

async function until(check, what, ms = 8000) {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    const value = check();
    if (value) return value;
    if (server.exitCode !== null || server.signalCode) break;
    await sleep(17);
  }
  throw Error('Missing ' + what + '\n' + log.slice(-1500));
}
async function start() {
  const ports = [require('node:net').createServer(), require('node:net').createServer()];
  let port, admin;
  try {
    await Promise.all(ports.map(s => once(s.listen(0, host), 'listening')));
    [port, admin] = ports.map(s => String(s.address().port));
  } finally {
    ports.forEach(s => s.close());
  }
  base = `http://${host}:${port}`;
  log = '';
  server = spawn(process.execPath, ['server.js'], {
    cwd: __dirname,
    windowsHide: true,
    env: {
      HOST: host,
      PORT: port,
      ADMIN_PORT: admin,
      QUB3_ACCOUNTS: 'on',
      QUB3_NATIVE: '1',
      QUB3_MIN_CLIENT_VERSION: 'local-test',
      QUB3_TEST: '1',
      QUB3_STORE_VERIFY: '1',
      QUB3_STORE_VERIFY_LOG: verify,
      QUB3_DATA: data,
      QUB3_LEDGER: ledger,
      PIRATES: '0',
      RIM_HUNTERS: '0',
    },
  });
  for (const stream of [server.stdout, server.stderr]) stream.on('data', chunk => (log += chunk));
  await until(
    () => log.includes(`QUB3 server on ${host}:${port}`) && log.includes(`admin API on ${host}:${admin}`),
    'startup',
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
  assert.doesNotMatch(log, /handler error|match step error|save failed|ledger flush failed|rate limit:/i);
  assert.equal(fs.existsSync(verify) && fs.statSync(verify).size > 0, false, 'store verification findings');
}

// Independent expected balances and per-pilot journal. A rejected operation must not append a change.
const pilots = [];
function pilot(name, credits, vault = {}) {
  const p = {
    name,
    credits,
    vault: Object.fromEntries(S.VAULT_KEYS.map(k => [k, vault[k] || 0])),
    token: randomBytes(24).toString('hex'),
    angle: pilots.length * 0.72,
    seq: 0,
    journal: [],
  };
  pilots.push(p);
  return p;
}
const rookie = pilot('TestRookie', 1000);
const broke = pilot('TestEmpty', 0);
const fish = { haven_crumbpod: 3, drift_rivetgill: 2, ferrite: 4, plate: 3, scrap: 8 };
// v33 fish sell values changed with the current catalog. Keep quote bids
// explicit and derive bundle totals from the fixture's actual fish counts.
const fishBid = Object.freeze({ haven_crumbpod: 6, drift_rivetgill: 19 });
const fishValue = counts => Object.entries(fishBid).reduce((sum, [key, bid]) => sum + (counts[key] || 0) * bid, 0);
const legacy = pilot('TestLegacy', 100, fish);
const native = pilot('TestNative', 100, fish);
const sellers = [1, 2, 3].map(i => pilot('TestSeller' + i, 1000, { ferrite: 150 }));
const broker = pilot('TestBroker', 400000, { ferrite: 6 });
const privateValues = new Set(pilots.flatMap(p => [p.name, p.token]));
function change(p, cr, vault = {}) {
  p.credits += cr;
  for (const [k, n] of Object.entries(vault)) p.vault[k] += n;
  p.journal.push({ cr, bal: p.credits, vault });
}
function balances(p, state) {
  assert.equal(state.credits, p.credits, p.name + ' balance');
  assert.deepEqual(state.vault, p.vault, p.name + ' vault');
  assert.ok(!Object.values(state.cargo).some(Boolean), 'station trades must not touch cargo');
}
function audit() {
  const db = JSON.parse(fs.readFileSync(data));
  const entries = fs
    .readFileSync(ledger, 'utf8')
    .trim()
    .split('\n')
    .map(line => JSON.parse(line));
  for (const p of pilots) {
    balances(p, db.players[p.token]);
    const actual = entries.filter(e => e.name === p.name).map(({ cr, bal, vault = {} }) => ({ cr, bal, vault }));
    assert.deepEqual(actual, p.journal, p.name + ' ledger');
  }
  return db;
}
async function register(p) {
  const res = await fetch(base + '/api/account/signup', {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({
      name: p.name,
      user: p.name,
      pass: randomBytes(18).toString('hex'),
      tok: p.token,
      invite: 'alpha',
    }),
  });
  const body = await res.json();
  assert.equal(res.status, 200, body.error);
  assert.equal(body.carried, true);
  p.cookie = res.headers.get('set-cookie').split(';')[0];
}

async function connect(p, capabilities) {
  const ws = new WebSocket(base.replace('http:', 'ws:') + '/ws', { headers: { cookie: p.cookie } });
  sockets.add(ws);
  const messages = [];
  const c = { p, ws, messages, cid: 0, correlated: !!capabilities };
  ws.on('message', raw => {
    const m = JSON.parse(raw);
    if (m.t === 'm') c.flight = m;
    if (!['s', 'e', 'nw'].includes(m.t)) messages.push(m);
  });
  await once(ws, 'open');
  c.send = m => ws.send(JSON.stringify(m));
  c.request = (packet, accept) => {
    const start = messages.length;
    c.send(packet);
    return until(() => messages.slice(start).find(accept), `${p.name} ${packet.t}`);
  };
  const protocol = capabilities && { name: 'qub3-native', major: 1, minor: 13, capabilities };
  const w = await c.request(
    { t: 'hello', protocol, clientVersion: 'local-test' },
    m => m.t === 'welcome' || m.t === 'refused',
  );
  assert.equal(w.t, 'welcome', w.msg);
  assert.equal(w.token, null);
  assert.equal(w.prof.callsign, p.name);
  assert.equal(w.prof.tradeSeq, p.seq);
  privateValues.add(w.pid);
  balances(p, w.prof);
  if (protocol) assert.deepEqual(w.protocol.features.slice(-capabilities.length), capabilities);
  c.mid = (await c.request({ t: 'sector' }, m => m.t === 'match' && m.mode === 'hub')).mid;
  return c;
}
async function dock(p) {
  const c = await connect(p);
  await parkProtocol(c.request, p.angle);
  return c;
}
// Fly the negotiated native connection from menu spawn with regular thrust and gear inputs,
// following the moving deck as in native-protocol.test.cjs. No teleport on this path.
async function fly(c) {
  const start = new T.Vector3(...(await until(() => c.flight, 'native ship')).p);
  const disc = i => {
    const { x, y, z } = S.hubDiscPos(i);
    return new T.Vector3(x, y, z);
  };
  const [i] = S.HUB_DISCS.map((_, i) => i).sort((a, b) => disc(a).distanceTo(start) - disc(b).distanceTo(start));
  let seq = 0;
  await until(
    () => {
      const m = c.flight;
      if (m.park) return true;
      const target = disc(i);
      target.add(new T.Vector3(target.x, 0, target.z).normalize().multiplyScalar(100));
      target.y += 24;
      const { x, y, z } = S.hubDiscVel(i);
      const v = target
        .sub(new T.Vector3(...m.p))
        .multiplyScalar(0.5)
        .clampLength(0, 65)
        .add(new T.Vector3(x, y, z))
        .applyQuaternion(new T.Quaternion(...m.q).invert());
      const axis = (value, min = -1) => Math.min(1, Math.max(min, value / m.nativeFlight.speed));
      c.send({
        t: 'in',
        mid: c.mid,
        sp: m.sp,
        c: [[++seq, 0, 0, 0, axis(v.x / 0.7), axis(v.y / 0.7), axis(-v.z, -0.35), false, 256]],
      });
    },
    'native landing',
    60000,
  );
}

const row = (offer, item = 'ferrite') => offer.rows.find(r => r.item === item);
const order = (offer, side = 'buy', item = 'ferrite', n = 1) => ({
  t: 'dockTrade',
  quote: offer.id,
  side,
  item,
  n,
  seq: offer.seq + 1,
});
function publicReply(reply) {
  const text = JSON.stringify(reply);
  for (const secret of privateValues)
    assert.ok(!text.includes(secret), 'private pilot or order identity in Dockbot reply');
  assert.doesNotMatch(text, /"(?:owner|ownerId|token|pilot|pid|orders?|orderId|until|left|filledGross|mine)":/i);
  assert.ok(reply.msg.trim());
}
async function market(c, packet, ok = true) {
  const start = c.messages.length;
  const cid = c.correlated ? ++c.cid : undefined;
  await c.request({ ...packet, cid }, m => (c.correlated ? m.t === 'cdone' && m.cid === cid : m.t === 'dockMarket'));
  const frames = c.messages.slice(start).filter(m => ['cg', 'dockMarket', 'cdone'].includes(m.t));
  if (c.correlated) {
    assert.deepEqual(frames.pop(), { t: 'cdone', cid });
    for (const frame of frames) assert.equal(frame.cid, cid);
  }
  const reply = frames.pop();
  publicReply(reply);
  assert.equal(reply.t, 'dockMarket');
  assert.equal(reply.op, packet.t === 'dockQuote' ? 'quote' : 'trade');
  assert.equal(reply.ok, ok, `${c.p.name}: ${packet.t} ${packet.item || ''} ${packet.n ?? ''}: ${reply.msg}`);
  if (!ok) {
    assert.ok(!reply.offer && !reply.receipt);
    if (packet.t === 'dockTrade' && c.flight?.park) {
      assert.equal(frames.at(-1)?.t, 'cg');
      balances(c.p, frames.at(-1));
      assert.equal(frames.at(-1).tradeSeq, c.p.seq, 'reject must not advance the pilot sequence');
    }
  }
  return { reply, cg: frames.at(-1) };
}
async function quote(c) {
  // The server caps quotes per real second. Pace from the previous reply with
  // a monotonic clock so slow responses cannot bunch requests at its limit.
  if (c.lastQuoteReplyAt !== undefined) await sleep(Math.max(0, c.lastQuoteReplyAt + 200 - performance.now()));
  const {
    reply: { offer: q, last },
  } = await market(c, { t: 'dockQuote' });
  c.lastQuoteReplyAt = performance.now();
  if (c.p.last) assert.deepEqual(last, c.p.last);
  else assert.ok(!last);
  assert.match(q.id, /^[\da-f-]{36}$/i);
  assert.equal(q.ttlMs, 30000);
  assert.equal(q.seq, c.p.seq);
  assert.equal(q.credits, c.p.credits);
  assert.equal(new Set(q.rows.map(r => r.item)).size, q.rows.length);
  for (const r of q.rows) {
    assert.equal(r.stock, c.p.vault[r.item]);
    assert.ok(r.name && r.reason && r.use);
    for (const n of [r.bid, r.ask, r.maxBuy, r.maxSell]) assert.ok(Number.isSafeInteger(n) && n >= 0);
    assert.ok(r.maxSell <= r.stock && r.maxBuy * r.ask <= q.credits);
    if (r.ask) assert.ok(r.ask > r.bid && r.kind !== 'fish');
    else assert.equal(r.maxBuy, 0);
  }
  return q;
}
function expected(c, q, packet) {
  const { item, n, side, seq } = packet;
  const all = item === 'all';
  const sign = side === 'buy' ? 1 : -1;
  const unit = all ? 0 : side === 'buy' ? row(q, item).ask : row(q, item).bid;
  const total = all ? q.fishTotal : n * unit;
  const delta = all
    ? Object.fromEntries(S.FISH_KEYS.filter(k => c.p.vault[k]).map(k => [k, -c.p.vault[k]]))
    : { [item]: n * sign };
  change(c.p, -sign * total, delta);
  c.p.seq = seq;
  return { id: q.id, seq, side, item, n, unit, total, credits: c.p.credits, stock: all ? 0 : c.p.vault[item] };
}
function settled(c, q, packet, reply, cg) {
  const want = expected(c, q, packet);
  assert.ok(reply.receipt.name);
  assert.deepEqual(reply.receipt, { ...want, name: reply.receipt.name });
  c.p.last = reply.receipt;
  assert.equal(cg.t, 'cg');
  assert.equal(cg.tradeSeq, c.p.seq);
  balances(c.p, cg);
}
async function trade(c, q, ...args) {
  const packet = order(q, ...args);
  const { reply, cg } = await market(c, packet);
  settled(c, q, packet, reply, cg);
}

async function legacySales() {
  const c = await dock(legacy);
  const q = await quote(c);
  assert.equal(q.fishCount, 5);
  for (const [key, bid] of Object.entries(fishBid)) assert.equal(row(q, key).bid, bid);
  assert.equal(q.fishTotal, fishValue(fish));
  const sell = (k, n) => c.request({ t: 'sell', k, n }, m => m.t === 'cg');
  const denied = await c.request({ t: 'sell', k: 'ferrite', n: 1 }, m => m.t === 'note');
  assert.match(denied.msg, /fish/i);
  const first = await sell('haven_crumbpod', 1);
  change(legacy, fishBid.haven_crumbpod, { haven_crumbpod: -1 });
  balances(legacy, first);
  // A legacy sale can change the vault without advancing tradeSeq.
  await market(c, order(q, 'sell', 'all', q.fishCount), false);
  const rest = await sell('all');
  change(legacy, fishValue({ haven_crumbpod: 2, drift_rivetgill: 2 }), {
    haven_crumbpod: -2,
    drift_rivetgill: -2,
  });
  balances(legacy, rest);
  assert.equal((await quote(c)).fishCount, 0);
}
async function nativeSales() {
  const old = await connect(native, ['station-correlation']);
  const denied = await old.request({ t: 'dockQuote', cid: 1 }, m => m.t === 'note');
  assert.match(denied.msg, /negotiated|support/i);
  old.ws.close();
  const c = await connect(native, ['hub-market', 'station-correlation']);
  await fly(c);
  const q = await quote(c);
  assert.equal(row(q, 'drift_rivetgill').bid, fishBid.drift_rivetgill);
  await market(c, order(q, 'sell', 'all', q.fishCount - 1), false);
  await trade(c, await quote(c), 'sell', 'drift_rivetgill', 1);
  const rest = await quote(c);
  assert.equal(rest.fishTotal, fishValue({ haven_crumbpod: 3, drift_rivetgill: 1 }));
  assert.equal(rest.canSellAll, true);
  await trade(c, rest, 'sell', 'all', 4);
  const done = await quote(c);
  assert.equal(done.fishCount, 0);
  assert.equal(done.canSellAll, false);
}
async function emptyMarket() {
  let c = await connect(rookie);
  await market(c, { t: 'dockQuote' }, false);
  await parkProtocol(c.request, rookie.angle);
  const initial = await quote(c);
  const ferrite = row(initial);
  assert.equal(ferrite.stock, 0);
  assert.equal(ferrite.supply, 'empty');
  assert.ok(ferrite.ask > 3 && ferrite.ask <= 32, 'bounded scarce Ferrite');
  assert.ok(ferrite.maxBuy >= 2 && ferrite.maxSell === 0);
  const m = c.flight;
  await c.request({ t: 'in', sp: m.sp, c: [[m.ack + 1, 0, 0, 0, 0, 0, 0, false, 0]] }, m => m.t === 'm' && !m.park);
  await market(c, order(initial), false);
  await parkProtocol(c.request, rookie.angle);
  const poor = await dock(broke);
  const unaffordable = await quote(poor);
  assert.equal(row(unaffordable).maxBuy, 0);
  await market(poor, order(unaffordable), false);
  await market(c, { ...order(await quote(c)), quote: (await quote(poor)).id }, false);
  const superseded = await quote(c);
  assert.notEqual((await quote(c)).id, superseded.id);
  await market(c, order(superseded), false);
  for (const bad of [
    ...[0, -1, 1.5, '1', null, Number.MAX_SAFE_INTEGER + 1, 1000000].map(n => ({ n })),
    { side: 'sell' },
    { side: 'post' },
    { item: 'voidstone' },
    { item: 'plate' },
    { item: 'all' },
    { item: 'haven_crumbpod' },
    { item: 'constructor' },
    { seq: 0 },
    { seq: undefined },
  ])
    await market(c, { ...order(await quote(c)), ...bad }, false);

  // Two pending clicks for the same sequence, with conflicting quantities. Only the first may commit.
  const q = await quote(c);
  const first = order(q, 'buy', 'ferrite', 2);
  const start = c.messages.length;
  c.send(first);
  c.send(order(q));
  const responses = () => c.messages.slice(start).filter(m => m.t === 'cg' || m.t === 'dockMarket');
  await until(() => responses().length >= 4, 'two competing trade responses');
  const [cg, success, again, rejection] = responses();
  assert.deepEqual(
    responses().map(m => m.t),
    ['cg', 'dockMarket', 'cg', 'dockMarket'],
  );
  assert.equal(success.ok, true);
  assert.equal(rejection.ok, false);
  settled(c, q, first, success, cg);
  balances(rookie, again);
  await market(c, first, false);
  await market(c, { ...first, seq: rookie.seq + 1 }, false);
  const resale = await quote(c);
  assert.ok(row(resale).bid > 0 && row(resale).bid < ferrite.ask);
  await trade(c, resale, 'sell', 'ferrite', 2);
  assert.ok(rookie.credits < 1000);

  // Discard every response to a written trade, close normally, then recover the result from another socket.
  const lost = await quote(c);
  const packet = order(lost);
  c.ws.removeAllListeners('message');
  c.send(packet);
  c.ws.close();
  await once(c.ws, 'close');
  const committed = expected(c, lost, packet);
  rookie.last = { ...committed, name: row(lost).name };
  c = await dock(rookie);
  await quote(c);
  await market(c, packet, false);
  const oldSession = await quote(c);
  const old = c;
  c = await dock(rookie);
  await until(() => old.messages.some(m => m.t === 'refused'), 'replaced connection');
  await market(c, order(oldSession), false);
  console.log(
    'PASS docking, bounds, invalid requests, concurrency, replay, round trip, response loss and session replacement',
  );

  const expired = await quote(c);
  const startWall = Date.now(),
    startClock = performance.now();
  await legacySales();
  await nativeSales();
  // Timer wakeups alone are not evidence of expiry, especially on a busy VM.
  while (performance.now() - startClock < expired.ttlMs + 100) await sleep(100);
  console.log(
    `Quote age after receipt: elapsed ${Math.floor(performance.now() - startClock)} ms, wall ${Date.now() - startWall} ms`,
  );
  await market(c, order(expired), false);
  await trade(c, await quote(c));
  console.log('PASS native correlation, legacy and new species/bulk sales, real quote expiry');
  return { c, empty: ferrite.ask };
}

const book = async c => (await c.request({ t: 'postBook', item: 'ferrite' }, m => m.t === 'orderBook')).rows;
async function exchange(c, fields) {
  const seq = ++c.p.seq;
  const cg = await c.request({ t: 'postOrder', seq, ...fields }, m => m.t === 'cg' && m.tradeSeq === seq);
  balances(c.p, cg);
}
async function post(c, n, price, side = 'sell') {
  const gross = n * price;
  change(c.p, -(Math.ceil(gross / 20) + (side === 'buy' ? gross : 0)), side === 'sell' ? { ferrite: -n } : {});
  await exchange(c, { action: 'post', side, item: 'ferrite', n, price });
  const posted = (await book(c)).find(o => o.mine && o.side === side && o.price === price && o.left === n);
  assert.ok(posted, 'escrow order posted');
  privateValues.add(posted.id);
  return posted.id;
}
async function cancel(c, id, n) {
  change(c.p, 0, { ferrite: n });
  await exchange(c, { action: 'cancel', id });
}
// Preserve actual orders, identities, escrow and account sessions. Shift just the real order clocks
// in the stopped server's disposable save (they store expiry = posting time + one week).
async function mature(ids, expired) {
  await stop();
  const db = audit();
  assert.deepEqual(db.marketOrders.map(o => o.id).sort(), [...ids].sort());
  for (const o of db.marketOrders) {
    assert.ok(o.until > Date.now());
    o.until = o.id === expired ? Date.now() - 1000 : o.until - 120000;
  }
  fs.writeFileSync(data, JSON.stringify(db));
  await start();
}
async function exchangeScenarios({ c, empty }) {
  let a = await dock(sellers[0]);
  const b = await dock(sellers[1]);
  let maker = await dock(broker);
  // This pilot can afford both limits; check quantity and total independently of balance.
  const rich = await quote(maker);
  assert.equal(row(rich).maxBuy, 250);
  await market(maker, order(rich, 'buy', 'ferrite', 251), false);
  const salvage = await quote(maker);
  const circuits = row(salvage, 'circuitry');
  assert.equal(circuits.maxBuy, Math.floor(10000 / circuits.ask));
  await market(maker, order(salvage, 'buy', 'circuitry', circuits.maxBuy + 1), false);
  await trade(maker, await quote(maker), 'buy', 'scrap', 2);
  await trade(maker, await quote(maker), 'sell', 'scrap', 2);
  const thinId = await post(a, 25, 3);
  const high = await post(maker, 5, 1000000);
  const tiny = await post(maker, 1, 1);
  const bid = await post(maker, 10, 5, 'buy');
  const expired = await post(b, 100, 3);
  assert.equal(row(await quote(c)).ask, empty, 'instant listings cannot reduce the ask');
  await mature([thinId, high, tiny, bid, expired], expired);

  c = await dock(rookie);
  a = await dock(sellers[0]);
  maker = await dock(broker);
  assert.equal(row(await quote(a)).ask, empty, 'own, expired, tiny, extreme and buy orders are not competing sellers');
  const noisy = row(await quote(c));
  await trade(c, await quote(c));
  const saved = await until(() => {
    const db = JSON.parse(fs.readFileSync(data));
    return db.players[rookie.token].tradeSeq === rookie.seq && db;
  }, 'saved Dockbot purchase');
  assert.ok(
    saved.marketOrders.some(o => o.id === expired),
    'NPC must not expire orders',
  );
  // Exchange (not Dockbot) expires the stale order and releases escrow.
  const open = await book(c);
  assert.equal(open.length, 4);
  assert.ok(!open.some(o => o.id === expired));
  change(sellers[1], 0, { ferrite: 100 });
  await cancel(maker, high, 5);
  await cancel(maker, tiny, 1);
  const taker = await dock(sellers[2]);
  change(sellers[2], 19, { ferrite: -4 });
  change(broker, 0, { ferrite: 4 });
  await exchange(taker, { action: 'fill', id: bid, n: 4 });
  const left = (await book(maker)).find(o => o.id === bid);
  assert.equal(left.left, 6);
  assert.equal(left.filledGross, 20);
  change(broker, 30);
  await exchange(maker, { action: 'cancel', id: bid });
  const thin = row(await quote(c));
  assert.equal(thin.supply, 'thin');
  assert.equal(thin.ask, noisy.ask);
  assert.ok(thin.ask < empty);
  assert.equal(row(await quote(a)).ask, empty, 'one seller cannot move their own quote');
  await cancel(a, thinId, 25);
  assert.equal(row(await quote(c)).ask, empty);

  const second = await dock(sellers[1]);
  const ids = [];
  for (const seller of [a, second, taker]) ids.push(await post(seller, 100, 3));
  assert.equal(row(await quote(c)).ask, empty, 'fresh deep book');
  const demand = await post(maker, 100, 5, 'buy');
  await mature([...ids, demand]);
  c = await dock(rookie);
  const funded = row(await quote(c));
  maker = await dock(broker);
  change(broker, 500);
  await exchange(maker, { action: 'cancel', id: demand });
  const before = await book(c);
  assert.deepEqual(before.map(o => o.id).sort(), [...ids].sort());
  assert.ok(before.every(o => o.left === 100 && o.price === 3 && o.side === 'sell'));
  const q = await quote(c);
  const normal = row(q);
  assert.equal(normal.supply, 'normal');
  assert.ok(funded.ask > normal.ask && funded.bid <= normal.bid, 'funded demand competes without boosting resale');
  assert.ok(normal.ask < thin.ask && normal.ask > 3, 'competition lowers the price but favors Exchange');
  await trade(c, q, 'buy', 'ferrite', 2);
  await trade(c, await quote(c), 'sell', 'ferrite', 1);
  assert.deepEqual(await book(c), before, 'NPC trades leave player orders untouched');

  // A still-live quote cannot be used after other pilots remove the actual liquidity.
  a = await dock(sellers[0]);
  const other = await dock(sellers[1]);
  const recipient = await dock(sellers[2]);
  const creditOnly = await quote(recipient);
  const stale = await quote(c);
  const started = Date.now();
  await Promise.all([cancel(a, ids[0], 100), cancel(other, ids[1], 100)]);
  change(broker, -300, { ferrite: 100 });
  change(sellers[2], 300);
  await exchange(maker, { action: 'fill', id: ids[2], n: 100 });
  // The passive seller already escrowed the Ferrite. This fill credits them
  // without changing any stock, the selected Scrap price, or their tradeSeq.
  assert.equal(creditOnly.seq, sellers[2].seq);
  await market(recipient, order(creditOnly, 'buy', 'scrap'), false);
  const paid = await quote(recipient);
  assert.equal(paid.seq, creditOnly.seq);
  assert.equal(paid.credits, creditOnly.credits + 300);
  assert.equal(row(paid, 'scrap').ask, row(creditOnly, 'scrap').ask);
  assert.deepEqual(
    paid.rows.map(r => r.stock),
    creditOnly.rows.map(r => r.stock),
  );
  console.log('PASS credit-only passive fill invalidates a quote with unchanged stock, unit price and tradeSeq');
  assert.deepEqual(await book(c), []);
  await market(c, order(stale), false);
  assert.ok(Date.now() - started < stale.ttlMs / 2, 'stale book denial is not TTL expiry');
  assert.equal(row(await quote(c)).ask, empty);
  console.log(
    `PASS Ferrite empty ${empty} > thin ${thin.ask} > normal ${normal.ask}; real escrow, tax, expiry, fills, cancellation, privacy, stale book`,
  );
}
async function main() {
  if (process.argv.includes('--crafting')) {
    // Share only the private pilot and real dock harness; keep the Market expectations independent.
    return require('./crafting-test.js')({ S, data, ledger, pilot, register, dock, start, stop });
  }
  const players = {};
  for (const p of pilots)
    players[p.token] = {
      callsign: p.name,
      named: true,
      tutDone: true,
      priceV: 1,
      fitMoved: 1,
      bio: { seeded: true }, // Returning pilots, including a genuinely empty vault (no new-pilot supplies).
      lo: S.DEFLO,
      credits: p.credits,
      vault: p.vault,
    };
  fs.writeFileSync(data, JSON.stringify({ players }));
  await start();
  for (const p of pilots) await register(p);
  await exchangeScenarios(await emptyMarket());
  // Check an ordinary scheduled write before shutdown's forced full save; restart without editing anything.
  await until(() => JSON.parse(fs.readFileSync(data)).marketOrders?.length === 0, 'saved final fills');
  const totalEntries = pilots.reduce((n, p) => n + p.journal.length, 0);
  await until(
    () => fs.readFileSync(ledger, 'utf8').trim().split('\n').length >= totalEntries,
    'flushed Exchange ledger',
  );
  audit();
  await stop();
  await start();
  const c = await dock(rookie);
  await quote(c);
  assert.deepEqual(await book(c), []);
  for (const p of pilots.slice(1)) await connect(p);
  await stop();
  assert.deepEqual(audit().marketOrders, []);
  console.log(`PASS clean reload of ${pilots.length} accounts and ${totalEntries} exact ledger changes`);
}
main()
  .finally(async () => {
    try {
      await stop();
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  })
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  });
