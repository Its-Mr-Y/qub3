'use strict';
// Real authenticated disposable Node server, original hackStart/hackEnd and
// source-generated Drift container spots; no live data, loot/seed/time injection,
// fake server position, RNG replacement, or local cargo grant.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const net = require('node:net');
const { spawn } = require('node:child_process');
const WebSocket = require('ws');
const T = require('three');
const root = path.join(__dirname, '../../..');
const S = require(path.join(root, 'shared.js'))(T);
const output = process.env.QUB3_SALVAGE10_OUTPUT;
assert(output && fs.existsSync(output), 'private output directory required');
const temporary = fs.mkdtempSync(path.join(output, 'socket-disposable-'));
const cfg = S.SECTORS.drift;
const hulks = S.genHulks(cfg.seed, cfg, S.genField(cfg.seed, cfg));
assert(
  hulks.some(h => h.spots?.length >= 4),
  'original Drift hulk with four source container sites',
);
const targetHulk = hulks.find(h => h.spots?.length >= 4);
const spawnSpot = targetHulk.spots[Math.floor(targetHulk.spots.length / 2)].toArray();
const env = {
  ...process.env,
  HOST: '127.0.0.1',
  PORT: '19194',
  ADMIN_PORT: '19195',
  QUB3_DATA: path.join(temporary, 'db.json'),
  QUB3_LEDGER: path.join(temporary, 'ledger.jsonl'),
  QUB3_NATIVE: '1',
  QUB3_ACCOUNTS: 'on',
  QUB3_TEST: '0',
  QUB3_ALLOW_FRESH: '1',
  QUB3_PLAY_PASS: 'salvage10-disposable-only',
  STEAM_KEY: '',
  REQUIRE_STEAM: '',
  QUB3_MONITOR_USERS: '',
  QUB3_SMTP_HOST: '',
};
let child,
  log = '',
  sockets = [],
  checks = 0;
