'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const net = require('node:net');
const crypto = require('node:crypto');
const { spawn, spawnSync } = require('node:child_process');

const galaxy = require('./galaxy.js');

let WebSocket = null;
let THREE = null;
let hasServerDeps = false;
try {
  WebSocket = require('ws');
  THREE = require('three');
  hasServerDeps = true;
} catch {
  hasServerDeps = false;
}

const ROOT = path.resolve(__dirname, '..');
const PLAY_PASS = 'qub3-crucible-3d-boss-test-pass';
const PLAY_COOKIE =
  'q3play=' + crypto.createHmac('sha256', PLAY_PASS).update('qub3-play-v1').digest('hex').slice(0, 40);

function getFreePort() {
  return new Promise((resolve, reject) => {
    const srv = net.createServer();
    srv.unref();
    srv.on('error', reject);
    srv.listen(0, '127.0.0.1', () => {
      const { port } = srv.address();
      srv.close(() => resolve(port));
    });
  });
}

function connectClient(port) {
  return new Promise((resolve, reject) => {
    const ws = new WebSocket(`ws://127.0.0.1:${port}/ws`, {
      headers: { Cookie: PLAY_COOKIE },
    });
    const queue = [];
    const waiters = [];

    ws.on('message', raw => {
      let msg;
      try {
        msg = JSON.parse(raw.toString('utf8'));
      } catch {
        return;
      }
      for (let i = 0; i < waiters.length; i++) {
        const w = waiters[i];
        if (w.pred(msg)) {
          waiters.splice(i, 1);
          clearTimeout(w.timer);
          w.resolve(msg);
          return;
        }
      }
      queue.push(msg);
    });

    const client = {
      ws,
      send(obj) {
        ws.send(JSON.stringify(obj));
      },
      waitFor(pred, timeoutMs = 8000, label = 'message') {
        const idx = queue.findIndex(pred);
        if (idx >= 0) {
          const [hit] = queue.splice(idx, 1);
          return Promise.resolve(hit);
        }
        return new Promise((res, rej) => {
          const timer = setTimeout(() => {
            const i = waiters.findIndex(w => w.resolve === res);
            if (i >= 0) waiters.splice(i, 1);
            rej(new Error(`Timed out waiting for ${label}`));
          }, timeoutMs);
          waiters.push({ pred, resolve: res, reject: rej, timer });
        });
      },
      close() {
        try {
          ws.close();
        } catch {}
      },
    };

    ws.once('open', () => resolve(client));
    ws.once('error', reject);
  });
}

async function startServer() {
  const port = await getFreePort();
  const adminPort = await getFreePort();
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-crucible-3d-'));
  const dataFile = path.join(tmpDir, 'qub3.json');

  const child = spawn(process.execPath, [path.join(ROOT, 'server.js')], {
    cwd: ROOT,
    env: {
      ...process.env,
      PORT: String(port),
      ADMIN_PORT: String(adminPort),
      HOST: '127.0.0.1',
      QUB3_DATA: dataFile,
      QUB3_DATA_DIR: tmpDir,
      QUB3_ALLOW_FRESH: '1',
      QUB3_ACCOUNTS: 'off',
      QUB3_PLAY_PASS: PLAY_PASS,
      QUB3_TEST: '1',
    },
    stdio: ['ignore', 'pipe', 'pipe'],
  });

  let logs = '';
  child.stdout.on('data', d => {
    logs += d.toString('utf8');
  });
  child.stderr.on('data', d => {
    logs += d.toString('utf8');
  });

  await new Promise((resolve, reject) => {
    const start = Date.now();
    const timer = setInterval(() => {
      if (logs.includes(`QUB3 server on 127.0.0.1:${port}`)) {
        clearInterval(timer);
        resolve();
      } else if (child.exitCode !== null) {
        clearInterval(timer);
        reject(new Error(`Server exited early (${child.exitCode}): ${logs}`));
      } else if (Date.now() - start > 10000) {
        clearInterval(timer);
        reject(new Error(`Server startup timeout: ${logs}`));
      }
    }, 50);
  });

  return {
    port,
    adminPort,
    tmpDir,
    child,
    getLogs: () => logs,
    async stop() {
      if (child.exitCode === null) {
        child.kill('SIGTERM');
        await new Promise(r => {
          const t = setTimeout(() => {
            try {
              child.kill('SIGKILL');
            } catch {}
            r();
          }, 2500);
          child.once('exit', () => {
            clearTimeout(t);
            r();
          });
        });
      }
      try {
        fs.rmSync(tmpDir, { recursive: true, force: true });
      } catch {}
    },
  };
}

