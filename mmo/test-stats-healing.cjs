'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const net = require('node:net');
const crypto = require('node:crypto');
const { spawn } = require('node:child_process');

const THREE = require('three');
const WebSocket = require('ws');

const ROOT = path.resolve(__dirname, '..');
const S = require(path.join(ROOT, 'shared.js'))(THREE);
const loot = require('./loot.js');
const healing = require('./healing-tree.js');
const { ensureProgression, grantPilotXp, xpForLevel } = require('./progression.js');

const PLAY_PASS = 'qub3-stats-healing-pass';
const PLAY_COOKIE =
  'q3play=' + crypto.createHmac('sha256', PLAY_PASS).update('qub3-play-v1').digest('hex').slice(0, 40);

function makeSeededRng(seed = 2026) {
  let s = seed >>> 0;
  return () => {
    s = (Math.imul(s, 1664525) + 1013904223) >>> 0;
    return s / 0x100000000;
  };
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
      for (let i = 0; i < waiters.length; i += 1) {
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

async function startServer() {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-stats-heal-'));
  const dataPath = path.join(tmpDir, 'qub3.json');
  const port = await getFreePort();
  const adminPort = await getFreePort();
  const child = spawn(process.execPath, [path.join(ROOT, 'server.js')], {
    cwd: ROOT,
    env: {
      ...process.env,
      PORT: String(port),
      HOST: '127.0.0.1',
      ADMIN_PORT: String(adminPort),
      QUB3_DATA: dataPath,
      QUB3_DATA_DIR: tmpDir,
      QUB3_ALLOW_FRESH: '1',
      QUB3_ACCOUNTS: 'off',
      QUB3_PLAY_PASS: PLAY_PASS,
      QUB3_TEST: '1',
      LOBBY_MS: '60000',
    },
    stdio: ['ignore', 'pipe', 'pipe'],
  });

  await new Promise((resolve, reject) => {
    let settled = false;
    let logs = '';
    const timer = setTimeout(() => {
      if (!settled) {
        settled = true;
        reject(new Error(`Server failed to start within 15s. logs: ${logs}`));
      }
    }, 15000);

    const onChunk = buf => {
      const txt = buf.toString('utf8');
      logs += txt;
      if (!settled && txt.includes(`QUB3 server on 127.0.0.1:${port}`)) {
        settled = true;
        clearTimeout(timer);
        resolve();
      }
    };
    child.stdout.on('data', onChunk);
    child.stderr.on('data', onChunk);
    child.once('exit', code => {
      if (!settled) {
        settled = true;
        clearTimeout(timer);
        reject(new Error(`Server exited early with code ${code}. logs: ${logs}`));
      }
    });
  });

  return {
    port,
    async stop() {
      if (child.exitCode === null) {
        try {
          child.kill('SIGTERM');
        } catch {}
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

test('mmo/loot.js exports STAT_KEYS, STAT_ARCHETYPES, medbeam, healing perks, and lifebinder_emitter', () => {
  assert.deepEqual([...loot.STAT_KEYS], ['atk', 'def', 'dex', 'agi', 'mnd']);
  assert.deepEqual(Object.keys(loot.STAT_ARCHETYPES).sort(), [
    'balanced',
    'medic',
    'sharpshooter',
    'speedster',
    'striker',
    'tank',
  ]);
  assert.equal(loot.STAT_ARCHETYPES.striker.name, 'Striker');
  assert.equal(loot.STAT_ARCHETYPES.tank.name, 'Bulwark');
  assert.equal(loot.STAT_ARCHETYPES.speedster.name, 'Zephyr');
  assert.equal(loot.STAT_ARCHETYPES.sharpshooter.name, 'Deadeye');
  assert.equal(loot.STAT_ARCHETYPES.medic.name, 'Mender');
  assert.equal(loot.STAT_ARCHETYPES.balanced.name, 'Vanguard');

  assert.ok(loot.WEAPON_FAMILIES.includes('medbeam'));
  assert.ok(loot.SLOT_NOUNS.weapon.includes('Nanite Repair Beam'));
  assert.equal(loot.WEAPON_FAMILIES.indexOf('medbeam'), loot.SLOT_NOUNS.weapon.indexOf('Nanite Repair Beam'));

  const perkById = Object.fromEntries(loot.PERK_POOL.map(p => [p.id, p]));
  assert.ok(perkById.nanite_overdrive);
  assert.equal(perkById.nanite_overdrive.statKey, 'healMult');
  assert.equal(perkById.nanite_overdrive.minVal, 8);
  assert.equal(perkById.nanite_overdrive.maxVal, 22);

  assert.ok(perkById.triage_capacitor);
  assert.equal(perkById.triage_capacitor.statKey, 'shieldRegenMult');
  assert.equal(perkById.triage_capacitor.minVal, 6);
  assert.equal(perkById.triage_capacitor.maxVal, 18);

  const lb = loot.UNIQUES.lifebinder_emitter;
  assert.ok(lb);
  assert.equal(lb.name, 'Lifebinder Emitter');
  assert.equal(lb.slot, 'weapon');
  assert.equal(lb.weaponFamily, 'medbeam');
  assert.equal(lb.sectorId, 'haven');
  assert.equal(lb.archetype, 'medic');
  assert.deepEqual([...lb.fixedPerks], ['nanite_overdrive', 'triage_capacitor']);
});

test('rollDrop rolls archetype & exact rarity stat budgets for every item', () => {
  const rng = makeSeededRng(7777);
  const budgets = { common: 6, uncommon: 12, rare: 20, exotic: 30, ascended: 40, unique: 44 };
  const seenArchetypes = new Set();

  for (let i = 0; i < 300; i += 1) {
    const item = loot.rollDrop({
      sectorId: i % 2 === 0 ? 'rim' : 'haven',
      source: i % 3 === 0 ? 'boss' : 'npc',
      pilotLevel: 55,
      luckBonus: 0.4,
      rng,
    });
    assert.ok(loot.STAT_ARCHETYPES[item.archetype], `Invalid archetype ${item.archetype}`);
    seenArchetypes.add(item.archetype);
    assert.ok(item.stats && typeof item.stats === 'object');
    const sum = loot.STAT_KEYS.reduce((acc, k) => acc + item.stats[k], 0);
    assert.equal(sum, budgets[item.rarity], `Stat sum mismatch for ${item.rarity}`);
    const arch = loot.STAT_ARCHETYPES[item.archetype];
    if (arch.primary && arch.secondary) {
      assert.ok(
        item.stats[arch.primary] >= item.stats[arch.secondary],
        `Primary ${arch.primary} should be >= secondary ${arch.secondary} on ${item.archetype}`,
      );
    }
  }
  assert.equal(seenArchetypes.size, 6, 'All 6 archetypes should roll');
});

test('computeGearModifiers & gearSnapshot sum 5 stats, detect buildArchetype, and translate to bounded multipliers', () => {
  const cases = [
    { archetype: 'tank', expectedLabel: 'Tank', stats: { atk: 4, def: 18, dex: 4, agi: 4, mnd: 10 } },
    { archetype: 'speedster', expectedLabel: 'Speedster', stats: { atk: 4, def: 4, dex: 10, agi: 18, mnd: 4 } },
    { archetype: 'medic', expectedLabel: 'Healer', stats: { atk: 4, def: 10, dex: 4, agi: 4, mnd: 18 } },
    { archetype: 'striker', expectedLabel: 'Striker', stats: { atk: 18, def: 4, dex: 10, agi: 4, mnd: 4 } },
    { archetype: 'sharpshooter', expectedLabel: 'Sharpshooter', stats: { atk: 10, def: 4, dex: 18, agi: 4, mnd: 4 } },
    { archetype: 'balanced', expectedLabel: 'Hybrid', stats: { atk: 8, def: 8, dex: 8, agi: 8, mnd: 8 } },
  ];

  for (const tc of cases) {
    const prof = { name: `Pilot_${tc.archetype}`, pilotXp: xpForLevel(60) };
    ensureProgression(prof);
    loot.ensureGear(prof);
    for (const slot of loot.SLOTS) {
      const item = {
        id: `it_${tc.archetype}_${slot}`,
        name: `Ascended ${slot}`,
        slot,
        rarity: 'ascended',
        minLevel: 50,
        powerMult: 1.15,
        archetype: tc.archetype,
        stats: { ...tc.stats },
        perks: [],
      };
      loot.addLootToProfile(prof, item);
      assert.equal(loot.equipGear(prof, item.id).ok, true);
    }

    const snap = loot.gearSnapshot(prof);
    assert.equal(snap.buildArchetype, tc.expectedLabel);
    assert.equal(snap.modifiers.buildArchetype, tc.expectedLabel);
    assert.deepEqual(snap.stats, {
      atk: tc.stats.atk * 4,
      def: tc.stats.def * 4,
      dex: tc.stats.dex * 4,
      agi: tc.stats.agi * 4,
      mnd: tc.stats.mnd * 4,
    });

    if (tc.archetype === 'tank') {
      assert.ok(snap.modifiers.hullCapMult > 1.24, 'Tank DEF should boost hullCapMult');
      assert.ok(snap.modifiers.shieldCapMult > 1.39, 'Tank DEF should boost shieldCapMult');
    } else if (tc.archetype === 'speedster') {
      assert.ok(snap.modifiers.speedMult > 1.24, 'Speedster AGI should boost speedMult');
      assert.ok(snap.modifiers.boostEffMult > 1.35, 'Speedster AGI should boost boostEffMult');
    } else if (tc.archetype === 'medic') {
      assert.ok(snap.modifiers.healMult > 1.42, 'Medic MND should boost healMult');
      assert.ok(snap.modifiers.shieldRegenMult > 1.2, 'Medic MND should boost shieldRegenMult');
    } else if (tc.archetype === 'striker') {
      assert.ok(snap.modifiers.weaponDmgMult > 1.32, 'Striker ATK should boost weaponDmgMult');
    } else if (tc.archetype === 'sharpshooter') {
      assert.ok(snap.modifiers.heatVentMult > 1.2, 'Sharpshooter DEX should boost heatVentMult');
      assert.ok(snap.modifiers.miningYieldMult > 1.28, 'Sharpshooter DEX should boost miningYieldMult');
      assert.ok(snap.modifiers.fishingLuckMult > 1.28, 'Sharpshooter DEX should boost fishingLuckMult');
    }
  }
});

test('mmo/healing-tree.js handles XP, leveling, 1pt/3lvls starting at Lv 1, talent unlocks, and modifiers', () => {
  assert.equal(healing.HEALING_TALENTS.length, 6);
  const prof = { name: 'MedicPilot' };
  healing.ensureHealing(prof);

  const s1 = healing.healingSnapshot(prof);
  assert.equal(s1.level, 1);
  assert.equal(s1.totalPoints, 1);
  assert.equal(s1.availablePoints, 1);
  assert.equal(s1.modifiers.healOutputMult, 1.0);

  // Cannot unlock Lv 4 talent at Lv 1
  const blocked = healing.unlockTalent(prof, 'triage_shielding');
  assert.equal(blocked.ok, false);
  assert.match(blocked.error, /Level 4/);

  // Unlock Lv 1 talent nanite_surge
  const u1 = healing.unlockTalent(prof, 'nanite_surge');
  assert.equal(u1.ok, true);
  assert.equal(u1.snapshot.availablePoints, 0);
  assert.equal(u1.snapshot.modifiers.healOutputMult, 1.15);

  // Cannot unlock second Lv 1 talent with 0 points
  const noPts = healing.unlockTalent(prof, 'combat_mend');
  assert.equal(noPts.ok, false);
  assert.match(noPts.error, /points/i);

  // Grant XP to reach Lv 8 (totalPoints = 1 + floor(7/3) = 3)
  const xpNeeded = healing.xpForHealingLevel(8) - prof.healing.xp;
  const xpRes = healing.grantHealingXp(prof, xpNeeded);
  assert.equal(xpRes.leveledUp, true);
  assert.equal(xpRes.newLevel, 8);
  assert.equal(xpRes.snapshot.totalPoints, 3);
  assert.equal(xpRes.snapshot.availablePoints, 2);

  assert.equal(healing.unlockTalent(prof, 'triage_shielding').ok, true);
  assert.equal(healing.unlockTalent(prof, 'emergency_overheal').ok, true);

  // Grant XP to Lv 16 (6 points total) and unlock remaining 3 Support Tactician talents
  healing.grantHealingXp(prof, healing.xpForHealingLevel(16) - prof.healing.xp);
  assert.equal(healing.unlockTalent(prof, 'combat_mend').ok, true);
  assert.equal(healing.unlockTalent(prof, 'aegis_link').ok, true);
  assert.equal(healing.unlockTalent(prof, 'revival_pulse').ok, true);

  const mods = healing.computeHealingModifiers(prof);
  assert.equal(mods.healOutputMult, 1.15);
  assert.equal(mods.triageMult, 1.2);
  assert.equal(mods.emergencyOverheal, true);
  assert.equal(mods.combatMendRatio, 0.25);
  assert.equal(mods.beamRangeMult, 1.12);
  assert.equal(mods.beamHeatMult, 0.85);
  assert.equal(mods.revivalPulseRatio, 0.1);
  assert.equal(mods.revivalPulseRadius, 240);
});

test('shared.js, service-catalog.json, and OriginalSectors SHA-256 include medbeam and mbeam1..5', () => {
  assert.ok(S.WEAPONS.medbeam, 'Missing medbeam in shared.js WEAPONS');
  assert.equal(S.WEAPONS.medbeam.name, 'Nanite Repair Beam');
  assert.equal(S.WEAPONS.medbeam.type, 'Support');
  assert.equal(S.WEAPONS.medbeam.heal, 22);
  assert.equal(S.WEAPONS.medbeam.dmg, 10);
  assert.equal(S.WEAPONS.medbeam.beam, true);
  assert.equal(S.WEAPONS.medbeam.range, 750);
  assert.equal(S.PRICES.wep.medbeam, 0);

  for (let t = 1; t <= 5; t += 1) {
    const id = `mbeam${t}`;
    assert.ok(S.CRAFT[id], `Missing ${id} in CRAFT`);
    assert.equal(S.CRAFT[id].wep, 'medbeam');
    assert.equal(S.CRAFT[id].tier, t);
    assert.ok(S.VAULT_KEYS.includes(id), `Missing ${id} in VAULT_KEYS`);
  }

  const sharedSha = crypto
    .createHash('sha256')
    .update(fs.readFileSync(path.join(ROOT, 'shared.js')))
    .digest('hex');
  const svc = JSON.parse(
    fs.readFileSync(path.join(ROOT, 'native', 'Unity', 'Assets', 'Resources', 'service-catalog.json'), 'utf8'),
  );
  assert.equal(svc.hash, sharedSha);
  assert.ok(svc.WEAPONS.medbeam);
  assert.ok(svc.CRAFT.mbeam1 && svc.CRAFT.mbeam5);

  for (const fname of ['catalog.json', 'references.json']) {
    const p = path.join(ROOT, 'native', 'Unity', 'Assets', 'Resources', 'OriginalSectors', fname);
    const data = JSON.parse(fs.readFileSync(p, 'utf8'));
    assert.equal(data.sourceSha256['shared.js'], sharedSha, `${fname} shared.js SHA-256 mismatch`);
  }
});

test('Live WS E2E: welcome includes healing snapshot & { t: "healing", op: "snapshot" | "unlock" } works', async () => {
  const srv = await startServer();
  let client;
  try {
    client = await connectClient(srv.port);
    client.send({ t: 'hello', name: 'HealerE2E', mode: 'hub' });
    const welcome = await client.waitFor(m => m.t === 'welcome', 6000, 'welcome');

    assert.ok(welcome.healing, 'welcome missing healing snapshot');
    assert.equal(welcome.healing.level, 1);
    assert.equal(welcome.healing.availablePoints, 1);
    assert.ok(
      welcome.gear && welcome.gear.stats && welcome.gear.buildArchetype,
      'welcome.gear missing stats/buildArchetype',
    );

    // Request snapshot
    client.send({ t: 'healing', op: 'snapshot' });
    const snapMsg = await client.waitFor(m => m.t === 'healing' && m.op === 'snapshot', 6000, 'healing snapshot');
    assert.equal(snapMsg.ok, true);
    assert.equal(snapMsg.healing.talents.length, 6);

    // Unlock Lv 1 talent
    client.send({ t: 'healing', op: 'unlock', talentId: 'nanite_surge' });
    const unlockOk = await client.waitFor(m => m.t === 'healing' && m.op === 'unlock', 6000, 'healing unlock ok');
    assert.equal(unlockOk.ok, true);
    assert.equal(unlockOk.healing.availablePoints, 0);
    assert.equal(unlockOk.healing.modifiers.healOutputMult, 1.15);
    assert.ok(unlockOk.healing.unlockedTalents.includes('nanite_surge'));

    // Second unlock fails (no points)
    client.send({ t: 'healing', op: 'unlock', talentId: 'combat_mend' });
    const unlockFail = await client.waitFor(m => m.t === 'healing' && m.op === 'unlock', 6000, 'healing unlock fail');
    assert.equal(unlockFail.ok, false);
    assert.match(unlockFail.error, /points/i);
  } finally {
    if (client) client.close();
    await srv.stop();
  }
});
