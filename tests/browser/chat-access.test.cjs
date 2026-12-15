const fs = require('fs'),
  path = require('path'),
  assert = require('node:assert/strict'),
  crypto = require('crypto'),
  { spawn, execFileSync } = require('child_process'),
  WebSocket = require('ws');
const dir = fs.mkdtempSync(path.join(__dirname, 'test-data-')),
  db = path.join(dir, 'qub3.json'),
  registry = path.join(dir, 'testers.json');
const env = {
  ...process.env,
  QUB3_DATA: db,
  QUB3_PLAY_PASS: 'fixture-shared',
  HOST: '127.0.0.1',
  PORT: '8132',
  ADMIN_PORT: '8133',
  PIRATES: '0',
  RIM_HUNTERS: '0',
  QUB3_TEST: '0',
};
fs.writeFileSync(registry, JSON.stringify({ secret: crypto.randomBytes(32).toString('hex'), testers: [] }));
const cli = (...args) =>
  execFileSync(process.execPath, ['testers.js', ...args], { cwd: __dirname, env, windowsHide: true }).toString();
const reg = () => JSON.parse(fs.readFileSync(registry));
const pass = n => console.log('PASS ' + n),
  sleep = ms => new Promise(r => setTimeout(r, ms));
cli('add', 'restricted', 'starship');
assert.equal(reg().testers[0].chatDisabled, true);
pass('new starship codes are automatically restricted');
cli('reset', 'restricted', 'fixture-rotated');
assert.equal(reg().testers[0].chatDisabled, true);
pass('restriction survives code rotation');
cli('add', 'normal', 'fixture-normal');
cli('add', 'future', 'fixture-future');
cli('reset', 'future', 'starship');
assert.equal(reg().testers.find(t => t.label === 'future').chatDisabled, true);
pass('resetting a code to starship also restricts it');
let server,
  log = '',
  browser;
