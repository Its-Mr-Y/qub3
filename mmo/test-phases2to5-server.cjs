'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const net = require('node:net');
const crypto = require('node:crypto');
const { spawn, spawnSync } = require('node:child_process');

const { DEFAULT_TABLES } = require('./db.js');
const { xpForLevel } = require('./progression.js');

let WebSocket = null;
let hasServerDeps = false;
try {
  WebSocket = require('ws');
  require('three');
  hasServerDeps = true;
} catch {
  hasServerDeps = false;
}

const ROOT = path.resolve(__dirname, '..');
const PLAY_PASS = 'qub3-phases2to5-server-pass';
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

async function startServer({ tmpDir = null } = {}) {
  const dir = tmpDir || fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-p2to5-srv-'));
  const port = await getFreePort();
  const adminPort = await getFreePort();
  const dataFile = path.join(dir, 'qub3.json');

  const child = spawn(process.execPath, [path.join(ROOT, 'server.js')], {
    cwd: ROOT,
    env: {
      ...process.env,
      PORT: String(port),
      HOST: '127.0.0.1',
      ADMIN_PORT: String(adminPort),
      QUB3_DATA: dataFile,
      QUB3_DATA_DIR: dir,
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
    tmpDir: dir,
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
      if (!keepDir) fs.rmSync(dir, { recursive: true, force: true });
    },
  };
}

test('Static checks: syntax, WAL DEFAULT_TABLES, and isMmoOp whitelist', () => {
  const dbCheck = spawnSync(process.execPath, ['--check', path.join(ROOT, 'mmo', 'db.js')], { encoding: 'utf8' });
  assert.equal(dbCheck.status, 0, `mmo/db.js syntax error: ${dbCheck.stderr}`);

  const serverCheck = spawnSync(process.execPath, ['--check', path.join(ROOT, 'server.js')], { encoding: 'utf8' });
  assert.equal(serverCheck.status, 0, `server.js syntax error: ${serverCheck.stderr}`);

  for (const tbl of ['wvw', 'instance_lockouts', 'gear_exchange', 'guild_halls', 'seasonal_leaderboards']) {
    assert.ok(DEFAULT_TABLES.includes(tbl), `DEFAULT_TABLES must include '${tbl}'`);
  }

  const srvSrc = fs.readFileSync(path.join(ROOT, 'server.js'), 'utf8');
  for (const opName of ['metaEvent', 'wvw', 'instances', 'gearExchange', 'guildHall', 'mmoLeaderboard']) {
    assert.ok(srvSrc.includes(`m.t === '${opName}'`), `server.js must handle and whitelist '${opName}'`);
  }
});

test(
  'Phases 2-5 live WS E2E: metaEvent, wvw, instances, gearExchange, guildHall, mmoLeaderboard',
  { skip: !hasServerDeps },
  async () => {
    // Phase A: Bootstrap two pilot tokens and seed Pilot A (Lv 30, credits, rare gear) & Pilot B (credits)
    const srv1 = await startServer();
    let tokA = null;
    let tokB = null;
    const sharedDir = srv1.tmpDir;
    const dataFile = srv1.dataFile;

    try {
      const cA = await connectClient(srv1.port);
      cA.send({ t: 'hello' });
      const wA = await cA.waitFor(m => m.t === 'welcome', 5000, 'welcome A1');
      tokA = wA.token;
      cA.send({ t: 'pname', callsign: 'AlphaCmdr' });
      await cA.waitFor(m => m.t === 'pname' && m.ok, 5000, 'pname A1');

      const cB = await connectClient(srv1.port);
      cB.send({ t: 'hello' });
      const wB = await cB.waitFor(m => m.t === 'welcome', 5000, 'welcome B1');
      tokB = wB.token;
      cB.send({ t: 'pname', callsign: 'BetaWing' });
      await cB.waitFor(m => m.t === 'pname' && m.ok, 5000, 'pname B1');

      cA.close();
      cB.close();
    } finally {
      await srv1.stop({ keepDir: true });
    }

    // Seed profiles in qub3.json for rich E2E testing
    const saved = JSON.parse(fs.readFileSync(dataFile, 'utf8'));
    assert.ok(saved.players[tokA], 'Pilot A profile should be saved');
    assert.ok(saved.players[tokB], 'Pilot B profile should be saved');

    saved.players[tokA].pilotXp = xpForLevel(30);
    saved.players[tokA].pilotLevel = 30;
    saved.players[tokA].credits = 50000;
    saved.players[tokA].gear = {
      equipped: { weapon: null, shield: null, thruster: null, utility: null },
      inventory: [
        {
          id: 'gear_e2e_exotic_lance',
          name: 'Prototype Plasma Lance',
          slot: 'weapon',
          rarity: 'exotic',
          color: '#ffb85c',
          minLevel: 25,
          powerMult: 1.12,
          perks: [
            {
              id: 'overclocked_beam',
              name: 'Overclocked Beam',
              statKey: 'weaponDmgMult',
              value: 10,
              unit: '%',
              desc: 'Dmg',
            },
          ],
          uniqueId: null,
          oneOfOne: false,
          sectorId: 'foundry',
          createdAt: Date.now(),
        },
      ],
    };
    saved.players[tokB].pilotXp = xpForLevel(30);
    saved.players[tokB].pilotLevel = 30;
    saved.players[tokB].credits = 25000;
    fs.writeFileSync(dataFile, JSON.stringify(saved, null, 2), 'utf8');

    // Phase B: Restart server with seeded profiles and run all 6 packet family E2E flows
    const srv2 = await startServer({ tmpDir: sharedDir });
    let cA = null;
    let cB = null;
    try {
      cA = await connectClient(srv2.port);
      cA.send({ t: 'hello', token: tokA });
      const wA = await cA.waitFor(m => m.t === 'welcome', 5000, 'welcome A2');
      assert.equal(wA.progression.level, 30);

      cB = await connectClient(srv2.port);
      cB.send({ t: 'hello', token: tokB });
      await cB.waitFor(m => m.t === 'welcome', 5000, 'welcome B2');

      // 1. Meta-Events (Phase 2)
      cA.send({ t: 'metaEvent', op: 'snapshot', sector: 'haven' });
      const metaSnap = await cA.waitFor(m => m.t === 'metaEvent' && m.op === 'snapshot', 5000, 'metaEvent snapshot');
      assert.equal(metaSnap.ok, true);
      assert.equal(metaSnap.sector, 'haven');
      assert.ok(metaSnap.meta && metaSnap.global);
      assert.equal(Object.keys(metaSnap.global.sectors).length, 6);

      cA.send({ t: 'metaEvent', op: 'start', sector: 'haven' });
      const metaStart = await cA.waitFor(m => m.t === 'metaEvent' && m.op === 'start', 5000, 'metaEvent start');
      assert.equal(metaStart.ok, true);
      assert.equal(metaStart.meta.stage, 1);

      // Advance Stage 1 -> Stage 2 -> Stage 3 (Boss) -> Defeat Boss
      cA.send({ t: 'metaEvent', op: 'contribute', sector: 'haven', amount: 120, kind: 'combat' });
      const metaS2 = await cA.waitFor(m => m.t === 'metaEvent' && m.op === 'contribute', 5000, 'metaEvent stage 2');
      assert.equal(metaS2.ok, true);
      assert.equal(metaS2.meta.stage, 2);

      cA.send({ t: 'metaEvent', op: 'contribute', sector: 'haven', amount: 200, kind: 'delivery' });
      const metaBoss = await cA.waitFor(
        m => m.t === 'metaEvent' && m.op === 'contribute',
        5000,
        'metaEvent boss spawn',
      );
      assert.equal(metaBoss.ok, true);
      assert.equal(metaBoss.meta.stage, 3);
      assert.ok(metaBoss.meta.boss && metaBoss.meta.boss.hp > 0);

      cA.send({ t: 'metaEvent', op: 'damageBoss', sector: 'haven', damage: 50000 });
      const metaKill = await cA.waitFor(m => m.t === 'metaEvent' && m.op === 'damageBoss', 5000, 'metaEvent boss kill');
      assert.equal(metaKill.ok, true);
      assert.equal(metaKill.result.defeated, true);
      assert.equal(metaKill.meta.stage, 4); // Cooldown after victory

      // 2. WvW Crucible (Phase 3): 2-team auto-balance + capture + reward track claim
      cA.send({ t: 'wvw', op: 'snapshot' });
      const wvwSnap = await cA.waitFor(m => m.t === 'wvw' && m.op === 'snapshot', 5000, 'wvw snapshot');
      assert.equal(wvwSnap.ok, true);
      assert.equal(wvwSnap.state.assignmentMode, 'auto-balanced');
      assert.equal(wvwSnap.state.factions.length, 2);

      cA.send({ t: 'wvw', op: 'enter' });
      const wvwEnterA = await cA.waitFor(m => m.t === 'wvw' && m.op === 'enter', 5000, 'wvw enter A');
      assert.equal(wvwEnterA.ok, true);
      const teamA = wvwEnterA.state.pilot.faction;
      assert.ok(teamA === 'solaris' || teamA === 'obsidian');
      assert.ok(wvwEnterA.notice.includes('Assigned to'));

      cB.send({ t: 'wvw', op: 'enter' });
      const wvwEnterB = await cB.waitFor(m => m.t === 'wvw' && m.op === 'enter', 5000, 'wvw enter B');
      assert.equal(wvwEnterB.ok, true);
      const teamB = wvwEnterB.state.pilot.faction;
      assert.notEqual(teamB, teamA, 'Second solo pilot must be auto-balanced to the opposite team');

      // Capture Central Spire (+250 Warfront XP -> unlocks Tier 1)
      cA.send({ t: 'wvw', op: 'captureStep', objectiveId: 'central_spire', progressDelta: 100 });
      const wvwCap = await cA.waitFor(m => m.t === 'wvw' && m.op === 'captureStep', 5000, 'wvw captureStep');
      assert.equal(wvwCap.ok, true);
      assert.equal(wvwCap.result.flipped, true);
      assert.equal(wvwCap.state.pilot.trackTier, 1);

      cA.send({ t: 'wvw', op: 'claimTrack', tier: 1 });
      const wvwClaim = await cA.waitFor(m => m.t === 'wvw' && m.op === 'claimTrack', 5000, 'wvw claimTrack');
      assert.equal(wvwClaim.ok, true);
      assert.equal(wvwClaim.reward.tier, 1);
      assert.deepEqual(wvwClaim.state.pilot.claimedTiers, [1]);

      // 3. Instanced Strikes / Raids (Phase 4): list -> create -> start -> attack -> clear
      cA.send({ t: 'instances', op: 'list' });
      const instList = await cA.waitFor(m => m.t === 'instances' && m.op === 'list', 5000, 'instances list');
      assert.equal(instList.ok, true);
      assert.equal(instList.data.catalog.length, 4);

      cA.send({ t: 'instances', op: 'create', catalogId: 'strike_reactor', role: 'dps', title: 'Fast Reactor Run' });
      const instCreate = await cA.waitFor(m => m.t === 'instances' && m.op === 'create', 5000, 'instances create');
      assert.equal(instCreate.ok, true);
      const instanceId = instCreate.instance.id;
      assert.ok(instanceId);

      cA.send({ t: 'instances', op: 'start', instanceId });
      const instStart = await cA.waitFor(m => m.t === 'instances' && m.op === 'start', 5000, 'instances start');
      assert.equal(instStart.ok, true);
      assert.equal(instStart.instance.status, 'active');

      // Defeat encounter 1 (6000 HP) and encounter 2 (11000 HP)
      cA.send({ t: 'instances', op: 'attack', instanceId, damage: 7000 });
      const instAtk1 = await cA.waitFor(m => m.t === 'instances' && m.op === 'attack', 5000, 'instances attack 1');
      assert.equal(instAtk1.ok, true);
      assert.equal(instAtk1.instance.encounterIndex, 1);

      cA.send({ t: 'instances', op: 'attack', instanceId, damage: 12000 });
      const instAtk2 = await cA.waitFor(m => m.t === 'instances' && m.op === 'attack', 5000, 'instances attack 2');
      assert.equal(instAtk2.ok, true);
      assert.equal(instAtk2.instance.status, 'completed');
      assert.ok(instAtk2.clearResult && instAtk2.clearResult.isFinalClear);

      // 4. Gear Exchange (Phase 5): list -> browse -> cancel -> re-list -> buy
      cA.send({ t: 'gearExchange', op: 'list', itemId: 'gear_e2e_exotic_lance', price: 2000 });
      const gexList1 = await cA.waitFor(m => m.t === 'gearExchange' && m.op === 'list', 5000, 'gearExchange list 1');
      assert.equal(gexList1.ok, true);
      const listingId1 = gexList1.listing.id;
      assert.equal(gexList1.listings.length, 1);

      cB.send({ t: 'gearExchange', op: 'browse', rarity: 'exotic' });
      const gexBrowse = await cB.waitFor(m => m.t === 'gearExchange' && m.op === 'browse', 5000, 'gearExchange browse');
      assert.equal(gexBrowse.ok, true);
      assert.equal(gexBrowse.listings.length, 1);
      assert.equal(gexBrowse.listings[0].id, listingId1);

      cA.send({ t: 'gearExchange', op: 'cancel', listingId: listingId1 });
      const gexCancel = await cA.waitFor(m => m.t === 'gearExchange' && m.op === 'cancel', 5000, 'gearExchange cancel');
      assert.equal(gexCancel.ok, true);
      assert.equal(gexCancel.listings.length, 0);

      // Re-list and have Pilot B buy it
      cA.send({ t: 'gearExchange', op: 'list', itemId: 'gear_e2e_exotic_lance', price: 2000 });
      const gexList2 = await cA.waitFor(m => m.t === 'gearExchange' && m.op === 'list', 5000, 'gearExchange list 2');
      assert.equal(gexList2.ok, true);
      const listingId2 = gexList2.listing.id;

      cB.send({ t: 'gearExchange', op: 'buy', listingId: listingId2 });
      const gexBuy = await cB.waitFor(m => m.t === 'gearExchange' && m.op === 'buy', 5000, 'gearExchange buy');
      assert.equal(gexBuy.ok, true);
      assert.equal(gexBuy.purchase.fee, 100);
      assert.equal(gexBuy.purchase.sellerProceeds, 1900);
      assert.equal(gexBuy.listings.length, 0);

      // Brief pause so the 20-burst MMO rate limiter refills before Phase 5 Guild Hall ops
      await new Promise(r => setTimeout(r, 400));

      // 5. Guild Hall (Phase 5): create guild -> deposit vault -> snapshot -> upgrade
      cA.send({ t: 'guild', op: 'create', name: 'Solaris Vanguard Guild', tag: 'SVGD', crestColor: '#3cf0ff' });
      const gCreate = await cA.waitFor(m => m.t === 'guild' && m.op === 'create', 5000, 'guild create');
      assert.equal(gCreate.ok, true);

      cA.send({ t: 'guild', op: 'depositCredits', amount: 10000 });
      const gDep = await cA.waitFor(m => m.t === 'guild' && m.op === 'depositCredits', 5000, 'guild depositCredits');
      assert.equal(gDep.ok, true);

      cA.send({ t: 'guildHall', op: 'snapshot' });
      const ghSnap = await cA.waitFor(m => m.t === 'guildHall' && m.op === 'snapshot', 5000, 'guildHall snapshot');
      assert.equal(ghSnap.ok, true);
      assert.ok(ghSnap.hall && ghSnap.buffs && ghSnap.catalog);
      assert.equal(ghSnap.buffs.pilotXpMult, 1);

      cA.send({ t: 'guildHall', op: 'upgrade', facilityId: 'warp_beacon' });
      const ghUpg = await cA.waitFor(m => m.t === 'guildHall' && m.op === 'upgrade', 5000, 'guildHall upgrade');
      assert.equal(ghUpg.ok, true);
      assert.equal(ghUpg.hall.facilities.warp_beacon, 1);
      assert.equal(ghUpg.buffs.pilotXpMult, 1.05);
      assert.equal(ghUpg.buffs.prestige, 100);
      assert.equal(ghUpg.vaultCredits, 4000);

      // 6. Seasonal Leaderboards (Phase 5): verify all 5 categories populated!
      cA.send({ t: 'mmoLeaderboard', op: 'snapshot' });
      const lbSnap = await cA.waitFor(
        m => m.t === 'mmoLeaderboard' && m.op === 'snapshot',
        5000,
        'mmoLeaderboard snapshot',
      );
      assert.equal(lbSnap.ok, true);
      assert.ok(lbSnap.data && lbSnap.data.seasonKey);
      const cats = lbSnap.data.categories;
      assert.ok(cats.pilot_level.length >= 1, 'pilot_level leaderboard should be populated');
      assert.ok(cats.world_bosses.length >= 1, 'world_bosses leaderboard should be populated');
      assert.ok(cats.wvw_score.length >= 1, 'wvw_score leaderboard should be populated');
      assert.ok(cats.instance_clears.length >= 1, 'instance_clears leaderboard should be populated');
      assert.ok(cats.guild_prestige.length >= 1, 'guild_prestige leaderboard should be populated');
    } finally {
      if (cA) cA.close();
      if (cB) cB.close();
      await srv2.stop();
    }
  },
);
