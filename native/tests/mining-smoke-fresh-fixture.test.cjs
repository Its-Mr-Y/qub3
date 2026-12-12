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
const tool = path.join(root, 'native/tools/mining-smoke-server.cjs');
async function port() {
  const sock = net.createServer();
  await new Promise((resolve, reject) => sock.once('error', reject).listen(0, '127.0.0.1', resolve));
  const p = sock.address().port;
  await new Promise(resolve => sock.close(resolve));
  return p < 65535 ? p : port();
}
async function one() {
  const p = await port();
  const child = spawn(process.execPath, [tool, String(p)], {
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
    while (!out.includes('DISPOSABLE MINING') && Date.now() < until && child.exitCode === null)
      await new Promise(resolve => setTimeout(resolve, 60));
    assert.match(out, /DISPOSABLE MINING/, 'original disposable server failed to start: ' + err.slice(0, 600));
    const match = out.match(/Temporary directory: ([^\r\n]+)/i) || out.match(/temporary directory: ([^\r\n]+)/);
    assert.ok(match, 'fixture must identify own temporary directory');
    const dir = match[1];
    const db = JSON.parse(fs.readFileSync(path.join(dir, 'qub3.json'), 'utf8'));
    const pilots = Object.values(db.players);
    assert.equal(pilots.length, 1);
    const pilot = pilots[0];
    assert.equal(pilot.callsign, 'Native Fixture');
    assert.equal(pilot.fit.tool, null, 'known empty original mining laser');
    assert.equal(S.ORES[0], 'ferrite');
    assert.equal(S.levelOf(pilot.skills.mining), S.ORE_LVL[0]);
    assert.equal(pilot.cargo.ferrite, 0, 'fresh empty ferrite before any server mine');
    const r = await fetch('http://127.0.0.1:' + p + '/api/version');
    assert.equal(r.status, 200, 'source Node server must serve real route after restart');
    const login = await fetch('http://127.0.0.1:' + p + '/api/account/login', {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ user: 'nativefixture', pass: 'fixture-native-password' }),
    });
    assert.equal(login.status, 200, 'actual restarted fresh account sign-in');
    const cookie = login.headers.get('set-cookie')?.split(';')[0];
    assert.ok(cookie, 'actual account cookie required for 1.7 WebSocket');
    const ws = new WebSocket('ws://127.0.0.1:' + p + '/ws', { headers: { cookie } });
    const received = [];
    ws.on('message', bytes => received.push(JSON.parse(bytes)));
    try {
      await new Promise((resolve, reject) => {
        ws.once('open', resolve);
        ws.once('error', reject);
      });
      ws.send(JSON.stringify({ t: 'hello', protocol: { name: 'qub3-native', major: 1, minor: 7 } }));
      let until = Date.now() + 8000;
      while (!received.some(m => m.t === 'welcome') && Date.now() < until)
        await new Promise(resolve => setTimeout(resolve, 40));
      const welcome = received.find(m => m.t === 'welcome');
      assert.equal(welcome?.protocol?.minor, 7, 'genuine 1.7 mining capability');
      assert.ok(welcome.protocol.features.includes('mining-intent'));
      assert.equal(welcome.prof?.fit?.tool, null, 'accepted known-empty source tool fit');
      assert.equal(S.levelOf(welcome.prof.skills.mining), S.ORE_LVL[0]);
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
test('source-legal known-empty laser and ferrite level1 in fresh original 1.7 server', { timeout: 35000 }, one);
