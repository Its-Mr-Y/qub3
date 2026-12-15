'use strict';

const { describe, it, beforeEach, afterEach } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('fs');
const os = require('os');
const path = require('path');

const { WalDatabase } = require('./db.js');
const {
  MAX_LEVEL,
  SECTOR_LEVELS,
  TIER_MIN_LEVEL,
  xpForLevel,
  levelForXp,
  ensureProgression,
  grantPilotXp,
  progressionSnapshot,
} = require('./progression.js');

const {
  RARITIES,
  SLOTS,
  PERK_POOL,
  UNIQUES,
  ensureGear,
  rollDrop,
  addLootToProfile,
  equipGear,
  unequipSlot,
  salvageGear,
  computeGearModifiers,
  gearSnapshot,
} = require('./loot.js');

function makeTempDir(prefix) {
  return fs.mkdtempSync(path.join(os.tmpdir(), prefix));
}

function makeSeededRng(seed = 1337) {
  let s = seed >>> 0;
  return () => {
    s = (s * 1664525 + 1013904223) >>> 0;
    return s / 0x100000000;
  };
}

describe('Phase 1 Progression Engine (mmo/progression.js)', () => {
  it('defines MAX_LEVEL=60, SECTOR_LEVELS, and TIER_MIN_LEVEL accurately', () => {
    assert.equal(MAX_LEVEL, 60);
    assert.deepEqual(SECTOR_LEVELS.hub, { min: 1, max: 60, band: 'All Levels' });
    assert.deepEqual(SECTOR_LEVELS.haven, { min: 1, max: 10, band: 'Lv 1–10' });
    assert.deepEqual(SECTOR_LEVELS.abyss, { min: 10, max: 20, band: 'Lv 10–20' });
    assert.deepEqual(SECTOR_LEVELS.drift, { min: 20, max: 30, band: 'Lv 20–30' });
    assert.deepEqual(SECTOR_LEVELS.foundry, { min: 30, max: 40, band: 'Lv 30–40' });
    assert.deepEqual(SECTOR_LEVELS.reach, { min: 40, max: 50, band: 'Lv 40–50' });
    assert.deepEqual(SECTOR_LEVELS.rim, { min: 50, max: 60, band: 'Lv 50–60' });

    assert.deepEqual(TIER_MIN_LEVEL, {
      common: 1,
      uncommon: 10,
      rare: 20,
      exotic: 35,
      ascended: 50,
      unique: 50,
    });
  });

  it('produces a smooth, strictly monotonic GW2-style XP curve from Lv 1 to Lv 60', () => {
    assert.equal(xpForLevel(1), 0);
    assert.equal(xpForLevel(0), 0);
    assert.equal(xpForLevel(-5), 0);

    // Early levels (1-10) should be brisk (~180-1200 XP per level with early playtest pacing boost).
    const lv1To2 = xpForLevel(2) - xpForLevel(1);
    const lv9To10 = xpForLevel(10) - xpForLevel(9);
    assert.ok(lv1To2 >= 180 && lv1To2 <= 300, `Lv 1->2 delta ${lv1To2} should be ~211`);
    assert.ok(lv9To10 >= 900 && lv9To10 <= 1200, `Lv 9->10 delta ${lv9To10} should be ~969`);

    let prevDelta = 0;
    for (let lvl = 2; lvl <= MAX_LEVEL; lvl += 1) {
      const cur = xpForLevel(lvl);
      const prev = xpForLevel(lvl - 1);
      const delta = cur - prev;
      assert.ok(cur > prev, `xpForLevel(${lvl}) must exceed xpForLevel(${lvl - 1})`);
      assert.ok(delta > prevDelta, `XP delta must increase smoothly at level ${lvl}`);
      prevDelta = delta;

      // Exact round-trip with levelForXp.
      assert.equal(levelForXp(cur), lvl);
      assert.equal(levelForXp(cur - 1), lvl - 1);
    }

    assert.equal(levelForXp(-100), 1);
    assert.equal(levelForXp(0), 1);
    assert.equal(levelForXp(xpForLevel(MAX_LEVEL) + 999999), MAX_LEVEL);
    assert.equal(xpForLevel(999), xpForLevel(MAX_LEVEL));
  });

  it('initializes progression, grants XP with level-ups, and builds accurate snapshots', () => {
    const prof = { name: 'PilotOne' };
    ensureProgression(prof);
    assert.equal(prof.pilotXp, 0);
    assert.equal(prof.pilotLevel, 1);

    const snap1 = progressionSnapshot(prof);
    assert.equal(snap1.level, 1);
    assert.equal(snap1.maxLevel, 60);
    assert.equal(snap1.totalXp, 0);
    assert.equal(snap1.xpIntoLevel, 0);
    assert.equal(snap1.xpForNext, xpForLevel(2));
    assert.equal(snap1.pct, 0);
    assert.deepEqual(snap1.unlockedTiers, ['common']);
    assert.equal(snap1.nextGate.level, 10);

    // Grant partial XP (no level up).
    const res1 = grantPilotXp(prof, 100, 'mining');
    assert.equal(res1.gained, 100);
    assert.equal(res1.source, 'mining');
    assert.equal(res1.oldLevel, 1);
    assert.equal(res1.newLevel, 1);
    assert.equal(res1.leveledUp, false);
    assert.ok(res1.snapshot.pct > 0 && res1.snapshot.pct < 1);

    // Grant enough XP to jump to Level 20+.
    const neededFor20 = xpForLevel(20) - prof.pilotXp + 50;
    const res2 = grantPilotXp(prof, neededFor20, 'world_event');
    assert.equal(res2.oldLevel, 1);
    assert.equal(res2.newLevel, 20);
    assert.equal(res2.leveledUp, true);
    assert.deepEqual(res2.snapshot.unlockedTiers, ['common', 'uncommon', 'rare']);
    assert.equal(res2.snapshot.nextGate.level, 30);

    // Grant XP to reach max level 60.
    const resMax = grantPilotXp(prof, xpForLevel(60), 'boss');
    assert.equal(resMax.newLevel, 60);
    assert.equal(resMax.snapshot.pct, 1);
    assert.equal(resMax.snapshot.xpForNext, 0);
    assert.equal(resMax.snapshot.nextGate, null);
    assert.deepEqual(resMax.snapshot.unlockedTiers, ['common', 'uncommon', 'rare', 'exotic', 'ascended', 'unique']);
  });
});

