'use strict';
// Real Node account + WebSocket checks, baseline and candidate. Own disposable
// directory and dedicated ports; never connect to any external service.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const net = require('node:net');
const { execFileSync, spawn } = require('node:child_process');
const WebSocket = require('ws');
const root = path.join(__dirname, '../..');
const ports = [18710, 18711, 18712, 18713];
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-wire6-'));
const output = process.env.WIRE6_TRACE_DIR;
if (output) fs.mkdirSync(output, { recursive: true });
let child,
  log = '',
  sockets = [];
let checks = 0;
const check = (condition, label) => {
  assert.ok(condition, label);
  checks++;
};
async function until(fn, label, timeout = 9000) {
  const end = Date.now() + timeout;
  while (Date.now() < end) {
    const value = fn();
    if (value) return value;
    await sleep(20);
  }
  throw Error(`Timeout ${label}: ${log.slice(-1300)}`);
}
async function verifyPort(port) {
  await new Promise((resolve, reject) => {
    const server = net.createServer();
    server.once('error', reject);
    server.listen(port, '127.0.0.1', () => server.close(resolve));
  });
}
const envFor = (dir, index) => ({
  ...process.env,
  HOST: '127.0.0.1',
  PORT: String(ports[index * 2]),
  ADMIN_PORT: String(ports[index * 2 + 1]),
  QUB3_DATA: path.join(dir, 'db.json'),
  QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
  QUB3_NATIVE: '1',
  QUB3_ACCOUNTS: 'on',
  QUB3_TEST: '0',
  QUB3_ALLOW_FRESH: '1',
  QUB3_PLAY_PASS: 'wire6-disposable-only',
  STEAM_KEY: '',
  REQUIRE_STEAM: '',
  QUB3_MONITOR_USERS: '',
  QUB3_SMTP_HOST: '',
});
async function start(dir, index, cwd) {
  log = '';
  child = spawn(process.execPath, ['server.js'], { cwd, env: envFor(dir, index), stdio: ['ignore', 'pipe', 'pipe'] });
  child.stdout.on('data', chunk => {
    log += chunk;
  });
  child.stderr.on('data', chunk => {
    log += chunk;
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
function makeBaseline() {
  const dir = path.join(tmp, 'baseline-code');
  fs.mkdirSync(dir);
  for (const name of fs.readdirSync(root)) {
    if (name === 'server.js' || name === 'native-protocol.cjs' || name === '.git') continue;
    fs.symlinkSync(
      path.join(root, name),
      path.join(dir, name),
      fs.statSync(path.join(root, name)).isDirectory() ? 'dir' : 'file',
    );
  }
  for (const name of ['server.js', 'native-protocol.cjs'])
    fs.writeFileSync(
      path.join(dir, name),
      execFileSync('git', ['show', `e4c179e97961386e814ec8e62c333bc145ff2450:${name}`], { cwd: root }),
    );
  return dir;
}
async function api(port, op, body) {
  const res = await fetch(`http://127.0.0.1:${port}/api/account/${op}`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
  return { status: res.status, cookie: res.headers.get('set-cookie')?.split(';')[0], json: await res.json() };
}
async function socket(port, cookie, minor) {
  const ws = new WebSocket(`ws://127.0.0.1:${port}/ws`, { headers: { cookie } });
  sockets.push(ws);
  const connection = { messages: [], send: message => ws.send(JSON.stringify(message)) };
  ws.on('message', bytes => connection.messages.push(JSON.parse(bytes)));
  ws.on('error', () => {});
  await until(() => ws.readyState === WebSocket.OPEN, 'socket open');
  connection.send({ t: 'hello', protocol: { name: 'qub3-native', major: 1, minor } });
  connection.welcome = await until(() => connection.messages.find(message => message.t === 'welcome'), 'welcome');
  return connection;
}
async function runCase(name, dir, code, index, minor) {
  const port = ports[index * 2];
  await start(dir, index, code);
  const login = await api(port, 'login', { user: 'wire6test', pass: 'wire6-local-password' });
  check(login.status === 200 && login.cookie, `${name} real account login`);
  const conn = await socket(port, login.cookie, minor);
  const protocol = conn.welcome.protocol;
  if (minor === 5)
    check(
      protocol.minor === 5 &&
        protocol.features.includes('skill-requests') &&
        !protocol.features.includes('fishing-intent'),
      `${name} 1.5 welcome unchanged`,
    );
  else
    check(
      protocol.minor === 6 &&
        protocol.features.includes('skill-requests') &&
        protocol.features.includes('fishing-intent'),
      '1.6 both features',
    );
  conn.send({ t: 'sector' });
  const match = await until(() => conn.messages.find(message => message.t === 'match'), `${name} match`);
  const self = match.ships.find(ship => ship.id === match.you);
  const own = await until(() => conn.messages.find(message => message.t === 'm'), `${name} own ship`);
  check(
    match.sector === 'haven' && Number.isSafeInteger(match.mid) && Number.isSafeInteger(self.sp) && own.sp === self.sp,
    `${name} scoped Haven ${JSON.stringify({ sector: match.sector, id: match.mid, mid: match.mid, shipSp: self?.sp, ownSp: own.sp })}`,
  );
  const write = (bits, seq) =>
    conn.send({
      t: 'in',
      mid: match.mid,
      sp: self.sp,
      c: [[seq, 0, 0, 0, 0, 0, 0, false, bits, Date.now(), 0, 0, -1, 0, 0, -1]],
      tg: 0,
    });
  const tag = 'unknown-offer';
  for (const t of ['fishx', 'fishTag', 'fishKeep', 'fishMark']) {
    conn.send({ t, tag, mid: match.mid - 1, sp: self.sp });
    conn.send({ t, tag, mid: match.mid, sp: self.sp - 1 });
    conn.send({ t, tag });
  }
  let seq = 0;
  conn.send({
    t: 'in',
    mid: match.mid - 1,
    sp: self.sp,
    c: [[7777, 0, 0, 0, 0, 0, 0, false, 33, Date.now(), 0, 0, -1, 0, 0, -1]],
    tg: 0,
  });
  conn.send({
    t: 'in',
    mid: match.mid,
    sp: self.sp - 1,
    c: [[7778, 0, 0, 0, 0, 0, 0, false, 33, Date.now(), 0, 0, -1, 0, 0, -1]],
    tg: 0,
  });
  await sleep(150);
  check(!conn.messages.some(m => m.t === 'm' && m.ack >= 7777), `${name} stale MID/spawn input ignored`);
  write(0, ++seq);
  await until(() => conn.messages.some(m => m.t === 'm' && m.ack >= seq), `${name} initial ACK`);
  // Real positive cast only for 1.6; 1.5 is an unchanged negative control.
  write(33, ++seq);
  await until(() => conn.messages.some(m => m.t === 'm' && m.ack >= seq), `${name} tool ACK`);
  await sleep(350);
  const first = conn.messages.find(m => m.t === 'fs' && m.ph === 'wait');
  if (minor === 6) check(!!first, 'original server cast emits private fs with fitted rig');
  else check(!first, `${name} 1.5 cannot cast`);
  write(0, ++seq);
  await until(() => conn.messages.some(m => m.t === 'm' && m.ack >= seq), `${name} release ACK`);
  if (minor === 6) {
    conn.send({ t: 'fishx', mid: match.mid - 1, sp: self.sp });
    conn.send({ t: 'fishx', mid: match.mid, sp: self.sp - 1 });
    conn.send({ t: 'fishx', mid: match.mid });
    await sleep(200);
    check(!conn.messages.some(m => m.t === 'fs' && m.ph === null), 'stale/missing fishx cannot end line');
    conn.send({ t: 'fishx', mid: match.mid, sp: self.sp });
    await until(() => conn.messages.some(m => m.t === 'fs' && m.ph === null), 'valid fishx original end receipt');
    const beforeInvalid = conn.messages.filter(m => m.t === 'fs' && m.ph === 'wait').length;
    for (const bits of [32 | 2, 32 | 1 | 2, 32]) {
      write(0, ++seq);
      await until(() => conn.messages.some(m => m.t === 'm' && m.ack >= seq), 'tool release ACK');
      write(bits, ++seq);
      await until(() => conn.messages.some(m => m.t === 'm' && m.ack >= seq), 'malformed tool ACK');
      await sleep(110);
    }
    check(
      conn.messages.filter(m => m.t === 'fs' && m.ph === 'wait').length === beforeInvalid,
      '32|2, 32|1|2 and 32 without primary cannot cast',
    );
    const bareLogin = await api(port, 'login', { user: 'wire6bare', pass: 'wire6-bare-password' });
    check(bareLogin.status === 200 && bareLogin.cookie, 'unfitted account login');
    const bare = await socket(port, bareLogin.cookie, 6);
    bare.send({ t: 'sector' });
    const bm = await until(() => bare.messages.find(m => m.t === 'match'), 'bare Haven match');
    const bs = bm.ships.find(s => s.id === bm.you);
    check(bm.sector === 'haven' && bs.lo && bs.sp >= 0 && bm.mid >= 0, 'unfitted control in same Haven sector');
    bare.send({
      t: 'in',
      mid: bm.mid,
      sp: bs.sp,
      tg: 0,
      c: [[1, 0, 0, 0, 0, 0, 0, false, 33, Date.now(), 0, 0, -1, 0, 0, -1]],
    });
    await until(() => bare.messages.some(m => m.t === 'm' && m.ack >= 1), 'unfitted ACK');
    await sleep(150);
    check(!bare.messages.some(m => m.t === 'fs' && m.ph === 'wait'), 'unfitted native 32|1 cannot cast/mine/fire');
  }
  const trace = {
    name,
    welcome: protocol,
    match: { id: match.mid, sector: match.sector, sp: self.sp },
    receipts: conn.messages
      .filter(m => ['fs', 'fcatch', 'peachTrail', 'peachPocket', 'peachMark'].includes(m.t))
      .map(m => ({ t: m.t, ph: m.ph ?? undefined })),
    ack: seq,
  };
  if (output) fs.writeFileSync(path.join(output, `${name}.json`), JSON.stringify(trace, null, 2));
  await stop();
  return trace;
}
(async () => {
  try {
    for (const port of ports) await verifyPort(port); // fail if any belongs to another process
    const baselineCode = makeBaseline();
    const baselineData = path.join(tmp, 'base-data');
    fs.mkdirSync(baselineData);
    await start(baselineData, 0, baselineCode);
    const signup = await api(ports[0], 'signup', {
      user: 'wire6test',
      name: 'Wire Pilot',
      pass: 'wire6-local-password',
      invite: 'wire6-disposable-only',
    });
    check(signup.status === 200, `fixture signup ${JSON.stringify(signup.json)}`);
    const bareSignup = await api(ports[0], 'signup', {
      user: 'wire6bare',
      name: 'Wire Bare',
      pass: 'wire6-bare-password',
      invite: 'wire6-disposable-only',
    });
    check(bareSignup.status === 200, 'unfitted seed account signup');
    await stop();
    const original = JSON.parse(fs.readFileSync(path.join(baselineData, 'db.json'), 'utf8'));
    const account = Object.values(original.accounts).find(a => a.user === 'wire6test');
    check(!!account && !!original.players[account.pilot], 'disposable pilot persisted');
    const pilot = original.players[account.pilot];
    pilot.fit = { ...(pilot.fit || {}), tool: 'rig1' };
    pilot.skills = {
      ...(pilot.skills || {}),
      fishing: require(path.join(root, 'shared.js'))(require('three')).XP_AT[60],
    };
    const fixture = { exports: null };
    const spotSource = fs
      .readFileSync(path.join(root, 'tests/fixtures/fish-test-spots.cjs'), 'utf8')
      .replace("require('./shared')", `require(${JSON.stringify(path.join(root, 'shared.js'))})`);
    require('node:vm').runInNewContext(spotSource, { require, module: fixture });
    pilot.loc = { s: 'haven', p: fixture.exports('haven') };
    pilot.tutDone = true;
    pilot.fitMoved = 1;
    const bareAccount = Object.values(original.accounts).find(a => a.user === 'wire6bare');
    check(!!bareAccount && !!original.players[bareAccount.pilot], 'unfitted pilot persisted');
    const barePilot = original.players[bareAccount.pilot];
    barePilot.loc = { s: 'haven', p: pilot.loc.p };
    barePilot.fit = { ...(barePilot.fit || {}), tool: null };
    barePilot.tutDone = true;
    barePilot.fitMoved = 1;
    fs.writeFileSync(path.join(baselineData, 'db.json'), JSON.stringify(original));
    const candidateData = path.join(tmp, 'candidate-data');
    fs.mkdirSync(candidateData);
    fs.copyFileSync(path.join(baselineData, 'db.json'), path.join(candidateData, 'db.json'));
    const before = await runCase('baseline-5', baselineData, baselineCode, 0, 5);
    const after = await runCase('candidate-5', candidateData, root, 1, 5);
    check(
      JSON.stringify({ welcome: before.welcome, match: before.match, receipts: before.receipts, ack: before.ack }) ===
        JSON.stringify({ welcome: after.welcome, match: after.match, receipts: after.receipts, ack: after.ack }),
      'authenticated baseline/candidate 1.5 recording unchanged',
    );
    const candidateSix = path.join(tmp, 'candidate-six-data');
    fs.mkdirSync(candidateSix);
    fs.writeFileSync(path.join(candidateSix, 'db.json'), JSON.stringify(original));
    await runCase('candidate-6', candidateSix, root, 1, 6);
    console.log(`PASS ${checks} authenticated baseline/candidate socket checks; disposable data ${tmp}`);
  } catch (error) {
    console.error(error.stack, '\nSERVER LOG:', log.slice(-2500), '\nDISPOSABLE DATA:', tmp);
    process.exitCode = 1;
  } finally {
    await stop();
    fs.rmSync(tmp, { recursive: true, force: true });
  }
})();
