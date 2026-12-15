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
const { rollDrop } = require('./loot.js');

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
const PLAY_PASS = 'qub3-phase1-server-pass';
const PLAY_COOKIE =
  'q3play=' + crypto.createHmac('sha256', PLAY_PASS).update('qub3-play-v1').digest('hex').slice(0, 40);

function sha256File(filePath) {
  return crypto.createHash('sha256').update(fs.readFileSync(filePath)).digest('hex');
}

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
      waitFor(pred, timeoutMs = 6000, label = 'message') {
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

async function startServer({ seedData = null } = {}) {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-phase1-srv-'));
  const port = await getFreePort();
  const adminPort = await getFreePort();
  const dataFile = path.join(tmpDir, 'qub3.json');

  if (seedData) {
    fs.writeFileSync(dataFile, JSON.stringify(seedData, null, 2), 'utf8');
  }

  const child = spawn(process.execPath, [path.join(ROOT, 'server.js')], {
    cwd: ROOT,
    env: {
      ...process.env,
      PORT: String(port),
      HOST: '127.0.0.1',
      ADMIN_PORT: String(adminPort),
      QUB3_DATA: dataFile,
      QUB3_DATA_DIR: tmpDir,
      QUB3_ALLOW_FRESH: '1',
      QUB3_ACCOUNTS: 'off',
      QUB3_PLAY_PASS: PLAY_PASS,
      QUB3_TEST: '1',
      QUB3_EVENT_COOLDOWN_MS: '60000',
    },
    stdio: ['ignore', 'pipe', 'pipe'],
  });

  let logs = '';
  child.stdout.on('data', d => (logs += d.toString()));
  child.stderr.on('data', d => (logs += d.toString()));

  await new Promise((resolve, reject) => {
    const deadline = setTimeout(() => {
      try {
        child.kill('SIGKILL');
      } catch {}
      reject(new Error(`Server failed to start:\n${logs}`));
    }, 15000);
    const onData = d => {
      if (d.toString().includes(`QUB3 server on 127.0.0.1:${port}`)) {
        clearTimeout(deadline);
        resolve();
      }
    };
    child.stdout.on('data', onData);
    child.once('exit', code => {
      clearTimeout(deadline);
      reject(new Error(`Server exited early (${code}):\n${logs}`));
    });
  });

  return {
    port,
    adminPort,
    tmpDir,
    dataFile,
    async stop({ keepDir = false } = {}) {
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
      if (!keepDir) fs.rmSync(tmpDir, { recursive: true, force: true });
    },
  };
}

test('Syntax checks: node --check shared.js and server.js', () => {
  const sharedCheck = spawnSync(process.execPath, ['--check', path.join(ROOT, 'shared.js')], {
    encoding: 'utf8',
  });
  assert.equal(sharedCheck.status, 0, `shared.js syntax error: ${sharedCheck.stderr}`);

  const serverCheck = spawnSync(process.execPath, ['--check', path.join(ROOT, 'server.js')], {
    encoding: 'utf8',
  });
  assert.equal(serverCheck.status, 0, `server.js syntax error: ${serverCheck.stderr}`);
});

test(
  'PvE-safe 6 open-world gates in shared.js, mmo/galaxy.js, and OriginalSectors SHA-256 sync',
  { skip: !hasServerDeps },
  () => {
    const S = require(path.join(ROOT, 'shared.js'))(THREE);
    const openWorldSectors = ['haven', 'abyss', 'drift', 'foundry', 'reach', 'rim'];

    for (const id of ['hub', ...openWorldSectors]) {
      assert.ok(S.SECTORS[id], `Missing sector ${id} in shared.js`);
      assert.equal(S.SECTORS[id].pvp, false, `Sector ${id} must have pvp: false`);
    }

    assert.ok(
      S.SECTOR_TEXT.rim.about.includes('Lv 50–60') || S.SECTOR_TEXT.rim.arrival.includes('Lv 50–60'),
      'Black Rim copy should describe PvE endgame Lv 50–60',
    );
    assert.equal(
      S.SECTOR_TEXT.rim.about.toLowerCase().includes('stays in the wreck'),
      false,
      'Black Rim copy should not mention cargo staying in the wreck',
    );

    // Galaxy Star Map rim metadata
    const rimGalaxy = galaxy.getSector('rim');
    assert.equal(rimGalaxy.pvp, false);
    assert.equal(rimGalaxy.securityBand, 'pve-endgame');

    // Verify OriginalSectors/{catalog,references}.json shared.js sha256 matches shared.js
    const actualSha = sha256File(path.join(ROOT, 'shared.js'));
    const catalogPath = path.join(ROOT, 'native', 'Unity', 'Assets', 'Resources', 'OriginalSectors', 'catalog.json');
    const refsPath = path.join(ROOT, 'native', 'Unity', 'Assets', 'Resources', 'OriginalSectors', 'references.json');
    const catalog = JSON.parse(fs.readFileSync(catalogPath, 'utf8'));
    const refs = JSON.parse(fs.readFileSync(refsPath, 'utf8'));

    assert.equal(catalog.sourceSha256['shared.js'], actualSha, 'catalog.json shared.js sha256 mismatch');
    assert.equal(refs.sourceSha256['shared.js'], actualSha, 'references.json shared.js sha256 mismatch');
  },
);

test(
  'Phase 1 live WS integration: welcome progression/gear, snapshot, equip, unequip, salvage & PvE-safe Black Rim',
  { skip: !hasServerDeps },
  async () => {
    const tokA = 'a'.repeat(48);
    const commonWeapon = {
      id: 'gear_test_common_wep',
      name: 'Standard Pulse Cannon',
      slot: 'weapon',
      rarity: 'common',
      color: '#a3a3a3',
      minLevel: 1,
      powerMult: 1.0,
      perks: [],
      uniqueId: null,
      oneOfOne: false,
      sectorId: 'haven',
      createdAt: Date.now(),
    };
    const exoticThruster = {
      id: 'gear_test_exotic_thr',
      name: 'Prototype Ion Drive',
      slot: 'thruster',
      rarity: 'exotic',
      color: '#ffb85c',
      minLevel: 35,
      powerMult: 1.12,
      perks: [
        { id: 'phase_thrusters', name: 'Phase Thrusters', statKey: 'speedMult', value: 8.5, unit: '%', desc: 'Speed' },
      ],
      uniqueId: null,
      oneOfOne: false,
      sectorId: 'foundry',
      createdAt: Date.now(),
    };

    // Start server fresh first to let it create a valid pilot, OR seed directly via server connect + restart.
    // Even cleaner: connect once, grab token, stop, inject gear into qub3.json, restart!
    // Actually let's do that in one helper or start server with a single client and test welcome + snapshots,
    // then inject gear into the saved profile and verify equip/unequip/salvage!
    const srv1 = await startServer();
    let c1 = null;
    let savedToken = null;
    let tmpDataCopy = null;
    try {
      c1 = await connectClient(srv1.port);
      c1.send({ t: 'hello' });
      const w = await c1.waitFor(m => m.t === 'welcome', 5000, 'welcome 1');
      savedToken = w.token;
      assert.ok(w.progression, 'welcome should include progression snapshot');
      assert.equal(w.progression.level, 1);
      assert.equal(w.progression.maxLevel, 60);
      assert.ok(w.gear, 'welcome should include gear snapshot');
      assert.equal(w.gear.bagCap, 40);
      assert.deepEqual(w.gear.inventory, []);

      // progression snapshot WS op
      c1.send({ t: 'progression', op: 'snapshot' });
      const progSnap = await c1.waitFor(
        m => m.t === 'progression' && m.op === 'snapshot',
        5000,
        'progression snapshot',
      );
      assert.equal(progSnap.ok, true);
      assert.equal(progSnap.progression.level, 1);

      // gear snapshot WS op
      c1.send({ t: 'gear', op: 'snapshot' });
      const gearSnap = await c1.waitFor(m => m.t === 'gear' && m.op === 'snapshot', 5000, 'gear snapshot');
      assert.equal(gearSnap.ok, true);
      assert.equal(gearSnap.gear.bagCap, 40);

      // Verify Black Rim is PvE-safe (no rimwarn gate block, no ffa / same team 0)
      c1.send({ t: 'pname', callsign: 'PhaseOneAce' });
      await c1.waitFor(m => m.t === 'pname' && m.ok, 5000, 'pname');
      c1.send({ t: 'sector', name: 'hub' });
      await c1.waitFor(m => m.t === 'match' && m.mode === 'hub', 5000, 'hub match');
      c1.send({ t: 'tp', p: [-2122, 160, 1225] });
      const rimMatch = await c1.waitFor(m => m.t === 'match' && m.mode === 'rim', 6000, 'rim match');
      const selfShip = rimMatch.ships.find(s => s.id === rimMatch.you);
      assert.ok(selfShip, 'self ship should exist in Black Rim');
      assert.equal(selfShip.team, 0, 'Black Rim should be PvE-safe (team 0, not FFA null)');

      c1.close();
      c1 = null;

      await srv1.stop({ keepDir: true });
      tmpDataCopy = JSON.parse(fs.readFileSync(srv1.dataFile, 'utf8'));
    } finally {
      if (c1) c1.close();
      await srv1.stop();
    }

    // Inject test gear into the saved pilot profile and start server 2 to test equip / unequip / salvage live
    assert.ok(tmpDataCopy && tmpDataCopy.players && tmpDataCopy.players[savedToken], 'Pilot should be persisted');
    tmpDataCopy.players[savedToken].gear = {
      equipped: { weapon: null, shield: null, thruster: null, utility: null },
      inventory: [commonWeapon, exoticThruster],
    };

    const srv2 = await startServer({ seedData: tmpDataCopy });
    let c2 = null;
    try {
      c2 = await connectClient(srv2.port);
      c2.send({ t: 'hello', token: savedToken });
      const w2 = await c2.waitFor(m => m.t === 'welcome', 5000, 'welcome 2');
      assert.equal(w2.gear.inventory.length, 2);
      const startCredits = w2.prof.credits;

      // 1. Level-gated equip should fail for Lv 35 exotic at Pilot Lv 1
      c2.send({ t: 'gear', op: 'equip', itemId: exoticThruster.id });
      const eqFail = await c2.waitFor(m => m.t === 'gear' && m.op === 'equip', 5000, 'equip fail');
      assert.equal(eqFail.ok, false);
      assert.match(eqFail.error, /Pilot Level 35/i);

      // 2. Equip Lv 1 common weapon should succeed
      c2.send({ t: 'gear', op: 'equip', itemId: commonWeapon.id });
      const eqOk = await c2.waitFor(m => m.t === 'gear' && m.op === 'equip', 5000, 'equip ok');
      assert.equal(eqOk.ok, true);
      assert.equal(eqOk.gear.equipped.weapon.id, commonWeapon.id);
      assert.equal(eqOk.gear.inventory.length, 1);

      // 3. Unequip weapon should return it to inventory
      c2.send({ t: 'gear', op: 'unequip', slot: 'weapon' });
      const unqOk = await c2.waitFor(m => m.t === 'gear' && m.op === 'unequip', 5000, 'unequip ok');
      assert.equal(unqOk.ok, true);
      assert.equal(unqOk.gear.equipped.weapon, null);
      assert.equal(unqOk.gear.inventory.length, 2);

      // 4. Salvage exotic thruster -> +350 credits + 1 Nova Token + refreshed prof
      c2.send({ t: 'gear', op: 'salvage', itemId: exoticThruster.id });
      const salvOk = await c2.waitFor(m => m.t === 'gear' && m.op === 'salvage', 5000, 'salvage ok');
      assert.equal(salvOk.ok, true);
      assert.equal(salvOk.credits, 350);
      assert.equal(salvOk.novaTokens, 1);
      assert.equal(salvOk.gear.inventory.length, 1);

      const profAfter = await c2.waitFor(
        m => m.t === 'prof' && m.prof.credits === startCredits + 350,
        5000,
        'prof after salvage',
      );
      assert.equal(profAfter.prof.credits, startCredits + 350);
    } finally {
      if (c2) c2.close();
      await srv2.stop();
    }
  },
);