describe('Phase 1 Loot & Gear Engine (mmo/loot.js)', () => {
  let tmpDir;
  let walDb;

  beforeEach(() => {
    tmpDir = makeTempDir('qub3-loot-');
    walDb = new WalDatabase(tmpDir, { autoCompactEvery: 0 });
  });

  afterEach(() => {
    if (walDb) {
      walDb.close();
      walDb = null;
    }
    fs.rmSync(tmpDir, { recursive: true, force: true });
  });

  it('exports RARITIES, SLOTS, PERK_POOL (16+), and UNIQUES (4 relics + 4 boss uniques)', () => {
    assert.deepEqual(SLOTS, ['weapon', 'shield', 'thruster', 'utility']);

    assert.equal(RARITIES.common.color, '#a3a3a3');
    assert.equal(RARITIES.common.statMult, 1.0);
    assert.equal(RARITIES.common.perks, 0);
    assert.equal(RARITIES.common.minLevel, 1);
    assert.equal(RARITIES.common.salvageCredits, 15);

    assert.equal(RARITIES.uncommon.statMult, 1.04);
    assert.equal(RARITIES.rare.statMult, 1.08);
    assert.equal(RARITIES.exotic.statMult, 1.12);
    assert.equal(RARITIES.ascended.statMult, 1.15);
    assert.equal(RARITIES.ascended.highRoll, true);
    assert.equal(RARITIES.unique.statMult, 1.15);
    assert.equal(RARITIES.unique.salvageCredits, 2500);

    assert.ok(PERK_POOL.length >= 16, 'PERK_POOL must have at least 16 perks');
    for (const slot of SLOTS) {
      const slotPerks = PERK_POOL.filter(p => p.slot === slot);
      assert.ok(slotPerks.length >= 4, `Slot ${slot} should have at least 4 perks`);
    }

    const uniqueList = Object.values(UNIQUES);
    assert.ok(uniqueList.length >= 10);
    assert.equal(uniqueList.filter(u => u.oneOfOne).length, 4);
    assert.ok(uniqueList.filter(u => !u.oneOfOne).length >= 6);
    assert.equal(UNIQUES.sovereigns_lance.sectorId, 'rim');
    assert.equal(UNIQUES.velvet_leviathan_reel.sectorId, 'abyss');
    assert.equal(UNIQUES.foundry_slag_core.sectorId, 'foundry');
    assert.equal(UNIQUES.ghost_of_reach.sectorId, 'reach');
    assert.equal(UNIQUES.starbreaker_flak.sectorId, 'drift');
    assert.equal(UNIQUES.tempest_arc_coil.sectorId, 'foundry');
  });

  it('enforces horizontal stat ceiling (<= 1.15), perk counts, and Ascended top-20% high-roll band', () => {
    const rng = makeSeededRng(424242);
    const perkById = Object.fromEntries(PERK_POOL.map(p => [p.id, p]));
    const sectors = ['haven', 'abyss', 'drift', 'foundry', 'reach', 'rim'];
    const sources = ['npc', 'boss', 'event_gold', 'event_silver', 'salvage', 'fishing_rare'];

    let ascendedCount = 0;
    let exoticCount = 0;
    let rareCount = 0;

    for (let i = 0; i < 600; i += 1) {
      const sectorId = sectors[i % sectors.length];
      const source = sources[i % sources.length];
      const item = rollDrop({
        sectorId,
        source,
        pilotLevel: 55,
        luckBonus: 0.35,
        walDb,
        ownerName: `Pilot_${i}`,
        rng,
      });

      assert.ok(item.powerMult <= 1.15, `powerMult ${item.powerMult} must never exceed 1.15`);
      assert.equal(item.powerMult, RARITIES[item.rarity].statMult);
      assert.equal(item.perks.length, RARITIES[item.rarity].perks);
      assert.ok(SLOTS.includes(item.slot));

      // Perks must be distinct and belong to item.slot.
      const seenPerkIds = new Set();
      for (const perk of item.perks) {
        assert.ok(!seenPerkIds.has(perk.id), 'Duplicate perk rolled on single item');
        seenPerkIds.add(perk.id);
        const def = perkById[perk.id];
        assert.ok(def, `Unknown perk ${perk.id}`);
        assert.equal(def.slot, item.slot);
        assert.ok(perk.value >= def.minVal && perk.value <= def.maxVal);

        if (item.rarity === 'ascended') {
          const top20Floor = Math.round((def.minVal + 0.8 * (def.maxVal - def.minVal)) * 10) / 10;
          assert.ok(
            perk.value >= top20Floor,
            `Ascended perk ${perk.id} rolled ${perk.value}, expected >= ${top20Floor}`,
          );
        }
      }

      if (item.rarity === 'ascended') ascendedCount += 1;
      if (item.rarity === 'exotic') exoticCount += 1;
      if (item.rarity === 'rare') rareCount += 1;
    }

    assert.ok(ascendedCount > 0, 'Expected at least one Ascended drop in 600 rolls');
    assert.ok(exoticCount > 0, 'Expected at least one Exotic drop in 600 rolls');
    assert.ok(rareCount > 0, 'Expected at least one Rare drop in 600 rolls');
  });

  it('guarantees World Boss drops are Uncommon+ (Gold -> Rare+/Exotic) with 5 RPG stats', () => {
    const rng = makeSeededRng(90909);
    const rank = { common: 0, uncommon: 1, rare: 2, exotic: 3, ascended: 4, unique: 5 };
    let goldExoticOrBetter = 0;

    for (let i = 0; i < 120; i += 1) {
      const bossDrop = rollDrop({
        sectorId: 'haven',
        source: 'boss',
        pilotLevel: 5,
        luckBonus: 0.25,
        rng,
      });
      assert.ok(rank[bossDrop.rarity] >= rank.uncommon, `Boss drop rolled ${bossDrop.rarity}, expected Uncommon+`);
      assert.ok(bossDrop.stats && typeof bossDrop.stats === 'object');
      const statSum =
        bossDrop.stats.atk + bossDrop.stats.def + bossDrop.stats.dex + bossDrop.stats.agi + bossDrop.stats.mnd;
      assert.ok(statSum >= 12, `Uncommon+ boss drop stat budget ${statSum} should be >= 12`);

      const goldDrop = rollDrop({
        sectorId: 'haven',
        source: 'boss',
        pilotLevel: 5,
        luckBonus: 0.5,
        guaranteedRarity: 'rare',
        rng,
      });
      assert.ok(rank[goldDrop.rarity] >= rank.rare, `Gold boss drop rolled ${goldDrop.rarity}, expected Rare+`);
      if (rank[goldDrop.rarity] >= rank.exotic) goldExoticOrBetter += 1;
    }

    assert.ok(goldExoticOrBetter > 0, 'Expected Gold medal boss drops to have Exotic+ chance even in Haven');
  });

  it('guarantees 1-of-1 server relics can only be claimed once across WalDatabase restarts', () => {
    const claimedRelicIds = new Set();

    // Force unique rolls in `drift` (which has no sector-boss unique, so unique rolls target 1-of-1 relics).
    for (let i = 0; i < 4; i += 1) {
      const highRng = () => 0.999;
      const item = rollDrop({
        sectorId: 'drift',
        source: 'boss',
        pilotLevel: 60,
        luckBonus: 0.5,
        walDb,
        ownerName: `Claimer_${i}`,
        rng: highRng,
      });

      assert.equal(item.rarity, 'unique');
      assert.equal(item.oneOfOne, true);
      assert.ok(item.uniqueId, '1-of-1 relic must have uniqueId');
      assert.ok(!claimedRelicIds.has(item.uniqueId), `Relic ${item.uniqueId} was duplicated!`);
      claimedRelicIds.add(item.uniqueId);
    }

    assert.equal(claimedRelicIds.size, 4);
    assert.equal(walDb.count('relics'), 4);

    // Close and reopen WalDatabase from disk to verify durable persistence.
    walDb.close();
    walDb = new WalDatabase(tmpDir, { autoCompactEvery: 0 });
    assert.equal(walDb.count('relics'), 4);

    // 5th unique roll in `drift` must NOT duplicate a 1-of-1 relic; it falls through to drift's sector unique.
    const fifth = rollDrop({
      sectorId: 'drift',
      source: 'boss',
      pilotLevel: 60,
      luckBonus: 0.5,
      walDb,
      ownerName: 'LatePilot',
      rng: () => 0.999,
    });
    assert.equal(fifth.oneOfOne, false);
    assert.equal(fifth.rarity, 'unique');
    assert.equal(fifth.uniqueId, 'starbreaker_flak');

    // Unique roll in `rim` after all 1-of-1 relics are claimed still yields sector-boss unique `sovereigns_lance`.
    const rimBoss = rollDrop({
      sectorId: 'rim',
      source: 'boss',
      pilotLevel: 60,
      luckBonus: 0.5,
      walDb,
      ownerName: 'RimHunter',
      rng: () => 0.999,
    });
    assert.equal(rimBoss.rarity, 'unique');
    assert.equal(rimBoss.oneOfOne, false);
    assert.equal(rimBoss.uniqueId, 'sovereigns_lance');
  });

  it('enforces level gating, equip/swap/unequip, bag cap auto-salvage, and salvage payouts', () => {
    const prof = { name: 'Tester', pilotXp: 0, credits: 0, novaTokens: 0 };
    ensureProgression(prof);
    ensureGear(prof);

    const lowWeapon = {
      id: 'w_common',
      name: 'Standard Pulse Cannon',
      slot: 'weapon',
      rarity: 'common',
      color: RARITIES.common.color,
      minLevel: 1,
      powerMult: 1.0,
      perks: [],
      uniqueId: null,
      oneOfOne: false,
      sectorId: 'haven',
      createdAt: Date.now(),
    };
    const highWeapon = {
      id: 'w_ascended',
      name: 'Ascended Plasma Lance',
      slot: 'weapon',
      rarity: 'ascended',
      color: RARITIES.ascended.color,
      minLevel: 50,
      powerMult: 1.15,
      perks: [
        {
          id: 'overclocked_beam',
          name: 'Overclocked Beam',
          statKey: 'weaponDmgMult',
          value: 11.5,
          unit: '%',
          desc: '',
        },
        { id: 'thermal_vent', name: 'Thermal Vent', statKey: 'heatVentMult', value: 20.0, unit: '%', desc: '' },
      ],
      uniqueId: null,
      oneOfOne: false,
      sectorId: 'rim',
      createdAt: Date.now(),
    };

    addLootToProfile(prof, lowWeapon);
    addLootToProfile(prof, highWeapon);

    // Level 1 cannot equip Lv 50 Ascended weapon.
    const blocked = equipGear(prof, 'w_ascended');
    assert.equal(blocked.ok, false);
    assert.match(blocked.error, /Level 50/);

    // Level 1 can equip Common weapon.
    const eq1 = equipGear(prof, 'w_common');
    assert.equal(eq1.ok, true);
    assert.equal(prof.gear.equipped.weapon.id, 'w_common');

    // Cannot salvage equipped item.
    const badSalvage = salvageGear(prof, 'w_common');
    assert.equal(badSalvage.ok, false);

    // Level up to 50 and swap to Ascended weapon.
    grantPilotXp(prof, xpForLevel(50), 'test');
    const eq2 = equipGear(prof, 'w_ascended');
    assert.equal(eq2.ok, true);
    assert.equal(prof.gear.equipped.weapon.id, 'w_ascended');
    // Old common weapon returned to inventory.
    assert.ok(prof.gear.inventory.some(it => it.id === 'w_common'));

    // Salvage common weapon -> 15 credits, 0 nova tokens.
    const salvCommon = salvageGear(prof, 'w_common');
    assert.equal(salvCommon.ok, true);
    assert.equal(salvCommon.credits, 15);
    assert.equal(salvCommon.novaTokens, 0);
    assert.equal(prof.credits, 15);

    // Unequip Ascended weapon and salvage -> 900 credits, 1 Nova Token.
    const unq = unequipSlot(prof, 'weapon');
    assert.equal(unq.ok, true);
    assert.equal(prof.gear.equipped.weapon, null);

    const salvAsc = salvageGear(prof, 'w_ascended');
    assert.equal(salvAsc.ok, true);
    assert.equal(salvAsc.credits, 900);
    assert.equal(salvAsc.novaTokens, 1);
    assert.equal(prof.credits, 915);
    assert.equal(prof.novaTokens, 1);

    // Bag cap at 40: 41st item auto-salvages for credits.
    for (let i = 0; i < 40; i += 1) {
      const added = addLootToProfile(prof, { ...lowWeapon, id: `bag_${i}` });
      assert.equal(added.added, true);
      assert.equal(added.autoSalvaged, false);
    }
    assert.equal(prof.gear.inventory.length, 40);

    const overflow = addLootToProfile(prof, { ...lowWeapon, id: 'bag_overflow', rarity: 'rare' });
    assert.equal(overflow.added, false);
    assert.equal(overflow.autoSalvaged, true);
    assert.equal(overflow.credits, RARITIES.rare.salvageCredits);
    assert.equal(prof.gear.inventory.length, 40);
  });

  it('computes bounded PvE gear modifiers and returns complete gearSnapshot', () => {
    const prof = { name: 'EndgamePilot', pilotXp: xpForLevel(60) };
    ensureProgression(prof);
    ensureGear(prof);

    // Baseline empty gear -> all 1.0 multipliers.
    const baseMods = computeGearModifiers(prof);
    assert.equal(baseMods.weaponDmgMult, 1.0);
    assert.equal(baseMods.shieldCapMult, 1.0);
    assert.equal(baseMods.shieldRegenMult, 1.0);
    assert.equal(baseMods.speedMult, 1.0);
    assert.equal(baseMods.boostEffMult, 1.0);
    assert.equal(baseMods.miningYieldMult, 1.0);
    assert.equal(baseMods.fishingLuckMult, 1.0);
    assert.equal(baseMods.heatVentMult, 1.0);
    assert.deepEqual(baseMods.activePerks, []);

    // Equip 4 Ascended pieces.
    const loadout = [
      {
        id: 'eq_w',
        name: 'Ascended Rail Emitter',
        slot: 'weapon',
        rarity: 'ascended',
        color: RARITIES.ascended.color,
        minLevel: 50,
        powerMult: 1.15,
        perks: [
          {
            id: 'overclocked_beam',
            name: 'Overclocked Beam',
            statKey: 'weaponDmgMult',
            value: 12,
            unit: '%',
            desc: '',
          },
          { id: 'thermal_vent', name: 'Thermal Vent', statKey: 'heatVentMult', value: 22, unit: '%', desc: '' },
        ],
      },
      {
        id: 'eq_s',
        name: 'Ascended Aegis Matrix',
        slot: 'shield',
        rarity: 'ascended',
        color: RARITIES.ascended.color,
        minLevel: 50,
        powerMult: 1.15,
        perks: [
          {
            id: 'adaptive_capacitor',
            name: 'Adaptive Capacitor',
            statKey: 'shieldCapMult',
            value: 16,
            unit: '%',
            desc: '',
          },
          { id: 'rapid_recharge', name: 'Rapid Recharge', statKey: 'shieldRegenMult', value: 24, unit: '%', desc: '' },
        ],
      },
      {
        id: 'eq_t',
        name: 'Ascended Ion Drive',
        slot: 'thruster',
        rarity: 'ascended',
        color: RARITIES.ascended.color,
        minLevel: 50,
        powerMult: 1.15,
        perks: [
          { id: 'phase_thrusters', name: 'Phase Thrusters', statKey: 'speedMult', value: 12, unit: '%', desc: '' },
          {
            id: 'afterburn_efficiency',
            name: 'Afterburn Efficiency',
            statKey: 'boostEffMult',
            value: 22,
            unit: '%',
            desc: '',
          },
        ],
      },
      {
        id: 'eq_u',
        name: 'Ascended Astro Scanner',
        slot: 'utility',
        rarity: 'ascended',
        color: RARITIES.ascended.color,
        minLevel: 50,
        powerMult: 1.15,
        perks: [
          {
            id: 'deep_vein_resonator',
            name: 'Deep Vein Resonator',
            statKey: 'miningYieldMult',
            value: 24,
            unit: '%',
            desc: '',
          },
          { id: 'twin_cast_lure', name: 'Twin-Cast Lure', statKey: 'fishingLuckMult', value: 28, unit: '%', desc: '' },
        ],
      },
    ];

    for (const item of loadout) {
      addLootToProfile(prof, item);
      assert.equal(equipGear(prof, item.id).ok, true);
    }

    const snap = gearSnapshot(prof);
    assert.equal(snap.bagCap, 40);
    assert.equal(snap.modifiers.weaponDmgMult, 1.27);
    assert.equal(snap.modifiers.heatVentMult, 1.22);
    assert.equal(snap.modifiers.shieldCapMult, 1.31);
    assert.equal(snap.modifiers.shieldRegenMult, 1.24);
    assert.equal(snap.modifiers.speedMult, 1.21);
    assert.equal(snap.modifiers.boostEffMult, 1.37);
    assert.equal(snap.modifiers.miningYieldMult, 1.39);
    assert.equal(snap.modifiers.fishingLuckMult, 1.43);
    assert.equal(snap.modifiers.activePerks.length, 8);
  });
});
