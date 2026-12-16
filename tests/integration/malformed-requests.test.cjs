// Malformed requests must fail that one request, never stop the server.
// Before this fix, any cookie that would not URI-decode (e.g. "x=%") or a request target like "//a:b"
// threw out of the HTTP handler and exited the process. Runs the real server, accounts.js and site.js.
// Run through the runner: node test-support/run.cjs --suite=malformed-requests  (uses ports 8393-8394)
'use strict';
const test = require('node:test'),
  assert = require('node:assert/strict'),
  fs = require('node:fs'),
  os = require('node:os'),
  path = require('node:path'),
  net = require('node:net'),
  { spawn } = require('node:child_process');
const WebSocket = require('ws');
const PORT = 8393,
  ADMIN_PORT = 8394,
  BASE = `http://127.0.0.1:${PORT}`;

const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-malformed-'));
let server,
  out = '';
test.before(async () => {
  server = spawn(process.execPath, ['server.js'], {
    cwd: __dirname,
    windowsHide: true,
    env: {
      ...process.env,
      HOST: '127.0.0.1',
      PORT: String(PORT),
      ADMIN_PORT: String(ADMIN_PORT),
      QUB3_DATA: path.join(dir, 'qub3.json'),
      QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
      QUB3_PLAY_PASS: 'malformed-test-only',
      QUB3_ACCOUNTS: 'on',
      QUB3_SMTP_HOST: '',
      QUB3_SMTP_USER: '',
      QUB3_SMTP_PASS: '',
    },
  });
  server.stdout.on('data', d => (out += d));
  server.stderr.on('data', d => (out += d));
  for (let i = 0; i < 100; i++) {
    try {
      if ((await fetch(BASE + '/api/health')).ok) return;
    } catch (e) {}
    await new Promise(r => setTimeout(r, 100));
  }
  throw Error('server did not start:\n' + out);
});
test.after(async () => {
  if (server && server.exitCode === null && server.signalCode === null) {
    const stopped = new Promise(resolve => server.once('exit', resolve));
    server.kill();
    await stopped;
  }
  fs.rmSync(dir, { recursive: true, force: true });
});

// send a raw request line, which fetch would normalize away; resolves with the status line
const raw = (port, target) =>
  new Promise((ok, no) => {
    const s = net.connect(port, '127.0.0.1', () =>
      s.write(`GET ${target} HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n`),
    );
    let d = '';
    s.on('data', x => (d += x));
    s.on('error', no);
    s.on('close', () => ok(d.split('\r\n')[0]));
  });
const alive = async () => {
  assert.equal(server.exitCode, null, 'server exited:\n' + out);
  assert.equal((await fetch(BASE + '/api/health')).status, 200);
};

test('a cookie that will not URI-decode is ignored, on every cookie-reading route', async () => {
  for (const cookie of ['foo=%', 'qub3_sess=%E0%A4%A', 'q3play=%']) {
    const me = await fetch(BASE + '/api/account/me', { headers: { cookie } });
    assert.equal(me.status, 200, cookie);
    assert.deepEqual(await me.json(), { account: null, tester: null });
    const play = await fetch(BASE + '/play/', { headers: { cookie }, redirect: 'manual' });
    assert.equal(play.status, 200, cookie); // retired browser route: public native download page
    const html = await play.text();
    assert.ok(html.includes('href="/download/QUB3-Launcher.exe"'));
    assert.ok(html.includes('href="/download/QUB3-Launcher-macOS.zip"'));
    assert.ok(!html.includes("const BUILD='"), 'malformed cookies never expose browser gameplay');
    await alive();
  }
});

test('a game socket with a malformed cookie is refused, not fatal', async () => {
  const ws = new WebSocket(`ws://127.0.0.1:${PORT}/ws`, { headers: { cookie: 'qub3_sess=%; q3play=%' } });
  const first = await new Promise((ok, no) => {
    ws.once('message', m => ok(JSON.parse(m)));
    ws.once('error', no);
  });
  assert.equal(first.t, 'refused');
  ws.close();
  await alive();
});

test('an unparseable request target gets 400 on the game and admin ports', async () => {
  for (const target of ['//a:b', '//[']) {
    assert.match(await raw(PORT, target), /^HTTP\/1\.1 400/, target);
    assert.match(await raw(ADMIN_PORT, target), /^HTTP\/1\.1 400/, target);
    await alive();
  }
});
