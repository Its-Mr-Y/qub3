// Run through test-support/run.cjs --suite=native-protocol (real account auth, disposable data).
const fs = require('node:fs'),
  path = require('node:path'),
  os = require('node:os'),
  net = require('node:net'),
  assert = require('node:assert/strict');
const { spawn } = require('node:child_process'),
  WebSocket = require('ws'),
  N = require('./native-protocol.cjs'),
  T = require('three'),
  S = require('./shared.js')(T);
const sleep = ms => new Promise(r => setTimeout(r, ms)),
  dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-native-protocol-'));
let server,
  log = '',
  port,
  base;
const sockets = [],
  trace = [];
const env = {
  ...process.env,
  HOST: '127.0.0.1',
  QUB3_DATA: path.join(dir, 'qub3.json'),
  QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
  QUB3_ACCOUNTS: 'on',
  QUB3_NATIVE: '1',
  QUB3_TEST: '0',
  QUB3_ALLOW_FRESH: '1',
  QUB3_PLAY_PASS: 'native-disposable-only',
  STEAM_KEY: '',
  REQUIRE_STEAM: '',
  QUB3_MONITOR_USERS: '',
  QUB3_SMTP_HOST: '',
};
async function free() {
  const s = net.createServer();
  await new Promise(r => s.listen(0, '127.0.0.1', r));
  const p = s.address().port;
  await new Promise(r => s.close(r));
  return p;
}
async function until(fn, ms = 10000) {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    const v = fn();
    if (v) return v;
    await sleep(15);
  }
  throw Error('Timed out: ' + log.slice(-2000));
}
async function api(op, body, cookie) {
  const r = await fetch(base + '/api/account/' + op, {
    method: 'POST',
    headers: { 'content-type': 'application/json', ...(cookie ? { cookie } : {}) },
    body: JSON.stringify(body),
  });
  return { status: r.status, cookie: r.headers.get('set-cookie')?.split(';')[0], body: await r.json() };
}
async function socket(cookie, hello) {
  const ws = new WebSocket(base.replace('http', 'ws') + '/ws', { headers: cookie ? { cookie } : {} }),
    o = {
      ws,
      m: [],
      trace: [],
      send: m => {
        o.trace.push({ direction: 'client', message: m });
        ws.send(JSON.stringify(m));
      },
    };
  sockets.push(ws);
  ws.on('message', b => {
    const m = JSON.parse(b);
    o.m.push(m);
    if (['welcome', 'match', 'nw', 'm', 's', 'e', 'refused'].includes(m.t)) {
      const message =
        m.t === 'welcome' ? { t: 'welcome', protocol: m.protocol, pid: m.pid, prof: { callsign: m.prof.callsign } } : m;
      o.trace.push({ direction: 'server', message });
    }
  });
  ws.on('error', () => {});
  await until(() => ws.readyState === 1);
  if (hello) o.send(hello);
  return o;
}
async function stop() {
  for (const ws of sockets) ws.terminate();
  if (server && server.exitCode === null) {
    const done = new Promise(r => server.once('exit', r));
    server.kill();
    await done;
  }
}
(async () => {
  try {
    assert.deepEqual(N.negotiate(undefined, false), { legacy: true });
    assert.ok(N.negotiate({ name: 'qub3-native', major: 1, minor: 0 }, false).error);
    for (const p of [
      null,
      {},
      '1',
      { name: 'qub3-native', major: 2, minor: 0 },
      { name: 'qub3-native', major: 1, minor: -1 },
    ])
      assert.ok(N.negotiate(p, true).error);
    assert.equal(N.negotiate({ name: 'qub3-native', major: 1, minor: 9 }, true).protocol.minor, 9);
    port = process.env.COMPOSE9_PROTOCOL_PORT ? Number(process.env.COMPOSE9_PROTOCOL_PORT) : await free();
    base = 'http://127.0.0.1:' + port;
    env.PORT = String(port);
    env.ADMIN_PORT = String(process.env.COMPOSE9_PROTOCOL_PORT ? port + 1 : await free());
    server = spawn(process.execPath, ['server.js'], { cwd: __dirname, env, windowsHide: true });
    server.stdout.on('data', b => (log += b));
    server.stderr.on('data', b => (log += b));
    await until(() => log.includes('QUB3 server on'));
    const unauth = await socket(null, { t: 'hello', protocol: { name: 'qub3-native', major: 1, minor: 0 } });
    await until(() => unauth.m.some(m => m.t === 'refused'));
    assert.ok(!unauth.m.some(m => m.t === 'welcome'));
    assert.equal((await api('login', { user: 'missing', pass: 'not-valid' })).status, 401);
    const signup = await api('signup', {
      user: 'nativefixture',
      name: 'Native Fixture',
      pass: 'fixture-native-password',
      invite: env.QUB3_PLAY_PASS,
    });
    assert.equal(signup.status, 200, JSON.stringify(signup.body));
    const login = await api('login', { user: 'nativefixture', pass: 'fixture-native-password' });
    assert.equal(login.status, 200);
    const cookie = login.cookie;
    const incompatible = await socket(cookie, { t: 'hello', protocol: { name: 'qub3-native', major: 99, minor: 0 } });
    const rejected = await until(() => incompatible.m.find(m => m.t === 'refused'));
    assert.equal(rejected.kind, 'protocol');
    assert.ok(!incompatible.m.some(m => m.t === 'welcome'));
    const hello = { t: 'hello', protocol: { name: 'qub3-native', major: 1, minor: 0 } },
      a = await socket(cookie, hello);
    const welcome = await until(() => a.m.find(m => m.t === 'welcome'));
    assert.equal(welcome.protocol.major, 1);
    assert.equal(welcome.token, null);
    a.send({ t: 'sector', s: 'hub' });
    const match = await until(() => a.m.find(m => m.t === 'match'));
    assert.equal(match.mode, 'hub');
    assert.ok(match.nativeFlight.speed > 0);
    await until(() => a.m.some(m => m.t === 'nw' && m.end));
    const chunks = a.m.filter(m => m.t === 'nw');
    const boxes = chunks.filter(m => m.body?.kind === 'box').map(m => m.body);
    assert.equal(boxes.length, S.HUB_PARTS.length, 'all current cube and docking structures are streamed');
    assert.ok(
      boxes.every(b => b.half?.length === 3 && b.half.every(n => n > 0)),
      'solid collision extents',
    );
    assert.ok(chunks.some(m => m.vox?.length));
    assert.ok(chunks.every(m => Buffer.byteLength(JSON.stringify(m)) < 262144));
    let self = await until(() => a.m.find(m => m.t === 'm'));
    const initial = self.p;
    let seq = 0;
    for (let i = 0; i < 60; i++) {
      a.send({ t: 'in', sp: self.sp, c: [[++seq, 0, 0, 0, 0, 0, 0.8, false, 0]], p: [1e9, 1e9, 1e9], credits: 1e9 });
      await sleep(17);
    }
    self = await until(() => [...a.m].reverse().find(m => m.t === 'm' && m.ack >= 50));
    assert.ok(Math.hypot(...self.p.map((x, i) => x - initial[i])) > 10);
    assert.ok(Math.hypot(...self.p) < 10000);
    a.send({ t: 'in', sp: self.sp, c: [[++seq, 0, 0, 0, 0, 0, 0, false, 256]] });
    const gearUp = await until(() => [...a.m].reverse().find(m => m.t === 'm' && m.ack >= seq));
    assert.equal(gearUp.gd, false, 'v1.0 must continue masking gear');
    const before = gearUp;
    a.send({ t: 'in', sp: before.sp - 1, c: [[999, 0, 0, 0, 0, 0, 1, true, 0]] });
    a.send({ t: 'in', sp: before.sp, c: [[1, 0, 0, 0, 0, 0, 1, true, 0]] });
    await sleep(140);
    assert.ok(a.m.filter(m => m.t === 'm').every(m => m.ack < 999));
    a.send({ t: 'upgrade', k: 'engine' });
    await until(() => a.m.some(m => m.t === 'note' && m.msg.includes('Hub flight only')));
    // Reconnect signs in to the same account; no bearer pilot token is persisted or accepted.
    a.ws.terminate();
    await sleep(150);
    const again = await api('login', { user: 'nativefixture', pass: 'fixture-native-password' });
    const dockingHello = { t: 'hello', protocol: { name: N.NAME, major: 1, minor: 1 } };
    const b = await socket(again.cookie, dockingHello);
    const w2 = await until(() => b.m.find(m => m.t === 'welcome'));
    assert.equal(w2.protocol.minor, 1);
    assert.ok(w2.protocol.features.includes('hub-docking'));
    assert.equal(w2.pid, welcome.pid);
    assert.deepEqual(w2.prof.up, welcome.prof.up);
    assert.equal(w2.prof.credits, welcome.prof.credits);
    b.send({ t: 'sector', s: 'hub' });
    await until(() => b.m.some(m => m.t === 'm'));
    // Fly normally to the deck: no teleport, TESTHOOK, position trust or pilot/save edits.
    let dockSeq = 0,
      docked;
    const flightStart = Date.now(),
      start = new T.Vector3(...[...b.m].reverse().find(m => m.t === 'm').p),
      discIndex = S.HUB_DISCS.map((_, i) => ({ i, d: S.hubDiscPos(i) })).sort(
        (a, b) =>
          new T.Vector3(a.d.x, a.d.y, a.d.z).distanceToSquared(start) -
          new T.Vector3(b.d.x, b.d.y, b.d.z).distanceToSquared(start),
      )[0].i;
    while (Date.now() - flightStart < 60000) {
      const state = [...b.m].reverse().find(m => m.t === 'm');
      if (state.park > 0) {
        docked = state;
        break;
      }
      const deck = S.hubDiscPos(discIndex),
        deckVelocity = S.hubDiscVel(discIndex);
      const outward = new T.Vector3(deck.x, 0, deck.z).normalize().multiplyScalar(100);
      const target = new T.Vector3(deck.x, deck.y + 24, deck.z).add(outward);
      const velocity = target
        .clone()
        .sub(new T.Vector3(...state.p))
        .multiplyScalar(0.5)
        .clampLength(0, 65)
        .add(new T.Vector3(deckVelocity.x, deckVelocity.y, deckVelocity.z))
        .applyQuaternion(new T.Quaternion(...state.q).invert());
      const speed = state.nativeFlight.speed,
        clamp = (v, lo = -1) => Math.max(lo, Math.min(1, v));
      b.send({
        t: 'in',
        sp: state.sp,
        c: [
          [
            ++dockSeq,
            0,
            0,
            0,
            clamp(velocity.x / (speed * 0.7)),
            clamp(velocity.y / (speed * 0.7)),
            clamp(-velocity.z / speed, -0.35),
            false,
            256,
          ],
        ],
        park: 1,
        hp: 999999,
      });
      await sleep(17);
    }
    assert.ok(docked, 'native normal-input approach must dock');
    assert.equal(docked.gd, true);
    assert.ok(docked.nativeFlight.landingHeight > 0);
    const securedVelocity = S.hubDiscVel(discIndex);
    assert.ok(
      new T.Vector3(...docked.v).distanceTo(new T.Vector3(securedVelocity.x, securedVelocity.y, securedVelocity.z)) <
        0.5,
      'server secures ship relative to moving deck',
    );
    for (let i = 0; i < 120; i++) {
      b.send({ t: 'in', sp: docked.sp, c: [[++dockSeq, 0, 0, 0, 0, 0, 0, false, 256]] });
      await sleep(17);
    }
    const settled = [...b.m].reverse().find(m => m.t === 'm');
    const settledDeck = S.hubDiscPos(discIndex),
      settledVelocity = S.hubDiscVel(discIndex);
    assert.ok(
      Math.abs(settled.p[1] + settledVelocity.y / 4 - settledDeck.y - settled.nativeFlight.landingHeight) < 0.5,
      'source landing height with moving-deck spring lag',
    );
    for (let i = 0; i < 60; i++) {
      b.send({ t: 'in', sp: settled.sp, c: [[++dockSeq, 0, 0, 0, 0, 0, 0, false, 0]] });
      await sleep(17);
    }
    const lifted = await until(() => [...b.m].reverse().find(m => m.t === 'm' && m.ack >= dockSeq - 2));
    assert.equal(lifted.park, 0);
    assert.equal(lifted.gd, false);
    assert.ok(
      lifted.p[1] > S.hubDiscPos(discIndex).y + settled.nativeFlight.landingHeight + 7,
      'server-owned takeoff impulse',
    );
    b.ws.terminate();
    await sleep(150);
    const afterDock = await socket(again.cookie, dockingHello);
    const retained = await until(() => afterDock.m.find(m => m.t === 'welcome'));
    assert.equal(retained.pid, welcome.pid);
    assert.deepEqual(retained.prof.up, welcome.prof.up);
    assert.equal(retained.prof.credits, welcome.prof.credits);
    afterDock.ws.terminate();
    await sleep(120);
    // Authenticated 1.2 (Unity default): no sector/fire capability, original snapshot rows.
    const defaultPeer = await socket(again.cookie, {
      t: 'hello',
      protocol: { name: N.NAME, major: 1, minor: 2 },
    });
    const defaultWelcome = await until(() => defaultPeer.m.find(m => m.t === 'welcome'));
    assert.equal(defaultWelcome.protocol.minor, 2);
    assert.ok(!defaultWelcome.protocol.features.includes('sector-travel'));
    assert.ok(!defaultWelcome.protocol.features.includes('combat-fire'));
    assert.equal(N.inputMask(defaultWelcome.protocol) & 3, 0);
    defaultPeer.send({ t: 'sector', s: 'hub' });
    await until(() => defaultPeer.m.some(m => m.t === 'nw' && m.end));
    const defaultSnapshot = await until(() => defaultPeer.m.find(m => m.t === 's' && m.s.length));
    assert.ok(defaultSnapshot.s.every(row => row.length === 22));
    defaultPeer.ws.terminate();
    await sleep(120);
    // Additive actor presentation metadata: real authenticated native1.3 wire,
    // no new commands, synthetic inventory grants, or original browser changes.
    const actorPeer = await socket(again.cookie, {
      t: 'hello',
      protocol: { name: N.NAME, major: 1, minor: 3 },
    });
    const actorWelcome = await until(() => actorPeer.m.find(m => m.t === 'welcome'));
    assert.equal(actorWelcome.pid, welcome.pid);
    assert.equal(actorWelcome.protocol.minor, 3);
    assert.ok(!actorWelcome.protocol.features.includes('combat-fire'));
    assert.equal(N.inputMask(actorWelcome.protocol) & 3, 0);
    actorPeer.send({ t: 'sector', s: 'hub' });
    const actorMatch = await until(() => actorPeer.m.find(m => m.t === 'match'));
    await until(() => actorPeer.m.some(m => m.t === 'nw' && m.end));
    const actorSnapshot = await until(() => actorPeer.m.find(m => m.t === 's' && m.s.length));
    const rules = require('./shared.js')(T);
    let actorChecks = 0;
    for (const row of actorSnapshot.s) {
      assert.equal(row.length, 23);
      const limits = row[22];
      assert.ok(Number.isFinite(limits.hp) && limits.hp > 0);
      assert.ok(Number.isFinite(limits.sh) && limits.sh >= 0);
      assert.ok(Number.isFinite(limits.visualHp) && limits.visualHp > 0);
      const info = actorMatch.ships.find(x => x.id === row[0]);
      if (!info) continue; // A later add has its own authoritative info event.
      const browserActor = rules.newShip({ lo: info.lo, up: info.up || {}, human: info.human });
      browserActor.npcKind = info.npc;
      rules.worldStats(browserActor);
      if (info.st) Object.assign(browserActor.st, info.st);
      assert.equal(limits.visualHp, browserActor.st.hp, 'real wire original-browser damage denominator');
      if (info.st) {
        assert.equal(limits.hp, info.st.hp);
        assert.equal(limits.sh, info.st.sh);
      }
      actorChecks++;
    }
    assert.ok(actorChecks > 0, 'actual1.3 metadata assertions must not be vacuous');
    actorPeer.ws.terminate();
    await sleep(120);
    // Authenticated explicit 1.4: only weapon triggers were added; old actor tail persists.
    const firePeer = await socket(again.cookie, {
      t: 'hello',
      protocol: { name: N.NAME, major: 1, minor: 4 },
    });
    const fireWelcome = await until(() => firePeer.m.find(m => m.t === 'welcome'));
    assert.equal(fireWelcome.protocol.minor, 4);
    assert.ok(fireWelcome.protocol.features.includes('sector-travel'));
    assert.ok(fireWelcome.protocol.features.includes('combat-fire'));
    assert.equal(N.inputMask(fireWelcome.protocol), 64 | 128 | 256 | 512 | 3);
    assert.equal(N.inputMask(fireWelcome.protocol) & (4 | 8 | 16 | 32), 0);
    firePeer.send({ t: 'sector', s: 'hub' });
    const fireMatch = await until(() => firePeer.m.find(m => m.t === 'match'));
    await until(() => firePeer.m.some(m => m.t === 'nw' && m.end));
    const fireSnapshot = await until(() => firePeer.m.find(m => m.t === 's' && m.s.length));
    assert.ok(fireSnapshot.s.every(row => row.length === 23 && row[22].visualHp > 0));
    const fireSelf = await until(() => firePeer.m.find(m => m.t === 'm'));
    // ACK is input acceptance, not evidence of a projectile/hit or rendered weapon.
    firePeer.send({
      t: 'in',
      mid: fireMatch.mid,
      sp: fireSelf.sp,
      c: [[1, 0, 0, 0, 0, 0, 0.8, false, 3 | 4 | 8 | 16 | 32, 0, 0, 0, -1, 0, 0, -1]],
      tg: 0,
    });
    await until(() => firePeer.m.some(m => m.t === 'm' && m.ack >= 1));
    firePeer.ws.terminate();
    await sleep(120);
    // Explicit1.5 uses original9-column requests, never a client effect/result.
    const skillPeer = await socket(again.cookie, {
      t: 'hello',
      protocol: { name: N.NAME, major: 1, minor: 5 },
    });
    const skillWelcome = await until(() => skillPeer.m.find(m => m.t === 'welcome'));
    assert.equal(skillWelcome.protocol.minor, 5);
    assert.ok(skillWelcome.protocol.features.includes('skill-requests'));
    assert.equal(N.inputMask(skillWelcome.protocol), 991);
    assert.equal(N.inputMask(skillWelcome.protocol) & 32, 0);
    skillPeer.send({ t: 'sector', s: 'hub' });
    const skillMatch = await until(() => skillPeer.m.find(m => m.t === 'match'));
    await until(() => skillPeer.m.some(m => m.t === 'nw' && m.end));
    const skillSelf = await until(() => skillPeer.m.find(m => m.t === 'm'));
    assert.ok(
      skillSelf.sk.slice(0, 3).every(n => n === 0),
      'fresh normal ship starts ready',
    );
    skillPeer.send({ t: 'in', mid: skillMatch.mid, sp: skillSelf.sp, tg: 0, c: [[1, 0, 0, 0, 0, 0, 0, false, 28]] });
    const skillResult = await until(() =>
      skillPeer.m.find(m => m.t === 'm' && m.ack >= 1 && m.sk?.slice(0, 3).every(n => n > 0)),
    );
    assert.equal(skillResult.sp, skillSelf.sp);
    assert.ok(skillResult.sk.slice(0, 3).every(Number.isFinite));
    skillPeer.ws.terminate();
    await sleep(120);
    const legacy = await socket(again.cookie, { t: 'hello' });
    const wl = await until(() => legacy.m.find(m => m.t === 'welcome'));
    assert.ok(!Object.hasOwn(wl, 'protocol'));
    legacy.send({ t: 'sector', s: 'hub' });
    const ml = await until(() => legacy.m.find(m => m.t === 'match'));
    assert.ok(!Object.hasOwn(ml, 'nativeFlight'));
    const sl = await until(() => legacy.m.find(m => m.t === 'm'));
    assert.ok(!Object.hasOwn(sl, 'nativeFlight'));
    assert.ok(!legacy.m.some(m => m.t === 'nw'));
    const legacySnapshot = await until(() => legacy.m.find(m => m.t === 's' && m.s.length));
    assert.ok(
      legacySnapshot.s.every(row => row.length === 22),
      'browser retains original22-column rows',
    );
    await api('logout', {}, again.cookie);
    await sleep(500);
    const expired = await socket(again.cookie, hello);
    await until(() => expired.m.some(m => m.t === 'refused'));
    assert.ok(!expired.m.some(m => m.t === 'welcome'));
    // Sanitized synthetic transcript: no passwords, account session cookies, guest tokens or player records.
    trace.push(...a.trace);
    fs.mkdirSync('test-results', { recursive: true });
    fs.writeFileSync('test-results/native-session.json', JSON.stringify({ synthetic: true, trace }));
    console.log(
      'PASS native v1.0/v1.1 negotiation, authenticated default1.2/sector1.3/fire1.4/skill1.5 negotiation, actual server cooldowns and rows, native1.3 authoritative/faithful-appearance actor metadata, gear capability mask, real-input Hub docking/takeoff, post-dock same-pilot reconnect, real sign-in, Hub world/movement, stale spawn/sequence rejection, authoritative position, same-pilot reconnect, unchanged progression, legacy compatibility, logout revocation',
    );
  } finally {
    await stop();
    fs.rmSync(dir, { recursive: true, force: true });
  }
})().catch(e => {
  console.error(e.stack);
  process.exitCode = 1;
});