const sockets = [];
function start(accounts = 'on') {
  log = '';
  server = spawn(process.execPath, ['server.js'], {
    cwd: __dirname,
    windowsHide: true,
    env: { ...env, QUB3_ACCOUNTS: accounts },
  });
  server.stdout.on('data', d => (log += d));
  server.stderr.on('data', d => (log += d));
  return until(() => log.includes('QUB3 server on'));
}
async function stop() {
  for (const s of sockets) s.ws.terminate();
  if (server && server.exitCode === null) {
    const ended = new Promise(r => server.once('exit', r));
    server.kill();
    await ended;
  }
}
async function until(fn, ms = 10000) {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    const r = fn();
    if (r) return r;
    await sleep(40);
  }
  throw Error('Timed out; log=' + log.slice(-2500));
}
const base = 'http://127.0.0.1:8132';
async function api(op, body, cookie) {
  const r = await fetch(base + '/api/account/' + op, {
    method: 'POST',
    headers: { 'content-type': 'application/json', ...(cookie ? { cookie } : {}) },
    body: JSON.stringify(body),
  });
  const j = await r.json();
  assert.equal(r.status, 200, JSON.stringify(j));
  return { j, cookie: r.headers.get('set-cookie')?.split(';')[0] };
}
async function signup(user, invite, cookie) {
  return api('signup', { user, name: user, pass: 'fixture-test-password', ...(invite ? { invite } : {}) }, cookie);
}
async function gate(pw) {
  const r = await fetch(base + '/play/login', {
    method: 'POST',
    redirect: 'manual',
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ password: pw }),
  });
  assert.equal(r.status, 303);
  return r.headers.get('set-cookie').split(';')[0];
}
async function socket(cookie, hello = {}) {
  const ws = new WebSocket('ws://127.0.0.1:8132/ws', { headers: { cookie } }),
    s = { ws, msgs: [], send: o => ws.send(JSON.stringify(o)) };
  sockets.push(s);
  ws.on('error', e => {
    s.error = e;
  });
  ws.on('message', d => s.msgs.push(JSON.parse(d)));
  await until(() => ws.readyState === 1);
  s.send({ t: 'hello', ...hello });
  await until(() => s.msgs.find(m => m.t === 'welcome'));
  s.welcome = s.msgs.find(m => m.t === 'welcome');
  if (!s.welcome.prof.named) {
    s.send({ t: 'pname', callsign: hello.callsign || 'LegacyPilot' });
    await until(() => s.msgs.some(m => m.t === 'pname' && m.ok));
  }
  s.send({ t: 'sector', s: 'hub' });
  await until(() => s.msgs.find(m => m.t === 'match'));
  return s;
}
async function checkChat(blocked, a, b) {
  for (const s of [blocked, a, b]) s.msgs = [];
  blocked.send({ t: 'chat', msg: 'forged restricted message' });
  await until(() => blocked.msgs.some(m => m.t === 'note' && /unavailable/.test(m.msg)));
  await sleep(200);
  assert.ok(!a.msgs.some(m => m.t === 'chat'));
  assert.ok(!b.msgs.some(m => m.t === 'chat'));
  a.send({ t: 'chat', msg: 'ordinary message' });
  await until(() => b.msgs.some(m => m.t === 'chat' && m.msg === 'ordinary message'));
  await sleep(200);
  assert.ok(!blocked.msgs.some(m => m.t === 'chat'));
  pass('server blocks sending and receiving; normal tester chat works');
}
(async () => {
  await start();
  const restricted = await signup('restrictedpilot', 'starship');
  assert.equal(restricted.j.account.chatDisabled, true);
  const normal = await signup('normalpilot', 'fixture-normal'),
    other = await signup('otherpilot', 'fixture-normal');
  assert.equal(normal.j.account.chatDisabled, false);
  const gc = await gate('starship'),
    viaGate = await signup('gatepilot', null, gc);
  assert.equal(viaGate.j.account.chatDisabled, true);
  pass('direct signup and tester gate signup persist the restriction');
  let blocked = await socket(restricted.cookie),
    a = await socket(normal.cookie),
    b = await socket(other.cookie);
  assert.equal(blocked.welcome.chatDisabled, true);
  assert.equal(a.welcome.chatDisabled, false);
  await checkChat(blocked, a, b);
  await sleep(1700);
  let data = JSON.parse(fs.readFileSync(db));
  assert.equal(Object.values(data.accounts).find(x => x.user === 'restrictedpilot').chatDisabled, true);
  pass('account restriction is saved to disk');
  // A restricted tester gate cannot be combined with a different account to bypass chat restrictions.
  const crossed = await socket(other.cookie + '; ' + gc);
  assert.equal(crossed.welcome.chatDisabled, true);
  pass('restricted gate cannot borrow an unrestricted account');
  cli('reset', 'future', 'fixture-after-use');
  await sleep(2100);
  const signed = await api('login', { user: 'restrictedpilot', pass: 'fixture-test-password' });
  blocked = await socket(signed.cookie);
  assert.equal(blocked.welcome.chatDisabled, true);
  pass('new login and rotated tester code preserve restriction');
  // Production browser: hidden controls, keyboard blocked, and normal chat still opens.
  const { launchBrowser, browserExecutable } = require('./test-support/browser.cjs');
  browser = await launchBrowser({
    headless: true,
    executablePath: browserExecutable,
    args: ['--enable-webgl', '--ignore-gpu-blocklist'],
  });
  for (const [cookie, denied] of [
    [signed.cookie, true],
    [normal.cookie, false],
  ]) {
    const context = await browser.newContext();
    const [name, value] = cookie.split('=');
    await context.addCookies([{ name, value, url: base, httpOnly: true, sameSite: 'Lax' }]);
    const page = await context.newPage(),
      errors = [];
    page.on('pageerror', e => errors.push(e.message));
    await page.goto(base + '/play/');
    await page.waitForSelector('#hud.on', { timeout: 60000 });
    await page.keyboard.press('Enter');
    await sleep(300);
    assert.equal(await page.locator('#chatin').isVisible(), !denied);
    if (denied) assert.equal(await page.locator('#chat').isVisible(), false);
    assert.deepEqual(errors, []);
    await context.close();
  }
  pass('production browser hides restricted chat and blocks Enter; normal chat opens');
  await browser.close();
  browser = null;
  await sleep(1700);
  await stop();
  await start();
  const relog = await api('login', { user: 'restrictedpilot', pass: 'fixture-test-password' });
  assert.equal((await socket(relog.cookie)).welcome.chatDisabled, true);
  pass('restriction survives service restart');
  await sleep(1700);
  await stop();
  await start('off');
  const legacyCookie = await gate('fixture-rotated');
  let legacy = await socket(legacyCookie, { callsign: 'LegacyPilot' });
  assert.equal(legacy.welcome.chatDisabled, true);
  const token = legacy.welcome.token;
  await sleep(1700);
  legacy.ws.terminate();
  const normalGate = await gate('fixture-normal');
  legacy = await socket(normalGate, { token, callsign: 'LegacyPilot' });
  assert.equal(legacy.welcome.chatDisabled, true);
  pass('legacy pilot remains restricted after changing tester cookies');
  assert.ok(!/handler error|match step error/.test(log));
  console.log('ALL CHAT ACCESS CHECKS PASSED');
})()
  .catch(e => {
    console.error(e);
    process.exitCode = 1;
  })
  .finally(async () => {
    if (browser) await browser.close();
    await stop();
    fs.writeFileSync(path.join(dir, 'server.log'), log);
    console.log('Test artifacts: ' + dir);
  });