const yes = (ok, label) => {
  assert.ok(ok, label);
  checks++;
};
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
async function until(fn, label, timeout = 22000) {
  const deadline = Date.now() + timeout;
  while (Date.now() < deadline) {
    const found = fn();
    if (found) return found;
    await sleep(20);
  }
  throw Error('Timeout ' + label + ' · server tail ' + log.slice(-1400));
}
async function free(port) {
  await new Promise((resolve, reject) => {
    const server = net.createServer();
    server.once('error', reject);
    server.listen(port, '127.0.0.1', () => server.close(resolve));
  });
}
async function start() {
  log = '';
  child = spawn(process.execPath, ['server.js'], { cwd: root, env, stdio: ['ignore', 'pipe', 'pipe'] });
  child.stdout.on('data', data => {
    log += data;
  });
  child.stderr.on('data', data => {
    log += data;
  });
  await until(() => log.includes('QUB3 server on') && log.includes('admin API on'), 'disposable Node start');
}
async function stop() {
  for (const socket of sockets) socket.terminate();
  sockets = [];
  if (child && child.exitCode === null) {
    const done = new Promise(resolve => child.once('exit', resolve));
    child.kill('SIGTERM');
    await done;
  }
  child = null;
}
async function api(action, body) {
  const response = await fetch('http://127.0.0.1:19194/api/account/' + action, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
  return {
    code: response.status,
    body: await response.json(),
    cookie: response.headers.get('set-cookie')?.split(';')[0],
  };
}
async function connect(cookie, minor) {
  const ws = new WebSocket('ws://127.0.0.1:19194/ws', { headers: { cookie } });
  sockets.push(ws);
  const messages = [];
  ws.on('message', packet => messages.push(JSON.parse(packet)));
  ws.on('error', () => {});
  await until(() => ws.readyState === WebSocket.OPEN, 'authenticated websocket open');
  const send = data => ws.send(JSON.stringify(data));
  send({ t: 'hello', protocol: { name: 'qub3-native', major: 1, minor } });
  const welcome = await until(() => messages.find(x => x.t === 'welcome'), 'protocol welcome');
  return { ws, messages, send, welcome };
}
(async () => {
  try {
    await free(19194);
    await free(19195);
    await start();
    for (const user of ['salvage10fixture', 'salvage7fixture']) {
      const res = await api('signup', {
        user,
        name: user,
        pass: user + '-disposable-password',
        invite: 'salvage10-disposable-only',
      });
      yes(res.code === 200, 'own disposable pilot signed up ' + user + ' ' + JSON.stringify(res.body));
    }
    await stop();
    // Disposable pilot initial location from UNMODIFIED original genHulks spot.
    // No match state or runtime position is injected or altered after startup.
    const db = JSON.parse(fs.readFileSync(env.QUB3_DATA, 'utf8'));
    for (const user of ['salvage10fixture', 'salvage7fixture']) {
      const account = Object.values(db.accounts).find(a => a.user === user);
      yes(!!account && !!db.players[account.pilot], 'source disposable account exists');
      const profile = db.players[account.pilot];
      profile.loc = { s: 'drift', p: spawnSpot };
      profile.tutDone = true;
      profile.fitMoved = 1;
    }
    fs.writeFileSync(env.QUB3_DATA, JSON.stringify(db));
    await start();
    const auth = await api('login', { user: 'salvage10fixture', pass: 'salvage10fixture-disposable-password' });
    yes(auth.code === 200 && auth.cookie, 'real own account login cookie');
    const c = await connect(auth.cookie, 10);
    yes(
      c.welcome.protocol.minor === 10 && c.welcome.protocol.features.includes('salvage-intent'),
      'negotiated native10 salvage intent on authenticated server',
    );
    c.send({ t: 'sector' });
    const match = await until(() => c.messages.find(x => x.t === 'match'), 'source Drift match');
    const self = match.ships.find(s => s.id === match.you);
    const first = await until(() => c.messages.find(x => x.t === 'm'), 'first authoritative own state');
    yes(
      match.sector === 'drift' && Number.isSafeInteger(match.mid) && Number.isSafeInteger(self.sp),
      'source match MID and actor spawn',
    );
    const actual = new T.Vector3(...first.p);
    const near = (match.wrecks || [])
      .filter(w => w[6] === 1 && new T.Vector3(w[1], w[2], w[3]).distanceTo(actual) <= S.HACK_R)
      .sort(
        (a, b) =>
          new T.Vector3(a[1], a[2], a[3]).distanceTo(actual) - new T.Vector3(b[1], b[2], b[3]).distanceTo(actual),
      );
    yes(
      near.length > 0,
      'actual original Node generated container inside source HACK_R of fixture initial spot: ' +
        JSON.stringify({
          spot: spawnSpot,
          actual: actual.toArray(),
          active: (match.wrecks || []).filter(w => w[6] === 1).length,
          nearest: Math.min(
            Infinity,
            ...(match.wrecks || [])
              .filter(w => w[6] === 1)
              .map(w => new T.Vector3(w[1], w[2], w[3]).distanceTo(actual)),
          ),
        }),
    );
    const id = near[0][0],
      mid = match.mid,
      sp = self.sp;
    const before = c.messages.length;
    for (const request of [
      { t: 'hack', id, mid: mid - 1, sp },
      { t: 'hack', id, mid, sp: sp - 1 },
      { t: 'hack', id, mid: 'bad', sp },
      { t: 'hack', id: 'bad', mid, sp },
    ])
      c.send(request);
    await sleep(150);
    yes(
      !c.messages.slice(before).some(x => x.t === 'hk'),
      'stale and malformed hack requests never start original session',
    );
    c.send({ t: 'hack', id, mid, sp });
    let hk = await until(() => c.messages.find(x => x.t === 'hk' && x.id === id), 'real original hk challenge');
    yes(
      hk.mid === mid && hk.sp === sp && hk.seed > 0 && hk.cont === true && hk.stacks.length > 0,
      'source seed/challenge exact scope and actual original loot stacks',
    );
    let pz = S.hackGen(hk.seed, hk.cont, hk.lvl, hk.stacks.length);
    yes(pz.w === 6 && pz.h === 6 && pz.time === hk.time, 'original shared.js verifies server seeded puzzle');
    const observed = c.messages.length;
    for (const request of [
      { t: 'hackdone', clicks: [], mid, sp },
      { t: 'hackdone', clicks: Array(36).fill(0), mid: mid - 1, sp },
      { t: 'hackdone', clicks: Array(36).fill(0), mid, sp: sp - 1 },
    ])
      c.send(request);
    await sleep(150);
    yes(
      !c.messages.slice(observed).some(x => x.t === 'hkr'),
      'native malformed/stale answer cannot burn original loot or emit result',
    );
    const failed = Array(36).fill(0);
    failed[pz.src] = 1; // legitimate tile rotation blocks original left-edge power; no outcome injection.
    yes(S.hackEval(pz, failed).length === 0, 'original shared.js evaluates player failed answer');
    c.send({ t: 'hackdone', clicks: failed, mid, sp });
    const failure = await until(
      () => c.messages.find(x => x.t === 'hkr' && x.ok === false),
      'original server hack failure result',
    );
    yes(
      failure.mid === mid && failure.sp === sp && failure.xp === 3 && failure.lost,
      'Node authoritative failure/burn receipt, no client-side damage',
    );
    await until(
      () => c.messages.some(x => x.t === 'e' && x.mid === mid && x.e.some(e => e[0] === 'wk' && e[1] === id)),
      'original wk update for partially burned source container',
    );
    c.send({ t: 'hack', id, mid, sp });
    hk = await until(() => c.messages.filter(x => x.t === 'hk' && x.id === id)[1], 'real original second puzzle');
    c.send({ t: 'hackx', mid, sp });
    const abort = await until(() => c.messages.find(x => x.t === 'hkr' && x.stop === 'abort'), 'original server abort');
    yes(abort.mid === mid && abort.sp === sp && !abort.got && !abort.lost, 'abort yields no cargo or inferred reward');
    c.send({ t: 'hack', id, mid, sp });
    hk = await until(() => c.messages.filter(x => x.t === 'hk' && x.id === id)[2], 'real original third puzzle');
    pz = S.hackGen(hk.seed, hk.cont, hk.lvl, hk.stacks.length);
    const solved = pz.rot.map(r => (4 - r) & 3);
    yes(S.hackEval(pz, solved).length > 0, 'legitimate source puzzle tiles powered by player answer');
    c.send({ t: 'hackdone', clicks: solved, mid, sp });
    const success = await until(
      () => c.messages.find(x => x.t === 'hkr' && x.ok === true),
      'original Node hack success result',
    );
    yes(
      success.mid === mid && success.sp === sp && success.xp > 0 && success.nodes > 0,
      'original server-owned success and Hacking XP',
    );
    const cargo = await until(
      () => c.messages.find(x => x.t === 'cg' && Object.keys(success.got).some(key => (x.cargo?.[key] || 0) > 0)),
      'original authoritative cg cargo after accepted success',
    );
    yes(
      Object.keys(success.got).length > 0 && !!cargo,
      'cargo exists only after server hkr and cg, never from sent clicks',
    );
    const post = await until(
      () =>
        c.messages
          .filter(x => x.t === 'e' && x.mid === mid)
          .flatMap(x => x.e)
          .find(e => (e[0] === 'wk' || e[0] === 'wr') && e[1] === id && (e[0] === 'wr' || e[5] < near[0][4])),
      'original post-hack wk/wr',
    );
    yes(
      post[0] === 'wr' || (post[0] === 'wk' && post[5] >= 0),
      'original server removes emptied loot or retains source-held/full cargo; MID scoped',
    );
    c.ws.terminate();
    await sleep(120);
    const legacy = await api('login', { user: 'salvage7fixture', pass: 'salvage7fixture-disposable-password' });
    yes(legacy.code === 200 && legacy.cookie, 'separate own legacy pilot cookie');
    const seven = await connect(legacy.cookie, 7);
    yes(
      seven.welcome.protocol.minor === 7 && !seven.welcome.protocol.features.includes('salvage-intent'),
      'installed native7 remains independent from salvage10',
    );
    seven.send({ t: 'sector' });
    const oldMatch = await until(() => seven.messages.find(x => x.t === 'match'), 'legacy sector match');
    const oldSelf = oldMatch.ships.find(x => x.id === oldMatch.you);
    await until(() => seven.messages.find(x => x.t === 'm'), 'legacy first state');
    const beforeLegacyRequests = seven.messages.length;
    for (const request of ['hack', 'hackdone', 'hackx'])
      seven.send({ t: request, mid: oldMatch.mid, sp: oldSelf.sp, id, clicks: Array(36).fill(0) });
    await sleep(250);
    yes(
      !seven.messages
        .slice(beforeLegacyRequests)
        .some(x => x.t === 'hk' || x.t === 'hkr' || (x.t === 'cg' && Object.values(x.cargo || {}).some(n => n > 0))),
      'native7 can receive initial empty cg but cannot hack or obtain cargo through10 handlers',
    );
    console.log(
      'Salvage10 real original Node authenticated sockets: ' +
        checks +
        ' PASS; actual first position ' +
        JSON.stringify(first.p) +
        '; container ' +
        JSON.stringify(near[0]),
    );
  } catch (err) {
    console.error('SALVAGE10 SOCKET FAILURE:', err.stack, 'SERVER TAIL:', log.slice(-1800));
    process.exitCode = 1;
  } finally {
    await stop();
    fs.rmSync(temporary, { recursive: true, force: true });
  }
})();
