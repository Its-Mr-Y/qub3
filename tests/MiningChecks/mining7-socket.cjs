'use strict';
// Own temporary account/DB/ledger and loopback ports only. Original Node server
// alone emits vx/cg. Never use a fixture or account outside this disposable run.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const net = require('node:net');
const { spawn } = require('node:child_process');
const WebSocket = require('ws');
const { isolatedEnvironment } = require('../../test-support/environment.cjs');
const T = require('three');
const root = path.join(__dirname, '../..');
const S = require(path.join(root, 'shared.js'))(T);
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-mining7-'));
// Composition probe uses its own reserved local port and fresh fixture; the reviewed
// mining7 test still runs unchanged by default when no opt-in env is present.
const probeMinor =
  process.env.QUB3_COMPOSE9_MINING_TEST === '1' ? 9 : process.env.QUB3_SOCIAL8_MINING_TEST === '1' ? 8 : 7;
const gamePort = Number(process.env.QUB3_MINING_TEST_PORT || '18720');
if (!Number.isInteger(gamePort) || gamePort < 1024 || gamePort > 65534) throw Error('Expected disposable game port');
let child,
  log = '',
  sockets = [],
  checks = 0;
const check = (ok, name) => {
  assert.ok(ok, name);
  checks++;
};
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
async function until(fn, name, timeout = 10000) {
  const end = Date.now() + timeout;
  while (Date.now() < end) {
    const value = fn();
    if (value) return value;
    await sleep(20);
  }
  throw Error(`Timeout ${name}: ${log.slice(-1400)}`);
}
async function free(port) {
  await new Promise((resolve, reject) => {
    const server = net.createServer();
    server.once('error', reject);
    server.listen(port, '127.0.0.1', () => server.close(resolve));
  });
}
const env = {
  ...isolatedEnvironment(process.env, tmp),
  HOST: '127.0.0.1',
  PORT: String(gamePort),
  ADMIN_PORT: String(gamePort + 1),
  QUB3_DATA: path.join(tmp, 'db.json'),
  QUB3_LEDGER: path.join(tmp, 'ledger.jsonl'),
  QUB3_NATIVE: '1',
  QUB3_ACCOUNTS: 'on',
  QUB3_TEST: '0',
  QUB3_ALLOW_FRESH: '1',
  QUB3_PLAY_PASS: 'mining7-disposable-only',
  STEAM_KEY: '',
  REQUIRE_STEAM: '',
  QUB3_MONITOR_USERS: '',
  QUB3_SMTP_HOST: '',
};
async function start() {
  log = '';
  child = spawn(process.execPath, ['server.js'], { cwd: root, env, stdio: ['ignore', 'pipe', 'pipe'] });
  child.stdout.on('data', b => {
    log += b;
  });
  child.stderr.on('data', b => {
    log += b;
  });
  await until(() => log.includes('QUB3 server on') && log.includes('admin API on'), 'server startup');
}
async function stop() {
  for (const ws of sockets) ws.terminate();
  sockets = [];
  if (child && child.exitCode === null) {
    const ended = new Promise(resolve => child.once('exit', resolve));
    child.kill('SIGTERM');
    await ended;
  }
  child = null;
}
async function api(op, body) {
  const response = await fetch('http://127.0.0.1:' + gamePort + '/api/account/' + op, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
  return {
    status: response.status,
    json: await response.json(),
    cookie: response.headers.get('set-cookie')?.split(';')[0],
  };
}
async function connect(cookie, minor) {
  const ws = new WebSocket('ws://127.0.0.1:' + gamePort + '/ws', { headers: { cookie } });
  sockets.push(ws);
  const messages = [];
  ws.on('message', b => messages.push(JSON.parse(b)));
  ws.on('error', () => {});
  await until(() => ws.readyState === WebSocket.OPEN, 'WebSocket open');
  const send = body => ws.send(JSON.stringify(body));
  send({ t: 'hello', protocol: { name: 'qub3-native', major: 1, minor } });
  const welcome = await until(() => messages.find(m => m.t === 'welcome'), `${minor} welcome`);
  return { messages, send, welcome, ws };
}
const f = S.genField(S.SECTORS.haven.seed, S.SECTORS.haven);
let spot, aim, wanted;
for (const a of f) {
  const radial = a.c.clone().normalize();
  for (const distance of [a.r + 30, a.r + 45, a.r + 70]) {
    const point = a.c.clone().addScaledVector(radial, distance);
    const direction = point.clone().negate().normalize();
    const hit = S.rayVoxel(f, new Map(), point, direction, S.MINE_RANGE);
    if (hit && hit.a.id === a.id && hit.t >= 5) {
      spot = point.toArray();
      aim = direction.toArray();
      wanted = hit;
      break;
    }
  }
  if (wanted) break;
}
(async () => {
  try {
    await free(gamePort);
    await free(gamePort + 1);
    check(!!wanted, 'source-generated asteroid ray aligned to spawn');
    await start();
    for (const [user, name] of [
      ['mining6', 'Mining Six'],
      ['mining7', 'Mining Seven'],
      ['miningrig', 'Mining Rig'],
      ['mininghub6', 'Mining Hub Six'],
      ['mininghub7', 'Mining Hub Seven'],
    ]) {
      const result = await api('signup', {
        user,
        name,
        pass: user + '-disposable-password',
        invite: 'mining7-disposable-only',
      });
      check(result.status === 200, 'disposable signup ' + user + ': ' + JSON.stringify(result.json));
    }
    await stop();
    const db = JSON.parse(fs.readFileSync(env.QUB3_DATA, 'utf8'));
    for (const user of ['mining6', 'mining7']) {
      const account = Object.values(db.accounts).find(a => a.user === user);
      check(account && db.players[account.pilot], 'disposable pilot exists ' + user);
      const p = db.players[account.pilot];
      p.fit = { ...(p.fit || {}), tool: null };
      p.skills = { ...(p.skills || {}), mining: S.XP_AT[60] };
      p.loc = { s: 'haven', p: spot };
      p.tutDone = true;
      p.fitMoved = 1;
    }
    for (const user of ['mininghub6', 'mininghub7']) {
      const account = Object.values(db.accounts).find(a => a.user === user);
      check(account && db.players[account.pilot], 'disposable Hub pilot exists ' + user);
      const p = db.players[account.pilot];
      p.fit = { ...(p.fit || {}), tool: null };
      p.loc = { s: 'hub', p: S.sectorSpot('hub', 'menu').p };
      p.tutDone = true;
      p.fitMoved = 1;
    }
    // Source's own fish test spot, not a fabricated whale/catch location.
    const fishModule = { exports: null };
    const spotSource = fs
      .readFileSync(path.join(root, 'tests/fixtures/fish-test-spots.cjs'), 'utf8')
      .replace("require('./shared')", `require(${JSON.stringify(path.join(root, 'shared.js'))})`);
    require('node:vm').runInNewContext(spotSource, { require, module: fishModule });
    const rigAccount = Object.values(db.accounts).find(a => a.user === 'miningrig');
    const rigPilot = db.players[rigAccount.pilot];
    rigPilot.fit = { ...(rigPilot.fit || {}), tool: 'rig1' };
    rigPilot.skills = { ...(rigPilot.skills || {}), fishing: S.XP_AT[60] };
    rigPilot.loc = { s: 'haven', p: fishModule.exports('haven') };
    rigPilot.tutDone = true;
    rigPilot.fitMoved = 1;
    fs.writeFileSync(env.QUB3_DATA, JSON.stringify(db));
    await start();
    for (const [minor, user] of [
      [6, 'mining6'],
      [probeMinor, 'mining7'],
    ]) {
      const login = await api('login', { user, pass: user + '-disposable-password' });
      check(login.status === 200 && login.cookie, 'real cookie login ' + user);
      const c = await connect(login.cookie, minor);
      check(c.welcome.protocol.minor === minor, `negotiated exact 1.${minor}`);
      if (minor >= 7) check(c.welcome.protocol.features.includes('mining-intent'), 'mining7 explicit feature');
      else check(!c.welcome.protocol.features.includes('mining-intent'), 'fishing6 not mining');
      c.send({ t: 'sector' });
      const match = await until(() => c.messages.find(m => m.t === 'match'), `${user} match`);
      const self = match.ships.find(s => s.id === match.you);
      check(match.sector === 'haven' && Number.isSafeInteger(match.mid) && self.sp >= 0, 'scoped Haven');
      const latest = await until(() => c.messages.find(m => m.t === 'm'), `${user} initial own state`);
      check(
        S.rayVoxel(f, new Map(), new T.Vector3(...latest.p), new T.Vector3(...aim), S.MINE_RANGE)?.a.id === wanted.a.id,
        'actual server resumed near source-authored ray',
      );
      let seq = 0;
      const write = (bits, n, mid = match.mid, sp = self.sp) =>
        c.send({ t: 'in', mid, sp, c: [[n, 0, 0, 0, 0, 0, 0, false, bits, Date.now(), ...aim, ...aim]], tg: 0 });
      write(33, 7777, match.mid - 1);
      write(33, 7778, match.mid, self.sp - 1);
      await sleep(150);
      check(!c.messages.some(m => m.t === 'm' && m.ack >= 7777), 'stale MID/spawn ignored');
      write(0, ++seq);
      await until(() => c.messages.some(m => m.t === 'm' && m.ack >= seq), 'released ACK');
      const before = c.messages.flatMap(m => (m.t === 'e' ? m.e || [] : [])).filter(e => e[0] === 'vx').length;
      write(34, ++seq); // Original non-rig secondary tool fire MUST mine, not shoot.
      await until(() => c.messages.some(m => m.t === 'm' && m.ack >= seq), `${user} tool ACK`);
      if (minor >= 7) {
        await until(() => c.messages.some(m => m.t === 'cg' && (m.cargo?.ferrite || 0) > 0), 'Node ore cg');
        const ev = c.messages.flatMap(m => (m.t === 'e' ? m.e || [] : []));
        check(
          ev.some(e => e[0] === 'vx' && e[1] === wanted.a.id),
          'Node authoritative vx only on mining7',
        );
        check(!ev.some(e => e[0] === 'f' || e[0] === 'bz'), 'secondary tool cannot fire weapon');
      } else {
        await sleep(300);
        check(
          c.messages.flatMap(m => (m.t === 'e' ? m.e || [] : [])).filter(e => e[0] === 'vx').length === before,
          '6 non-rig tool denied, no ore',
        );
        check(!c.messages.some(m => m.t === 'cg' && (m.cargo?.ferrite || 0) > 0), '6 no speculative cargo');
      }
      c.ws.terminate();
      await sleep(120);
    }
    for (const minor of [6, probeMinor]) {
      const user = minor === 6 ? 'mininghub6' : 'mininghub7';
      const login = await api('login', { user, pass: user + '-disposable-password' });
      check(login.status === 200 && login.cookie, 'disposable Hub cookie ' + user);
      const c = await connect(login.cookie, minor);
      check(c.welcome.protocol.minor === minor, 'Hub protocol exact minor ' + minor);
      c.send({ t: 'sector' });
      const match = await until(() => c.messages.find(m => m.t === 'match'), user + ' match');
      const own = match.ships.find(s => s.id === match.you);
      check(match.sector === 'hub' && own && own.sp >= 0, 'auth Hub source spawn ' + minor);
      const send = (bits, seq, mid = match.mid, sp = own.sp) =>
        c.send({
          t: 'in',
          mid,
          sp,
          c: [[seq, 0, 0, 0, 0, 0, 0, false, bits, Date.now(), 0, 1, 0, 0, 1, 0]],
          tg: 0,
        });
      send(33, 7777, match.mid - 1);
      send(33, 7778, match.mid, own.sp - 1);
      await sleep(150);
      check(!c.messages.some(m => m.t === 'm' && m.ack >= 7777), 'Hub stale MID/spawn never acknowledged');
      send(0, 1);
      await until(() => c.messages.some(m => m.t === 'm' && m.ack >= 1), user + ' released ACK');
      send(33, 2);
      await until(() => c.messages.some(m => m.t === 'm' && m.ack >= 2), user + ' primary tool ACK');
      send(0, 3);
      await until(() => c.messages.some(m => m.t === 'm' && m.ack >= 3), user + ' release ACK');
      send(34, 4);
      await until(() => c.messages.some(m => m.t === 'm' && m.ack >= 4), user + ' secondary tool ACK');
      const events = c.messages.flatMap(m => (m.t === 'e' ? m.e || [] : []));
      check(
        !events.some(e => e[0] === 'vx') &&
          !c.messages.some(m => m.t === 'cg' && Object.values(m.cargo || {}).some(n => Number(n) > 0)),
        'source Hub asteroid field absent; no speculative ore/cargo on either minor',
      );
      check(!events.some(e => e[0] === 'f' || e[0] === 'bz'), 'Hub tool input cannot degrade to gun');
      // An ACK does NOT prove whether the server called Match.mine or hit a whale.
      // Executed original dispatch/Match.mine/whaleContact tests cover that source route.
      c.ws.terminate();
      await sleep(120);
    }
    const rigLogin = await api('login', { user: 'miningrig', pass: 'miningrig-disposable-password' });
    check(rigLogin.status === 200 && rigLogin.cookie, 'real fitted-rig account');
    const rig = await connect(rigLogin.cookie, probeMinor);
    check(
      rig.welcome.protocol.minor === probeMinor && rig.welcome.protocol.features.includes('fishing-intent'),
      '7/8/9 keep fishing capability',
    );
    rig.send({ t: 'sector' });
    const rigMatch = await until(() => rig.messages.find(m => m.t === 'match'), 'rig match');
    const rigShip = rigMatch.ships.find(s => s.id === rigMatch.you);
    const sendRig = (bits, seq) =>
      rig.send({
        t: 'in',
        mid: rigMatch.mid,
        sp: rigShip.sp,
        c: [[seq, 0, 0, 0, 0, 0, 0, false, bits, Date.now(), 0, 0, -1, 0, 0, -1]],
        tg: 0,
      });
    sendRig(34, 1);
    await until(() => rig.messages.some(m => m.t === 'm' && m.ack >= 1), 'rig secondary ACK');
    check(!rig.messages.some(m => m.t === 'fs' && m.ph === 'wait'), 'rig32|2 cannot accidentally cast');
    sendRig(0, 2);
    await until(() => rig.messages.some(m => m.t === 'm' && m.ack >= 2), 'rig release ACK');
    sendRig(33, 3);
    await until(() => rig.messages.some(m => m.t === 'fs' && m.ph === 'wait'), 'rig32|1 cast on7/8/9');
    check(
      !rig.messages.flatMap(m => (m.t === 'e' ? m.e || [] : [])).some(e => e[0] === 'vx'),
      '7 fitted fishing rig is never mining',
    );
    rig.ws.terminate();
    console.log('Mining authenticated socket checks=' + checks + ' original Node outcomes; disposable data ' + tmp);
  } catch (error) {
    console.error(error.stack, '\nSERVER LOG', log.slice(-2400), '\nDISPOSABLE DATA', tmp);
    process.exitCode = 1;
  } finally {
    await stop();
    fs.rmSync(tmp, { recursive: true, force: true });
  }
})();
