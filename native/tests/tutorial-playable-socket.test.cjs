'use strict';
// Fresh, self-contained source Node process and real account WebSocket; no test hooks.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { spawn } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const WebSocket = require('ws');
const { isolatedEnvironment } = require('../../test-support/environment.cjs');
const root = path.resolve(__dirname, '../..');
async function waitFor(predicate, details, ms = 7000) {
  const until = Date.now() + ms;
  while (Date.now() < until) {
    const value = predicate();
    if (value) return value;
    await new Promise(resolve => setTimeout(resolve, 30));
  }
  throw Error('Timed out waiting for ' + details);
}
async function socket(port, cookie, minor) {
  const ws = new WebSocket(`ws://127.0.0.1:${port}/ws`, { headers: { cookie } });
  const messages = [];
  ws.on('message', b => messages.push(JSON.parse(b)));
  await new Promise((resolve, reject) => {
    ws.once('open', resolve);
    ws.once('error', reject);
  });
  ws.send(JSON.stringify({ t: 'hello', protocol: { name: 'qub3-native', major: 1, minor } }));
  const welcome = await waitFor(() => messages.find(m => m.t === 'welcome'), 'welcome');
  return {
    ws,
    messages,
    welcome,
    send: m => ws.send(JSON.stringify(m)),
    next: (t, count = 0) => waitFor(() => messages.filter(m => m.t === t)[count], `${t} #${count}`),
  };
}
test(
  'fresh original Node account: opt-in tutorial, scoped completion and accepted Hub return',
  { timeout: 25000 },
  async () => {
    // Own disposable loopback ports reserved for this composition. No shared services or production player data.
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-native-tutorial-'));
    const port = 19194,
      admin = 19195;
    const env = {
      ...isolatedEnvironment(process.env, dir),
      HOST: '127.0.0.1',
      PORT: String(port),
      ADMIN_PORT: String(admin),
      QUB3_ACCOUNTS: 'on',
      QUB3_NATIVE: '1',
      QUB3_TEST: '0',
      QUB3_PLAY_PASS: 'tutorial-disposable',
      QUB3_DATA: path.join(dir, 'qub3.json'),
      QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
      QUB3_DL: path.join(dir, 'downloads'),
    };
    const child = spawn(process.execPath, ['server.js'], { cwd: root, env, stdio: ['ignore', 'pipe', 'pipe'] });
    let output = '';
    let error = '';
    const sockets = [];
    child.stdout.on('data', b => {
      output += b;
    });
    child.stderr.on('data', b => {
      error += b;
    });
    try {
      await waitFor(
        () => output.includes(`QUB3 server on 127.0.0.1:${port}`),
        'isolated Node start (stdout: ' + output + ' stderr: ' + error + ')',
      );
      const signup = await fetch(`http://127.0.0.1:${port}/api/account/signup`, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({
          user: 'native-tutorial',
          name: 'Tutorial Fixture',
          pass: 'disposable-tutorial-pass',
          invite: env.QUB3_PLAY_PASS,
        }),
      });
      assert.equal(signup.status, 200, await signup.text());
      const cookie = signup.headers.get('set-cookie')?.split(';')[0];
      assert.ok(cookie);
      const c = await socket(port, cookie, 12);
      sockets.push(c.ws);
      assert.equal(c.welcome.protocol.minor, 12);
      assert.ok(c.welcome.protocol.features.includes('tutorial-intent'));
      assert.equal(c.welcome.prof.tutDone, false);
      c.send({ t: 'tutdone', mid: 1, sp: 1 });
      assert.equal((await c.next('tutdone')).ok, false, 'completion outside a tutorial denied');
      c.send({ t: 'sector' });
      const initialHub = await c.next('match');
      assert.equal(initialHub.sector, 'hub', 'native menu opens from accepted Hub flight');
      c.send({ t: 'tutorial' });
      const match = await c.next('match', 1);
      const begin = await waitFor(
        () => c.messages.find(m => m.t === 'nw' && m.begin && m.mid === match.mid),
        'lesson world begin',
      );
      await waitFor(() => c.messages.some(m => m.t === 'nw' && m.end && m.mid === match.mid), 'world end');
      assert.equal(match.mode, 'tut');
      assert.equal(match.tutorial, true);
      assert.equal(match.sector, undefined);
      assert.ok(match.nativeFlight?.speed > 0);
      assert.equal(begin.tutorial, true);
      assert.equal(begin.mode, 'tut');
      assert.equal(begin.bound, 1000);
      assert.equal(begin.bodyCount, 0);
      assert.deepEqual(begin.gates, []);
      assert.equal(begin.panorama, undefined);
      const own = match.ships.find(s => s.id === match.you);
      assert.ok(Number.isSafeInteger(own.sp) && own.sp > 0);
      c.send({ t: 'tutdone', mid: match.mid + 1, sp: own.sp });
      assert.equal((await c.next('tutdone', 1)).ok, false, 'stale MID denied');
      c.send({ t: 'tutdone', mid: match.mid, sp: own.sp + 1 });
      assert.equal((await c.next('tutdone', 2)).ok, false, 'stale spawn denied');
      c.send({ t: 'leave', mid: match.mid });
      const skipped = await c.next('left');
      assert.equal(skipped.prof.tutDone, false, 'skipping does not mark server completion');
      c.send({ t: 'sector' });
      const afterSkipHub = await c.next('match', 2);
      assert.equal(afterSkipHub.sector, 'hub');
      c.send({ t: 'tutorial' });
      const replay = await c.next('match', 3);
      assert.equal(replay.mode, 'tut', 'replay starts from live Hub on same socket');
      assert.notEqual(replay.mid, match.mid);
      const replayOwn = replay.ships.find(s => s.id === replay.you);
      c.send({ t: 'tutdone', mid: replay.mid, sp: replayOwn.sp });
      const done = await c.next('tutdone', 3);
      assert.equal(
        done.ok,
        true,
        'source TUT.min=0 accepts in live tutorial without invented steps: ' +
          JSON.stringify({
            done,
            replayMid: replay.mid,
            replaySpawn: replayOwn.sp,
            messages: c.messages
              .filter(x => ['match', 'tutdone', 'left', 'note'].includes(x.t))
              .map(x => ({ t: x.t, mid: x.mid, mode: x.mode, ok: x.ok, sp: x.sp, msg: x.msg })),
          }),
      );
      assert.equal(done.prof.tutDone, true);
      assert.equal(done.prof.tutOffer, false);
      c.send({ t: 'leave', mid: replay.mid });
      await c.next('left');
      c.send({ t: 'sector' });
      const hub = await c.next('match', 4);
      assert.equal(hub.sector, 'hub');
      assert.notEqual(hub.mid, match.mid);
      c.send({ t: 'tutdone', mid: match.mid, sp: own.sp });
      assert.equal((await c.next('tutdone', 4)).ok, false, 'stale tutorial cannot finish from Hub');
      c.send({ t: 'tutoffer' });
      await c.next('prof');
      // An older native request never gains tutorial operations even on a 1.12 server.
      const old = await socket(port, cookie, 7);
      sockets.push(old.ws);
      assert.equal(old.welcome.protocol.minor, 7);
      old.send({ t: 'tutorial' });
      const denied = await old.next('note');
      assert.match(denied.msg, /native preview supports Hub flight/);
      assert.equal(
        old.messages.some(m => m.t === 'match' && m.mode === 'tut'),
        false,
      );
    } finally {
      for (const ws of sockets) ws.terminate();
      if (child.exitCode === null) {
        child.kill('SIGTERM');
        await new Promise(resolve => child.once('exit', resolve));
      }
      assert.equal(
        fs.existsSync(env.QUB3_STORE_VERIFY_LOG) && fs.readFileSync(env.QUB3_STORE_VERIFY_LOG, 'utf8').trim() !== '',
        false,
        'no persistence verification errors',
      );
      fs.rmSync(dir, { recursive: true, force: true });
    }
  },
);