test('Syntax checks pass for shared.js, server.js, and mmo/galaxy.js', () => {
  for (const rel of ['shared.js', 'server.js', 'mmo/galaxy.js']) {
    const r = spawnSync(process.execPath, ['--check', path.join(ROOT, rel)], { encoding: 'utf8' });
    assert.equal(r.status, 0, `${rel} syntax check failed: ${r.stderr}`);
  }
});

test('SECTORS.crucible is PvPvE Team Warfront while Hub + all 6 PvE gates remain pvp: false', () => {
  const sharedMod = require(path.join(ROOT, 'shared.js'));
  const S = sharedMod(THREE || {});

  assert.ok(S.SECTORS.crucible, 'SECTORS.crucible must exist');
  assert.equal(S.SECTORS.crucible.name, 'The Crucible');
  assert.equal(S.SECTORS.crucible.pvp, true);
  assert.equal(S.SECTORS.crucible.teamWarfront, true);
  assert.ok(S.SECTOR_TEXT.crucible && S.SECTOR_TEXT.crucible.arrival, 'SECTOR_TEXT.crucible must exist');

  const objs = S.SECTORS.crucible.warfrontObjectives;
  assert.ok(objs, 'warfrontObjectives must exist');
  assert.deepEqual(objs.central_spire.pos, [0, 40, 0]);
  assert.equal(objs.central_spire.radius, 170);
  assert.deepEqual(objs.north_bastion.pos, [0, 20, -680]);
  assert.equal(objs.north_bastion.radius, 140);
  assert.deepEqual(objs.south_citadel.pos, [0, 20, 680]);
  assert.equal(objs.south_citadel.radius, 140);
  assert.deepEqual(objs.alpha_refinery.pos, [-620, -10, 0]);
  assert.equal(objs.alpha_refinery.radius, 110);
  assert.deepEqual(objs.beta_relay.pos, [620, -10, 0]);
  assert.equal(objs.beta_relay.radius, 110);
  assert.ok(S.SECTORS.crucible.lighting && S.SECTORS.crucible.lighting.sky === 'crimson-cyan-synthwave');

  for (const pveId of ['hub', 'haven', 'abyss', 'drift', 'foundry', 'reach', 'rim']) {
    assert.ok(S.SECTORS[pveId], `SECTORS.${pveId} must exist`);
    assert.equal(S.SECTORS[pveId].pvp, false, `SECTORS.${pveId}.pvp must remain false`);
  }

  // Galaxy Warfront helper
  const wf = galaxy.getWarfrontSector();
  assert.equal(wf.id, 'crucible');
  assert.equal(wf.pvp, true);
  assert.equal(wf.teamWarfront, true);
  assert.equal(galaxy.getSectorOrWarfront('crucible').id, 'crucible');
});

test('OriginalSectors/{catalog,references}.json sourceSha256["shared.js"] matches shared.js SHA-256', () => {
  const sharedBytes = fs.readFileSync(path.join(ROOT, 'shared.js'));
  const expectedHash = crypto.createHash('sha256').update(sharedBytes).digest('hex');

  for (const fname of ['catalog.json', 'references.json']) {
    const manifestPath = path.join(ROOT, 'native', 'Unity', 'Assets', 'Resources', 'OriginalSectors', fname);
    const json = JSON.parse(fs.readFileSync(manifestPath, 'utf8'));
    assert.equal(
      json.sourceSha256 && json.sourceSha256['shared.js'],
      expectedHash,
      `${fname} sourceSha256["shared.js"] does not match shared.js SHA-256`,
    );
  }
});

