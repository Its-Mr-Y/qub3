// Exercises ORIGINAL server startup, fresh signup, offline seed, restart and cleanup on loopback only.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { spawn } = require('node:child_process');
const fs = require('node:fs');
const net = require('node:net');
const WebSocket = require('ws');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const S = require(path.join(root, 'shared.js'))(require(path.join(root, 'node_modules/three')));
const tool = path.join(root, 'native/tools/fishing-smoke-server.cjs');
async function port() {
  const sock = net.createServer();
  await new Promise((resolve, reject) => sock.once('error', reject).listen(0, '127.0.0.1', resolve));
  const p = sock.address().port;
  await new Promise(resolve => sock.close(resolve));
  return p < 65535 ? p : port();
}
async function one(noRig) {
  const p = await port();
  const child = spawn(process.execPath, [tool, String(p), ...(noRig ? ['--no-rig'] : [])], {
    cwd: root,
    env: { ...process.env, QUB3_DATA: '/tmp/MUST-NOT-USE-real-player.json' },
    stdio: ['ignore', 'pipe', 'pipe'],
  });
  let out = '',
    err = '';
  child.stdout.on('data', b => {
    out += b.toString();
  });
  child.stderr.on('data', b => {
    err += b.toString();
  });
  try {
    const until = Date.now() + 25000;
    while (!out.includes('DISPOSABLE FISHING') && Date.now() < until && child.exitCode === null)
      await new Promise(resolve => setTimeout(resolve, 60));
    assert.match(out, /DISPOSABLE FISHING/, 'original disposable server failed to start: ' + err.slice(0, 600));
    const match = out.match(/Temporary directory: ([^\r\n]+)/i) || out.match(/temporary directory: ([^\r\n]+)/);
    assert.ok(match, 'fixture must identify own temporary directory');
    const dir = match[1];
    const db = JSON.parse(fs.readFileSync(path.join(dir, 'qub3.json'), 'utf8'));
    const pilots = Object.values(db.players);
    assert.equal(pilots.length, 1);
    const pilot = pilots[0];
    assert.equal(pilot.callsign, 'Native Fixture');
    assert.equal(pilot.fit.tool, noRig ? null : 'rig1');
    assert.equal(pilot.bait?.item ?? null, noRig ? null : 'flashBait');
    assert.equal(pilot.bait?.n ?? null, noRig ? null : 10);
    if (!noRig) {
      assert.equal(S.levelOf(pilot.skills.fishing), S.fishMin('drift'));
      assert.equal(S.CRAFT[pilot.fit.tool]?.fam, 'rig');
      assert.ok(pilot.bait.n <= S.BAIT_CAP);
    }
    const r = await fetch('http://127.0.0.1:' + p + '/api/version');
    assert.equal(r.status, 200, 'source Node server must serve real route after restart');
    const login = await fetch('http://127.0.0.1:' + p + '/api/account/login', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ user: 'nativefixture', pass: 'fixture-native-password' }),
    });
    assert.equal(login.status, 200, 'actual restarted fresh account sign-in');
    const cookie = login.headers.get('set-cookie')?.split(';')[0];
    assert.ok(cookie, 'actual account cookie required for 1.6 WebSocket');
    const ws = new WebSocket('ws://127.0.0.1:' + p + '/ws', { headers: { cookie } });
    const received = [];
    ws.on('message', bytes => received.push(JSON.parse(bytes)));
    try {
      await new Promise((resolve, reject) => {
        ws.once('open', resolve);
        ws.once('error', reject);
      });
      ws.send(JSON.stringify({ t: 'hello', protocol: { name: 'qub3-native', major: 1, minor: 6 } }));
      let until = Date.now() + 8000;
      while (!received.some(m => m.t === 'welcome') && Date.now() < until)
        await new Promise(resolve => setTimeout(resolve, 40));
      const welcome = received.find(m => m.t === 'welcome');
      assert.equal(welcome?.protocol?.minor, 6, 'genuine 1.6 capability');
      assert.ok(welcome.protocol.features.includes('fishing-intent'));
      assert.equal(welcome.prof?.fit?.tool ?? null, noRig ? null : 'rig1', 'accepted server welcome fit');
      assert.equal(welcome.prof?.bait?.item ?? null, noRig ? null : 'flashBait');
      ws.send(JSON.stringify({ t: 'sector' }));
      until = Date.now() + 8000;
      while (!received.some(m => m.t === 'match') && Date.now() < until)
        await new Promise(resolve => setTimeout(resolve, 40));
      const match = received.find(m => m.t === 'match');
      assert.equal(match?.sector, 'hub', 'fresh pilot starts ordinary Hub');
      assert.ok(Number.isSafeInteger(match.mid) && match.you > 0, 'actual server match identity');
    } finally {
      ws.terminate();
    }
    child.kill('SIGTERM');
    await new Promise(resolve => child.once('exit', resolve));
    assert.equal(fs.existsSync(dir), false, 'disposable directory must be removed on exit');
  } finally {
    if (child.exitCode === null) child.kill('SIGTERM');
  }
}
test('fresh legal rig/bait and source Drift level on disposable server', { timeout: 35000 }, () => one(false));
test('fresh no-rig pilot for denied-mode/no-gun smoke', { timeout: 35000 }, () => one(true));
