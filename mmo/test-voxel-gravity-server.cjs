'use strict';
// Disposable loopback server: never launch against checkout data or a live endpoint.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const net = require('node:net');
const crypto = require('node:crypto');
const { spawn } = require('node:child_process');
const WebSocket = require('ws');
const T = require('three');
const S = require('../shared.js')(T);
const { isolatedEnvironment } = require('../test-support/environment.cjs');
const root = path.resolve(__dirname, '..');
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
const port = () =>
  new Promise(resolve => {
    const server = net.createServer();
    server.listen(0, '127.0.0.1', () => {
      const p = server.address().port;
      server.close(() => resolve(p));
    });
  });

test(
  'live authority: Hub gate, gravity flag, engine-off flight, mining mass loss, guns and salvage',
  { timeout: 60000 },
  async () => {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-gravity-'));
    const stage = path.join(dir, 'source');
    fs.mkdirSync(stage);
    let child,
      ws,
      logs = '';
    try {
      for (const entry of fs.readdirSync(root, { withFileTypes: true }))
        if (entry.isFile() && /\.(js|cjs|json)$/.test(entry.name))
          fs.copyFileSync(path.join(root, entry.name), path.join(stage, entry.name));
      fs.cpSync(path.join(root, 'public'), path.join(stage, 'public'), { recursive: true });
      fs.cpSync(path.join(root, 'mmo'), path.join(stage, 'mmo'), { recursive: true });
      const p = await port(),
        admin = await port(),
        pass = 'gravity-isolated-only';
      child = spawn(process.execPath, [path.join(stage, 'server.js')], {
        cwd: stage,
        env: {
          ...isolatedEnvironment(process.env, dir),
          NODE_PATH: [path.join(root, 'node_modules'), process.env.NODE_PATH].filter(Boolean).join(path.delimiter),
          PORT: String(p),
          ADMIN_PORT: String(admin),
          QUB3_DATA: path.join(dir, 'qub3.json'),
          QUB3_LEDGER: path.join(dir, 'ledger.jsonl'),
          QUB3_ACCOUNTS: 'on',
          QUB3_DATA_DIR: dir,
          QUB3_MIN_CLIENT_VERSION: 'v0-gravity-test',
          QUB3_ALLOW_FRESH: '1',
          QUB3_NATIVE: '1',
          QUB3_TEST: '1',
          QUB3_PLAY_PASS: pass,
        },
        stdio: ['ignore', 'pipe', 'pipe'],
      });
      child.stdout.on('data', b => {
        logs += b;
      });
      child.stderr.on('data', b => {
        logs += b;
      });
      for (let n = 0; !logs.includes(`QUB3 server on 127.0.0.1:${p}`) && n < 150; n++) {
        assert.equal(child.exitCode, null, logs);
        await delay(100);
      }
      assert(logs.includes(`QUB3 server on 127.0.0.1:${p}`), logs);
      const cookie = 'q3play=' + crypto.createHmac('sha256', pass).update('qub3-play-v1').digest('hex').slice(0, 40);
      const signup = await fetch(`http://127.0.0.1:${p}/api/account/signup`, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({
          user: 'gravityfixture',
          name: 'Gravity Tester',
          pass: 'gravity-fixture-password',
          invite: pass,
        }),
      });
      assert(signup.ok, 'synthetic account signup: ' + (await signup.text()));
      const sessionCookie = signup.headers.get('set-cookie').split(';')[0];
      ws = new WebSocket(`ws://127.0.0.1:${p}/ws`, { headers: { Cookie: cookie + '; ' + sessionCookie } });
      const messages = [];
      ws.on('message', bytes => messages.push(JSON.parse(bytes)));
      await new Promise((resolve, reject) => {
        ws.once('open', resolve);
        ws.once('error', reject);
      });
      const send = msg => ws.send(JSON.stringify(msg));
      const wait = async (pred, label, ms = 6000) => {
        for (let n = 0; n < ms / 10; n++) {
          const at = messages.findIndex(pred);
          if (at >= 0) return messages.splice(at, 1)[0];
          assert.equal(child.exitCode, null, logs);
          await delay(10);
        }
        throw Error('No ' + label + '\n' + JSON.stringify(messages.slice(-10)) + '\n' + logs.slice(-3000));
      };
      // Browser test hooks are intentionally unavailable to native credentials.
      // Native strict chunk parsing and replay are covered by VoxelGravityChecks.
      send({ t: 'hello' });
      await wait(m => m.t === 'welcome', 'welcome');
      send({ t: 'sector' });
      const hub = await wait(m => m.t === 'match' && m.mode === 'hub', 'Hub');
      assert.equal(hub.gravity, false);
      assert.equal(hub.gravityScale, 0);
      const gate = S.SECTORS.hub.gates.find(g => g.to === 'gravlab');
      assert(gate, 'discoverable Hub gate');
      send({ t: 'tp', p: gate.p });
      const match = await wait(m => m.t === 'match' && m.mode === 'gravlab', 'Gravity Test Range');
      assert.equal(match.gravity, true);
      assert.equal(match.gravityScale, 1);
      assert.equal(match.ships.filter(s => !s.human && s.alive).length, 2, 'practice targets arrived with the match');
      assert(match.wrecks.length >= 2, 'salvage test targets');
      const cfg = S.SECTORS.gravlab,
        field = S.genField(cfg.seed, cfg),
        a = field[2],
        rocks = field.concat(S.genHulks(cfg.seed, cfg, field)),
        world = { sector: 'gravlab', rocks, mined: new Map() };
      // The ACK contains post-step position and velocity but pre-step acceleration.
      const checkPull = m => {
        const p = new T.Vector3(...m.p).addScaledVector(new T.Vector3(...m.v), -S.STEP),
          g = new T.Vector3(...m.gravity);
        assert(g.distanceTo(S.gravityAt(p, world)) < 1e-9, `authority field mismatch at input ${m.ack}`);
        return g.length();
      };
      const start = a.c.clone().add(new T.Vector3(0, 0, -35)),
        own = match.ships.find(s => s.id === match.you);
      send({ t: 'tp', p: start.toArray(), q: [0, 1, 0, 0] });
      let seq = 0;
      const input = (flags, count = 1) =>
        send({
          t: 'in',
          mid: match.mid,
          sp: own.sp,
          c: Array.from({ length: count }, () => [++seq, 0, 0, 0, 0, 0, 0, false, flags, Date.now(), 0, 0, 1, 0, 0, 1]),
        });
      // Default known-empty mining tool is the original standard laser, level 1 ferrite.
      input(128, 10);
      const coast = await wait(m => m.t === 'm' && m.ack >= 10, 'engine-off ack');
      assert(coast.v[2] > 0.1 && coast.p[2] > start.z, 'server ship falls toward the wells');
      const pull = checkPull(coast);
      assert(pull > 0.1 && pull < 58.5, 'uncapped server field');
      const before = S.gravityMass(a, null, 'gravlab').mass;
      input(128 | 32 | 1);
      const mined = await wait(
        m => m.t === 'e' && m.e.some(e => e[0] === 'vx' && e[1] === a.id),
        'authoritative mined voxel',
      );
      const vx = mined.e.find(e => e[0] === 'vx' && e[1] === a.id),
        removed = new Set([vx[2]]);
      world.mined.set(a.id, removed);
      S.gravityEdit(a, vx[2], true, 'gravlab');
      S.astRadius(a, removed);
      assert(S.gravityMass(a, removed, 'gravlab').mass < before, 'real server mining decreases exact voxel mass');
      // Practice drones share the range. Only the test pilot's own shots count.
      input(128 | 1);
      await wait(
        m => m.t === 'e' && m.e.some(e => ['f', 'b', 'bz'].includes(e[0]) && e[1] === match.you),
        'pilot fired in gravity range',
      );
      checkPull(await wait(m => m.t === 'm' && m.ack === seq, 'post-mining field'));
      const near = field[4].c.clone().add(new T.Vector3(90, 0, 0));
      send({ t: 'tp', p: near.toArray() });
      input(128);
      const close = await wait(m => m.t === 'm' && m.ack === seq, 'close field');
      assert(Math.abs(checkPull(close) - 58.5) < 1e-9, 'server applies the new cap');
      // The test teleport resets velocity, so this is exactly one kick.
      assert(new T.Vector3(...close.v).divideScalar(S.STEP).distanceTo(new T.Vector3(...close.gravity)) < 1e-9);
      const wreck = await wait(m => m.t === 'e' && m.e.some(e => e[0] === 'wk'), 'moving salvage update');
      const updates = wreck.e.filter(e => e[0] === 'wk');
      assert(updates.every(e => e.slice(2, 5).every(Number.isFinite)));
      const original = match.wrecks.find(w => w[0] === updates[0][1]);
      assert(
        original && original.slice(1, 4).some((n, i) => Math.abs(n - updates[0][i + 2]) > 1e-5),
        'salvage actually moves',
      );
      assert(!logs.includes('TypeError') && !logs.includes('ReferenceError'), logs);
    } finally {
      if (ws) ws.terminate();
      if (child && child.exitCode === null) {
        child.kill('SIGTERM');
        await Promise.race([new Promise(resolve => child.once('exit', resolve)), delay(3000)]);
        if (child.exitCode === null) {
          child.kill('SIGKILL');
          await delay(100);
        }
      }
      fs.rmSync(dir, { recursive: true, force: true });
    }
  },
);