test(
  'Live WS E2E: wvw.enter physically warps pilot into 3D crucible with assigned team & spawns World Boss in PvE gate',
  { skip: !hasServerDeps },
  async () => {
    const srv = await startServer();
    let c1 = null;
    let c2 = null;
    try {
      c1 = await connectClient(srv.port);
      c1.send({ t: 'hello' });
      await c1.waitFor(m => m.t === 'welcome', 6000, 'c1 welcome');
      c1.send({ t: 'pname', callsign: 'CruciblePilotA' });
      await c1.waitFor(m => m.t === 'pname' && m.ok, 6000, 'c1 pname');

      c2 = await connectClient(srv.port);
      c2.send({ t: 'hello' });
      await c2.waitFor(m => m.t === 'welcome', 6000, 'c2 welcome');
      c2.send({ t: 'pname', callsign: 'CruciblePilotB' });
      await c2.waitFor(m => m.t === 'pname' && m.ok, 6000, 'c2 pname');

      // Pilot 1 enters Crucible Warfront
      c1.send({ t: 'wvw', op: 'enter' });
      const matchMsg1 = await c1.waitFor(m => m.t === 'match' && m.mode === 'crucible', 6000, 'c1 crucible match');
      const wvwMsg1 = await c1.waitFor(m => m.t === 'wvw' && m.op === 'enter', 6000, 'c1 wvw enter');

      assert.equal(wvwMsg1.ok, true);
      assert.equal(wvwMsg1.sector, 'crucible');
      assert.ok(wvwMsg1.team === 1 || wvwMsg1.team === 2, 'pilot 1 should be assigned team 1 or 2');
      const ship1 = matchMsg1.ships.find(s => s.id === matchMsg1.you);
      assert.ok(ship1, 'pilot 1 ship must be present in crucible match');
      assert.equal(ship1.team, wvwMsg1.team, 'pilot 1 3D ship team must match assigned Warfront team');

      // Pilot 2 enters Crucible Warfront and should auto-balance to the opposite team
      c2.send({ t: 'wvw', op: 'enter' });
      const matchMsg2 = await c2.waitFor(m => m.t === 'match' && m.mode === 'crucible', 6000, 'c2 crucible match');
      const wvwMsg2 = await c2.waitFor(m => m.t === 'wvw' && m.op === 'enter', 6000, 'c2 wvw enter');

      assert.equal(wvwMsg2.ok, true);
      assert.equal(wvwMsg2.sector, 'crucible');
      assert.notEqual(
        wvwMsg2.team,
        wvwMsg1.team,
        'auto-balanced team assignment should split 2 pilots across Solaris/Obsidian',
      );
      const ship2 = matchMsg2.ships.find(s => s.id === matchMsg2.you);
      assert.ok(ship2, 'pilot 2 ship must be present in crucible match');
      assert.equal(ship2.team, wvwMsg2.team);

      // Trigger Haven Meta-Event through Stage 3 World Boss and verify physical 3D World Boss spawns
      c1.send({ t: 'metaEvent', op: 'start', sector: 'haven' });
      await c1.waitFor(m => m.t === 'metaEvent' && m.op === 'start', 6000, 'meta start');

      // Contribute enough to advance Stage 1 -> Stage 2 -> Stage 3 Boss
      c1.send({ t: 'metaEvent', op: 'contribute', sector: 'haven', amount: 150, kind: 'combat' });
      await c1.waitFor(m => m.t === 'metaEvent' && m.op === 'contribute', 6000, 'meta stage 1');

      c1.send({ t: 'metaEvent', op: 'contribute', sector: 'haven', amount: 250, kind: 'delivery' });
      const stage3 = await c1.waitFor(m => m.t === 'metaEvent' && m.op === 'contribute', 6000, 'meta stage 2 -> boss');
      assert.equal(stage3.meta.stage, 3, 'haven meta should advance to Stage 3 World Boss');
      assert.ok(stage3.meta.boss && stage3.meta.boss.id === 'sunspear', 'Sunspear World Boss should be active');

      // Confirm server logged physical 3D World Boss spawn
      assert.ok(
        srv.getLogs().includes('physical 3D World Boss spawned'),
        'server must spawn physical 3D World Boss entity in sector',
      );
    } finally {
      if (c1) c1.close();
      if (c2) c2.close();
      await srv.stop();
    }
  },
);
