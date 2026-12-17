'use strict';

/**
 * QUB3 Phase 1 — Loot & Gear Engine
 * Pure CommonJS, zero external dependencies.
 *
 * Fused GW2 Horizontal Stat Cap (max 1.15x powerMult at Ascended & Unique)
 * + God-Roll Perk Chase (Ascended rolls top 20% of perk ranges)
 * + Exclusive Sector-Boss Uniques & 1-of-1 Server Relics backed by WalDatabase.
 */

const crypto = require('crypto');
const { ensureProgression } = require('./progression.js');

const BAG_CAP = 60;

const SLOTS = Object.freeze(['weapon', 'shield', 'thruster', 'utility']);

const STAT_KEYS = Object.freeze(['atk', 'def', 'dex', 'agi', 'mnd']);

const STAT_ARCHETYPES = Object.freeze({
  striker: Object.freeze({
    id: 'striker',
    name: 'Striker',
    buildLabel: 'Striker',
    primary: 'atk',
    secondary: 'dex',
    weights: Object.freeze({ atk: 0.45, dex: 0.25, agi: 0.12, def: 0.1, mnd: 0.08 }),
  }),
  tank: Object.freeze({
    id: 'tank',
    name: 'Bulwark',
    buildLabel: 'Tank',
    primary: 'def',
    secondary: 'mnd',
    weights: Object.freeze({ def: 0.45, mnd: 0.25, atk: 0.12, dex: 0.1, agi: 0.08 }),
  }),
  speedster: Object.freeze({
    id: 'speedster',
    name: 'Zephyr',
    buildLabel: 'Speedster',
    primary: 'agi',
    secondary: 'dex',
    weights: Object.freeze({ agi: 0.45, dex: 0.25, atk: 0.12, mnd: 0.1, def: 0.08 }),
  }),
  sharpshooter: Object.freeze({
    id: 'sharpshooter',
    name: 'Deadeye',
    buildLabel: 'Sharpshooter',
    primary: 'dex',
    secondary: 'atk',
    weights: Object.freeze({ dex: 0.45, atk: 0.25, agi: 0.12, mnd: 0.1, def: 0.08 }),
  }),
  medic: Object.freeze({
    id: 'medic',
    name: 'Mender',
    buildLabel: 'Healer',
    primary: 'mnd',
    secondary: 'def',
    weights: Object.freeze({ mnd: 0.45, def: 0.25, dex: 0.12, agi: 0.1, atk: 0.08 }),
  }),
  balanced: Object.freeze({
    id: 'balanced',
    name: 'Vanguard',
    buildLabel: 'Hybrid',
    primary: null,
    secondary: null,
    weights: Object.freeze({ atk: 0.2, def: 0.2, dex: 0.2, agi: 0.2, mnd: 0.2 }),
  }),
});

const ARCHETYPE_IDS = Object.freeze(Object.keys(STAT_ARCHETYPES));

const RARITY_STAT_BUDGET = Object.freeze({
  common: 6,
  uncommon: 12,
  rare: 20,
  exotic: 30,
  legendary: 42,
  ascended: 42,
  unique: 48,
});

const RARITY_ORDER = Object.freeze(['common', 'uncommon', 'rare', 'exotic', 'legendary', 'unique']);

const RARITY_RANK = Object.freeze({
  common: 0,
  uncommon: 1,
  rare: 2,
  exotic: 3,
  legendary: 4,
  ascended: 4,
  unique: 5,
});

// Fuel Scoop rarity bonuses: higher crafted rarity improves gas yield, exotic seed rate, and skim speed.
const RARITY_SCOOP_MULT = Object.freeze({
  common: 1.0,
  uncommon: 1.08,
  rare: 1.18,
  exotic: 1.3,
  legendary: 1.45,
  ascended: 1.45,
  unique: 1.55,
});

const RARITY_SCOOP_CD_MULT = Object.freeze({
  common: 1.0,
  uncommon: 0.96,
  rare: 0.91,
  exotic: 0.85,
  legendary: 0.78,
  ascended: 0.78,
  unique: 0.75,
});

/**
 * Computes crafting rarity weights (Common -> Legendary, summing to 100) scaled by Engineering level (1..60).
 * Every rarity is craftable at every level; higher Engineering smoothly improves Rare/Exotic/Legendary odds.
 */
function craftRarityWeights(engineeringLevel = 1) {
  const lv = Math.max(1, Math.min(60, Number(engineeringLevel) || 1));
  const t = (lv - 1) / 59; // 0.0 at Lv 1 -> 1.0 at Lv 60
  return [
    ['common', 46 + (12 - 46) * t], // 46% -> 12%
    ['uncommon', 28 + (20 - 28) * t], // 28% -> 20%
    ['rare', 15 + (26 - 15) * t], // 15% -> 26%
    ['exotic', 8 + (24 - 8) * t], //  8% -> 24%
    ['legendary', 3 + (18 - 3) * t], //  3% -> 18%
  ];
}

const RARITIES = Object.freeze({
  common: Object.freeze({
    id: 'common',
    name: 'Common',
    color: '#a3a3a3',
    statMult: 1.0,
    perks: 0,
    highRoll: false,
    minLevel: 1,
    salvageCredits: 15,
  }),
  uncommon: Object.freeze({
    id: 'uncommon',
    name: 'Uncommon',
    color: '#4ccb65',
    statMult: 1.05,
    perks: 1,
    highRoll: false,
    minLevel: 1,
    salvageCredits: 45,
  }),
  rare: Object.freeze({
    id: 'rare',
    name: 'Rare',
    color: '#549dff',
    statMult: 1.1,
    perks: 1,
    highRoll: false,
    minLevel: 1,
    salvageCredits: 120,
  }),
  exotic: Object.freeze({
    id: 'exotic',
    name: 'Exotic',
    color: '#ffb85c',
    statMult: 1.15,
    perks: 2,
    highRoll: false,
    minLevel: 1,
    salvageCredits: 350,
  }),
  legendary: Object.freeze({
    id: 'legendary',
    name: 'Legendary',
    color: '#ff4db8',
    statMult: 1.22,
    perks: 2,
    highRoll: true,
    minLevel: 1,
    salvageCredits: 950,
  }),
  ascended: Object.freeze({
    id: 'ascended',
    name: 'Legendary',
    color: '#ff4db8',
    statMult: 1.22,
    perks: 2,
    highRoll: true,
    minLevel: 1,
    salvageCredits: 950,
  }),
  unique: Object.freeze({
    id: 'unique',
    name: 'Unique',
    color: '#ff384c',
    statMult: 1.25,
    perks: 2,
    highRoll: true,
    minLevel: 1,
    salvageCredits: 2500,
  }),
});

const PERK_POOL = Object.freeze([
  // Weapon perks
  Object.freeze({
    id: 'thermal_vent',
    name: 'Thermal Vent',
    slot: 'weapon',
    statKey: 'heatVentMult',
    minVal: 8,
    maxVal: 22,
    unit: '%',
    desc: 'Increases weapon heat dissipation rate',
  }),
  Object.freeze({
    id: 'siphon_rounds',
    name: 'Siphon Rounds',
    slot: 'weapon',
    statKey: 'shieldRegenMult',
    minVal: 4,
    maxVal: 12,
    unit: '%',
    desc: 'Weapon impacts siphon energy into shield recharge',
  }),
  Object.freeze({
    id: 'overclocked_beam',
    name: 'Overclocked Beam',
    slot: 'weapon',
    statKey: 'weaponDmgMult',
    minVal: 4,
    maxVal: 12,
    unit: '%',
    desc: 'Boosts direct weapon damage output',
  }),
  Object.freeze({
    id: 'armor_shred',
    name: 'Armor Shred',
    slot: 'weapon',
    statKey: 'weaponDmgMult',
    minVal: 5,
    maxVal: 14,
    unit: '%',
    desc: 'Weakens hostile hull plating under sustained fire',
  }),
  Object.freeze({
    id: 'tight_choke',
    name: 'Tight Choke',
    slot: 'weapon',
    statKey: 'weaponDmgMult',
    minVal: 6,
    maxVal: 16,
    unit: '%',
    desc: 'Focuses scatter patterns and bolt convergence',
  }),
  Object.freeze({
    id: 'chain_surge',
    name: 'Chain Surge',
    slot: 'weapon',
    statKey: 'weaponDmgMult',
    minVal: 5,
    maxVal: 15,
    unit: '%',
    desc: 'Amplifies arc jumps and energy cascade damage',
  }),
  Object.freeze({
    id: 'overpressure_core',
    name: 'Overpressure Core',
    slot: 'weapon',
    statKey: 'weaponDmgMult',
    minVal: 6,
    maxVal: 16,
    unit: '%',
    desc: 'Supercharges explosive plasma and rocket payloads',
  }),
  Object.freeze({
    id: 'spool_accelerator',
    name: 'Spool Accelerator',
    slot: 'weapon',
    statKey: 'heatVentMult',
    minVal: 8,
    maxVal: 20,
    unit: '%',
    desc: 'Cools rapid-fire barrels during sustained bursts',
  }),
  Object.freeze({
    id: 'nanite_overdrive',
    name: 'Nanite Overdrive',
    slot: 'weapon',
    statKey: 'healMult',
    minVal: 8,
    maxVal: 22,
    unit: '%',
    desc: 'Amplifies Nanite Repair Beam healing output',
  }),
  Object.freeze({
    id: 'triage_capacitor',
    name: 'Triage Capacitor',
    slot: 'weapon',
    statKey: 'shieldRegenMult',
    minVal: 6,
    maxVal: 18,
    unit: '%',
    desc: 'Boosts shield regeneration and triage recovery',
  }),

  // Shield perks
  Object.freeze({
    id: 'adaptive_capacitor',
    name: 'Adaptive Capacitor',
    slot: 'shield',
    statKey: 'shieldCapMult',
    minVal: 6,
    maxVal: 16,
    unit: '%',
    desc: 'Expands maximum shield capacity',
  }),
  Object.freeze({
    id: 'phase_shell',
    name: 'Phase Shell',
    slot: 'shield',
    statKey: 'shieldCapMult',
    minVal: 5,
    maxVal: 15,
    unit: '%',
    desc: 'Harmonic barrier absorbs incoming kinetic spikes',
  }),
  Object.freeze({
    id: 'rapid_recharge',
    name: 'Rapid Recharge',
    slot: 'shield',
    statKey: 'shieldRegenMult',
    minVal: 8,
    maxVal: 24,
    unit: '%',
    desc: 'Accelerates shield regeneration rate',
  }),
  Object.freeze({
    id: 'reactive_burst',
    name: 'Reactive Burst',
    slot: 'shield',
    statKey: 'weaponDmgMult',
    minVal: 3,
    maxVal: 9,
    unit: '%',
    desc: 'Redirects shield harmonics into weapon output',
  }),

  // Thruster perks
  Object.freeze({
    id: 'phase_thrusters',
    name: 'Phase Thrusters',
    slot: 'thruster',
    statKey: 'speedMult',
    minVal: 4,
    maxVal: 12,
    unit: '%',
    desc: 'Increases peak cruise and combat flight speed',
  }),
  Object.freeze({
    id: 'afterburn_efficiency',
    name: 'Afterburn Efficiency',
    slot: 'thruster',
    statKey: 'boostEffMult',
    minVal: 8,
    maxVal: 22,
    unit: '%',
    desc: 'Reduces afterburner energy drain',
  }),
  Object.freeze({
    id: 'drift_stabilizer',
    name: 'Drift Stabilizer',
    slot: 'thruster',
    statKey: 'speedMult',
    minVal: 3,
    maxVal: 10,
    unit: '%',
    desc: 'Improves lateral thrust and cornering velocity',
  }),
  Object.freeze({
    id: 'vector_boost',
    name: 'Vector Boost',
    slot: 'thruster',
    statKey: 'boostEffMult',
    minVal: 6,
    maxVal: 18,
    unit: '%',
    desc: 'Channels micro-bursts for longer boost chains',
  }),

  // Utility perks
  Object.freeze({
    id: 'twin_cast_lure',
    name: 'Twin-Cast Lure',
    slot: 'utility',
    statKey: 'fishingLuckMult',
    minVal: 10,
    maxVal: 28,
    unit: '%',
    desc: 'Increases rare nebula fish bite chance',
  }),
  Object.freeze({
    id: 'deep_vein_resonator',
    name: 'Deep Vein Resonator',
    slot: 'utility',
    statKey: 'miningYieldMult',
    minVal: 8,
    maxVal: 24,
    unit: '%',
    desc: 'Extracts bonus ore from rich asteroid seams',
  }),
  Object.freeze({
    id: 'salvage_magnet',
    name: 'Salvage Magnet',
    slot: 'utility',
    statKey: 'miningYieldMult',
    minVal: 6,
    maxVal: 18,
    unit: '%',
    desc: 'Pulls extra refined fragments from wrecks and veins',
  }),
  Object.freeze({
    id: 'lucky_scanner',
    name: 'Lucky Scanner',
    slot: 'utility',
    statKey: 'fishingLuckMult',
    minVal: 8,
    maxVal: 22,
    unit: '%',
    desc: 'Detects rare anomalies and high-grade catches',
  }),
]);

const PERKS_BY_ID = Object.freeze(
  PERK_POOL.reduce((acc, perk) => {
    acc[perk.id] = perk;
    return acc;
  }, Object.create(null)),
);

const UNIQUES = Object.freeze({
  // 4 ultra-rare 1-of-1 server relics
  aether_compass: Object.freeze({
    id: 'aether_compass',
    name: 'Aether Compass',
    slot: 'utility',
    oneOfOne: true,
    sectorId: null,
    minLevel: 50,
    fixedPerks: Object.freeze(['lucky_scanner', 'twin_cast_lure']),
    desc: 'One-of-one navigational relic attuned to astral currents.',
  }),
  chrono_capacitor: Object.freeze({
    id: 'chrono_capacitor',
    name: 'Chrono Capacitor',
    slot: 'shield',
    oneOfOne: true,
    sectorId: null,
    minLevel: 50,
    fixedPerks: Object.freeze(['adaptive_capacitor', 'rapid_recharge']),
    desc: 'One-of-one temporal shield core that rewinds hull fractures.',
  }),
  void_forged_plate: Object.freeze({
    id: 'void_forged_plate',
    name: 'Void-Forged Plate',
    slot: 'weapon',
    weaponFamily: 'laser',
    oneOfOne: true,
    sectorId: null,
    minLevel: 50,
    fixedPerks: Object.freeze(['overclocked_beam', 'armor_shred']),
    desc: 'One-of-one dark-matter emitter forged at the outer rim.',
  }),
  singularity_beacon: Object.freeze({
    id: 'singularity_beacon',
    name: 'Singularity Beacon',
    slot: 'thruster',
    oneOfOne: true,
    sectorId: null,
    minLevel: 50,
    fixedPerks: Object.freeze(['phase_thrusters', 'afterburn_efficiency']),
    desc: 'One-of-one gravity-slingshot thruster core.',
  }),

  // 4 sector-boss exclusives
  sovereigns_lance: Object.freeze({
    id: 'sovereigns_lance',
    name: "Sovereign's Lance",
    slot: 'weapon',
    weaponFamily: 'mag',
    oneOfOne: false,
    sectorId: 'rim',
    minLevel: 50,
    fixedPerks: Object.freeze(['overclocked_beam', 'thermal_vent']),
    desc: 'Signature rail-beam recovered from Black Rim sovereigns.',
  }),
  velvet_leviathan_reel: Object.freeze({
    id: 'velvet_leviathan_reel',
    name: 'Velvet Leviathan Reel',
    slot: 'utility',
    oneOfOne: false,
    sectorId: 'abyss',
    minLevel: 50,
    fixedPerks: Object.freeze(['twin_cast_lure', 'lucky_scanner']),
    desc: 'Spun from Velvet Abyss synth-nebula filaments.',
  }),
  foundry_slag_core: Object.freeze({
    id: 'foundry_slag_core',
    name: 'Foundry Slag Core',
    slot: 'shield',
    oneOfOne: false,
    sectorId: 'foundry',
    minLevel: 50,
    fixedPerks: Object.freeze(['phase_shell', 'reactive_burst']),
    desc: 'Superheated industrial shield core salvaged in The Foundry.',
  }),
  ghost_of_reach: Object.freeze({
    id: 'ghost_of_reach',
    name: 'Ghost of the Reach',
    slot: 'thruster',
    oneOfOne: false,
    sectorId: 'reach',
    minLevel: 50,
    fixedPerks: Object.freeze(['phase_thrusters', 'drift_stabilizer']),
    desc: 'Silent derelict interceptor drive from Shattered Reach.',
  }),
  starbreaker_flak: Object.freeze({
    id: 'starbreaker_flak',
    name: 'Starbreaker Flak',
    slot: 'weapon',
    weaponFamily: 'flak',
    oneOfOne: false,
    sectorId: 'drift',
    minLevel: 50,
    fixedPerks: Object.freeze(['tight_choke', 'armor_shred']),
    desc: 'Close-quarters heavy scattergun recovered from Drift raiders.',
  }),
  tempest_arc_coil: Object.freeze({
    id: 'tempest_arc_coil',
    name: 'Tempest Arc Coil',
    slot: 'weapon',
    weaponFamily: 'arc',
    oneOfOne: false,
    sectorId: 'foundry',
    minLevel: 50,
    fixedPerks: Object.freeze(['chain_surge', 'thermal_vent']),
    desc: 'Overcharged lightning emitter forged in The Foundry.',
  }),
  lifebinder_emitter: Object.freeze({
    id: 'lifebinder_emitter',
    name: 'Lifebinder Emitter',
    slot: 'weapon',
    weaponFamily: 'medbeam',
    oneOfOne: false,
    sectorId: 'haven',
    minLevel: 50,
    archetype: 'medic',
    fixedPerks: Object.freeze(['nanite_overdrive', 'triage_capacitor']),
    desc: 'Sanctuary-tuned nanite repair emitter revered by Haven field medics.',
  }),
});

const WEAPON_FAMILIES = Object.freeze([
  'kinetic',
  'rocket',
  'laser',
  'mag',
  'flak',
  'plasma',
  'arc',
  'gatling',
  'medbeam',
]);

const SLOT_NOUNS = Object.freeze({
  weapon: Object.freeze([
    'Autocannon',
    'Rocket Pod',
    'Pulse Laser',
    'Mag Driver',
    'Scatter Flak',
    'Plasma Mortar',
    'Arc Emitter',
    'Rotary Gatling',
    'Nanite Repair Beam',
  ]),
  shield: Object.freeze(['Aegis Matrix', 'Flux Barrier', 'Deflector Array', 'Prism Ward']),
  thruster: Object.freeze(['Ion Drive', 'Vector Thruster', 'Slipstream Core', 'Afterburn Rig']),
  utility: Object.freeze(['Astro Scanner', 'Resonance Pod', 'Nebula Winch', 'Salvage Array']),
});

const RARITY_PREFIXES = Object.freeze({
  common: 'Standard',
  uncommon: 'Tuned',
  rare: 'Precision',
  exotic: 'Prototype',
  ascended: 'Ascended',
  unique: 'Unique',
});

// Base rarity weights by sector tier.
const SECTOR_WEIGHTS = Object.freeze({
  hub: Object.freeze({ common: 65, uncommon: 25, rare: 8, exotic: 2, ascended: 0, unique: 0 }),
  haven: Object.freeze({ common: 62, uncommon: 28, rare: 8, exotic: 2, ascended: 0, unique: 0 }),
  abyss: Object.freeze({ common: 38, uncommon: 34, rare: 18, exotic: 7, ascended: 2, unique: 1 }),
  drift: Object.freeze({ common: 28, uncommon: 34, rare: 24, exotic: 10, ascended: 3, unique: 1 }),
  foundry: Object.freeze({ common: 16, uncommon: 28, rare: 30, exotic: 17, ascended: 7, unique: 2 }),
  reach: Object.freeze({ common: 10, uncommon: 20, rare: 30, exotic: 24, ascended: 12, unique: 4 }),
  rim: Object.freeze({ common: 6, uncommon: 14, rare: 26, exotic: 28, ascended: 18, unique: 8 }),
});

// Multipliers applied per drop source to shift higher-rarity chances.
const SOURCE_MULTS = Object.freeze({
  npc: Object.freeze({ common: 1.0, uncommon: 1.0, rare: 1.0, exotic: 1.0, ascended: 1.0, unique: 0.6 }),
  salvage: Object.freeze({ common: 0.9, uncommon: 1.05, rare: 1.15, exotic: 1.15, ascended: 1.0, unique: 0.8 }),
  event_silver: Object.freeze({ common: 0.6, uncommon: 0.9, rare: 1.25, exotic: 1.4, ascended: 1.3, unique: 1.1 }),
  event_gold: Object.freeze({ common: 0.0, uncommon: 0.5, rare: 1.3, exotic: 1.9, ascended: 2.1, unique: 2.2 }),
  fishing_rare: Object.freeze({ common: 0.3, uncommon: 0.7, rare: 1.3, exotic: 1.6, ascended: 1.8, unique: 2.0 }),
  boss: Object.freeze({ common: 0.0, uncommon: 0.55, rare: 1.35, exotic: 2.2, ascended: 2.5, unique: 3.0 }),
});

// Bounded PvE modifier ceilings.
const MODIFIER_CAPS = Object.freeze({
  weaponDmgMult: 1.75,
  rofMult: 1.4,
  shieldCapMult: 1.75,
  hullCapMult: 1.75,
  shieldRegenMult: 1.75,
  speedMult: 1.45,
  boostEffMult: 1.7,
  miningYieldMult: 1.75,
  fishingLuckMult: 1.85,
  heatVentMult: 1.65,
  healMult: 2.0,
});

function rollItemStats(rarity, archetypeId, rng) {
  const budget = RARITY_STAT_BUDGET[rarity] || RARITY_STAT_BUDGET.common;
  const arch = STAT_ARCHETYPES[archetypeId] || STAT_ARCHETYPES.balanced;
  const stats = { atk: 0, def: 0, dex: 0, agi: 0, mnd: 0 };

  const raw = {};
  let sum = 0;
  for (const k of STAT_KEYS) {
    const w = arch.weights[k] || 0.2;
    const exact = budget * w;
    const base = Math.floor(exact);
    stats[k] = base;
    raw[k] = exact - base + nextRand(rng) * 0.05;
    sum += base;
  }

  let rem = budget - sum;
  const order = STAT_KEYS.slice().sort((a, b) => raw[b] - raw[a]);
  let idx = 0;
  while (rem > 0) {
    const key = order[idx % order.length];
    stats[key] += 1;
    rem -= 1;
    idx += 1;
  }

  return stats;
}

function detectBuildArchetype(totalStats) {
  const total = STAT_KEYS.reduce((acc, k) => acc + (Number(totalStats[k]) || 0), 0);
  if (total <= 0) return 'Hybrid';

  let bestKey = STAT_KEYS[0];
  let bestVal = -1;
  let secondVal = -1;
  for (const k of STAT_KEYS) {
    const v = Number(totalStats[k]) || 0;
    if (v > bestVal) {
      secondVal = bestVal;
      bestVal = v;
      bestKey = k;
    } else if (v > secondVal) {
      secondVal = v;
    }
  }

  if (bestVal / total < 0.28 || bestVal === secondVal) {
    return 'Hybrid';
  }

  const map = {
    atk: 'Striker',
    def: 'Tank',
    dex: 'Sharpshooter',
    agi: 'Speedster',
    mnd: 'Healer',
  };
  return map[bestKey] || 'Hybrid';
}

let idCounter = 0;

function makeItemId() {
  idCounter = (idCounter + 1) % 1000000;
  const rand = crypto.randomBytes(3).toString('hex');
  return `gear_${Date.now().toString(36)}_${idCounter.toString(36)}_${rand}`;
}

function clamp01(v) {
  const n = Number(v);
  if (!Number.isFinite(n)) return 0;
  if (n < 0) return 0;
  if (n >= 1) return 0.999999999;
  return n;
}

function nextRand(rng) {
  return clamp01(typeof rng === 'function' ? rng() : Math.random());
}

function round1(n) {
  return Math.round(n * 10) / 10;
}

function round4(n) {
  return Math.round(n * 10000) / 10000;
}

function ensureRelicsTable(walDb) {
  if (!walDb || typeof walDb !== 'object') return false;
  if (walDb.tables && !Object.prototype.hasOwnProperty.call(walDb.tables, 'relics')) {
    walDb.tables.relics = Object.create(null);
    if (Array.isArray(walDb.tableNames) && !walDb.tableNames.includes('relics')) {
      walDb.tableNames.push('relics');
    }
  }
  return typeof walDb.has === 'function' && typeof walDb.set === 'function';
}

function rollPerkValue(perkDef, highRoll, rng) {
  const span = perkDef.maxVal - perkDef.minVal;
  const r = nextRand(rng);
  const raw = highRoll ? perkDef.minVal + span * (0.8 + 0.2 * r) : perkDef.minVal + span * r;
  return round1(Math.min(perkDef.maxVal, Math.max(perkDef.minVal, raw)));
}

function rollPerksForSlot(slot, count, highRoll, rng) {
  if (count <= 0) return [];
  const candidates = PERK_POOL.filter(p => p.slot === slot);
  const pool = candidates.slice();
  const picked = [];

  for (let i = 0; i < count && pool.length > 0; i += 1) {
    const idx = Math.floor(nextRand(rng) * pool.length);
    const perkDef = pool.splice(idx, 1)[0];
    picked.push({
      id: perkDef.id,
      name: perkDef.name,
      statKey: perkDef.statKey,
      value: rollPerkValue(perkDef, highRoll, rng),
      unit: perkDef.unit,
      desc: perkDef.desc,
    });
  }
  return picked;
}

function rollFixedPerks(perkIds, highRoll, rng) {
  const out = [];
  for (const pid of perkIds) {
    const perkDef = PERKS_BY_ID[pid];
    if (!perkDef) continue;
    out.push({
      id: perkDef.id,
      name: perkDef.name,
      statKey: perkDef.statKey,
      value: rollPerkValue(perkDef, highRoll, rng),
      unit: perkDef.unit,
      desc: perkDef.desc,
    });
  }
  return out;
}

function rollRarity(sectorId, source, pilotLevel, luckBonus, rng) {
  const base = SECTOR_WEIGHTS[sectorId] || SECTOR_WEIGHTS.haven;
  const srcMult = SOURCE_MULTS[source] || SOURCE_MULTS.npc;
  const luck = Math.max(0, Number(luckBonus) || 0);
  const lvl = Math.max(1, Math.floor(Number(pilotLevel) || 1));

  // All rarities (Common -> Legendary) can drop at any level range; higher sectors shift odds upward.
  const tierLuckScale = {
    common: Math.max(0.2, 1 - luck * 0.4),
    uncommon: Math.max(0.4, 1 - luck * 0.15),
    rare: 1 + luck * 0.25,
    exotic: 1 + luck * 0.5,
    legendary: 1 + luck * 0.85,
    unique: 1 + luck * 1.0,
  };

  const weights = {};
  let total = 0;
  for (const r of RARITY_ORDER) {
    const mult = Object.prototype.hasOwnProperty.call(srcMult, r)
      ? srcMult[r]
      : r === 'legendary' && Object.prototype.hasOwnProperty.call(srcMult, 'ascended')
        ? srcMult.ascended
        : 1;
    const baseW = base[r] !== undefined ? base[r] : r === 'legendary' ? Math.max(2, base.ascended || 2) : 0;
    const w = Math.max(0, baseW * mult * tierLuckScale[r]);
    weights[r] = w;
    total += w;
  }

  if (total <= 0) return 'common';

  const roll = nextRand(rng) * total;
  let acc = 0;
  for (const r of RARITY_ORDER) {
    acc += weights[r];
    if (roll < acc) return r;
  }
  return 'common';
}

function tryClaimOneOfOneRelic({ walDb, ownerName, sectorId, itemId, now, rng }) {
  if (!ensureRelicsTable(walDb)) return null;

  const oneOfOnes = Object.values(UNIQUES).filter(u => u.oneOfOne);
  const claimFn = db => {
    const unclaimed = oneOfOnes.filter(u => !db.has('relics', u.id));
    if (unclaimed.length === 0) return null;
    const idx = Math.floor(nextRand(rng) * unclaimed.length);
    const chosen = unclaimed[idx];
    db.set('relics', chosen.id, {
      relicId: chosen.id,
      itemId,
      ownerName: ownerName || 'unknown',
      sectorId: sectorId || 'rim',
      claimedAt: now,
    });
    return chosen;
  };

  if (typeof walDb.transaction === 'function') {
    return walDb.transaction(tx => claimFn(tx));
  }
  return claimFn(walDb);
}

const STARTER_WEAPON_DEFS = Object.freeze([
  { family: 'laser', name: 'Standard Pulse Laser' },
  { family: 'kinetic', name: 'Standard Autocannon' },
  { family: 'rocket', name: 'Standard Rocket Pods' },
  { family: 'mag', name: 'Standard Mag Driver' },
  { family: 'flak', name: 'Standard Flak Scattergun' },
  { family: 'plasma', name: 'Standard Plasma Mortar' },
  { family: 'arc', name: 'Standard Arc Discharger' },
  { family: 'gatling', name: 'Standard Gatling Repeater' },
  { family: 'medbeam', name: 'Standard Nanite Repair Beam' },
]);

function makeStarterItem(id, name, slot, weaponFamily = null) {
  return {
    id,
    name,
    slot,
    weaponFamily,
    rarity: 'common',
    color: RARITIES.common.color,
    minLevel: 1,
    powerMult: 1.0,
    archetype: 'balanced',
    stats: { atk: 0, def: 0, dex: 0, agi: 0, mnd: 0 },
    perks: [],
    uniqueId: null,
    oneOfOne: false,
    starter: true,
    hubStandard: true,
    sectorId: 'hub',
    createdAt: 0,
  };
}

/**
 * Ensures `prof.gear` has the standard `{ equipped, inventory }` structure and
 * seeds the standardized Hub/PvP base weapon & module set (all 9 base weapons:
 * active weapon equipped, unequipped weapons stored in the vault/inventory).
 */
function ensureGear(prof) {
  if (!prof || typeof prof !== 'object') {
    throw new TypeError('ensureGear requires a profile object');
  }
  if (!prof.gear || typeof prof.gear !== 'object') {
    prof.gear = {
      equipped: { weapon: null, shield: null, thruster: null, utility: null },
      inventory: [],
    };
  }
  if (!prof.gear.equipped || typeof prof.gear.equipped !== 'object') {
    prof.gear.equipped = { weapon: null, shield: null, thruster: null, utility: null };
  }
  for (const slot of SLOTS) {
    if (!Object.prototype.hasOwnProperty.call(prof.gear.equipped, slot)) {
      prof.gear.equipped[slot] = null;
    }
  }
  if (!Array.isArray(prof.gear.inventory)) {
    prof.gear.inventory = [];
  }

  // Idempotently seed the standardized Hub/PvP baseline set so every pilot has all 9 base weapons
  // Ensure every pilot owns all 9 standardized Lv 1 starter weapons (idempotent backfill even
  // for accounts migrated when fewer starter weapons existed), plus base shield/thruster/utility.
  const hasId = id => {
    for (const s of SLOTS) {
      if (prof.gear.equipped[s] && prof.gear.equipped[s].id === id) return true;
    }
    return prof.gear.inventory.some(it => it && it.id === id);
  };
  const activeWep = (prof.lo && typeof prof.lo.wep === 'string' && prof.lo.wep) || 'laser';
  for (const def of STARTER_WEAPON_DEFS) {
    const id = `starter_wep_${def.family}`;
    if (hasId(id)) continue;
    const item = makeStarterItem(id, def.name, 'weapon', def.family);
    if (!prof.gear.equipped.weapon && def.family === activeWep) {
      prof.gear.equipped.weapon = item;
    } else {
      prof.gear.inventory.push(item);
    }
  }
  if (!prof.gear.starterSeeded) {
    if (!prof.gear.equipped.weapon) {
      const idx = prof.gear.inventory.findIndex(it => it && it.id === 'starter_wep_laser');
      if (idx >= 0) prof.gear.equipped.weapon = prof.gear.inventory.splice(idx, 1)[0];
    }
    const baseModules = [
      ['starter_shd_base', 'Standard Adaptive Matrix', 'shield'],
      ['starter_thr_base', 'Standard Ion Thruster', 'thruster'],
      ['starter_utl_base', 'Standard Utility Bus', 'utility'],
    ];
    for (const [id, name, slot] of baseModules) {
      if (hasId(id)) continue;
      const item = makeStarterItem(id, name, slot, null);
      if (!prof.gear.equipped[slot]) {
        prof.gear.equipped[slot] = item;
      } else {
        prof.gear.inventory.push(item);
      }
    }
    prof.gear.starterSeeded = true;
  }

  return prof.gear;
}

/**
 * Rolls a loot drop respecting sector/source weights, GW2 horizontal stat cap (<= 1.15),
 * Ascended top-20% perk band, and server-wide 1-of-1 relic uniqueness in `walDb`.
 */
function rollDrop({
  sectorId = 'haven',
  source = 'npc',
  pilotLevel = 1,
  luckBonus = 0,
  guaranteedRarity = null,
  forceSlot = null,
  excludeSlot = null,
  walDb = null,
  ownerName = null,
  rng = Math.random,
} = {}) {
  const now = Date.now();
  const itemId = makeItemId();
  let rarity = rollRarity(sectorId, source, pilotLevel, luckBonus, rng);

  // Enforce minimum rarity floor when guaranteedRarity is specified (e.g. World Boss medals, Strikes, Warfront).
  // Normalize 'ascended' -> 'legendary' for ordering so guaranteed Legendary floors are never skipped.
  const normOrderTier = r => (r === 'ascended' ? 'legendary' : r);
  if (typeof guaranteedRarity === 'string' && guaranteedRarity.length > 0) {
    const rawMin = guaranteedRarity.toLowerCase();
    const minIdx = RARITY_ORDER.indexOf(normOrderTier(rawMin));
    const curIdx = RARITY_ORDER.indexOf(normOrderTier(rarity));
    if (minIdx >= 0 && curIdx < minIdx) {
      rarity = rawMin === 'ascended' ? 'legendary' : rawMin;
    }
  }

  let uniqueDef = null;
  let oneOfOne = false;

  if (rarity === 'unique') {
    const sectorUniques = Object.values(UNIQUES).filter(u => !u.oneOfOne && u.sectorId === sectorId);
    const wantsRelic = walDb && (sectorUniques.length === 0 || nextRand(rng) >= 0.65);

    if (wantsRelic) {
      const claimed = tryClaimOneOfOneRelic({
        walDb,
        ownerName,
        sectorId,
        itemId,
        now,
        rng,
      });
      if (claimed) {
        uniqueDef = claimed;
        oneOfOne = true;
      }
    }

    if (!uniqueDef && sectorUniques.length > 0) {
      const idx = Math.floor(nextRand(rng) * sectorUniques.length);
      uniqueDef = sectorUniques[idx];
      oneOfOne = false;
    }

    if (!uniqueDef && walDb && !wantsRelic) {
      const claimed = tryClaimOneOfOneRelic({
        walDb,
        ownerName,
        sectorId,
        itemId,
        now,
        rng,
      });
      if (claimed) {
        uniqueDef = claimed;
        oneOfOne = true;
      }
    }

    // If no unique or unclaimed 1-of-1 relic is available for this drop, downgrade cleanly to Legendary.
    if (!uniqueDef) {
      rarity = 'legendary';
    }
  }

  const SECTOR_MIN_LEVEL = { haven: 1, quarry: 1, abyss: 10, drift: 20, foundry: 30, reach: 40, rim: 50 };
  const rarityInfo = RARITIES[rarity] || RARITIES.common;
  let slot;
  let name;
  let minLevel;
  let perks;
  let weaponFamily = null;
  let archetype;

  if (uniqueDef && (!excludeSlot || uniqueDef.slot !== excludeSlot)) {
    slot = uniqueDef.slot;
    name = uniqueDef.name;
    minLevel = SECTOR_MIN_LEVEL[uniqueDef.sectorId] || 1;
    perks = rollFixedPerks(uniqueDef.fixedPerks, true, rng);
    weaponFamily = uniqueDef.weaponFamily || (slot === 'weapon' ? 'laser' : null);
    archetype = uniqueDef.archetype || ARCHETYPE_IDS[Math.floor(nextRand(rng) * ARCHETYPE_IDS.length)];
  } else {
    if (forceSlot && SLOTS.includes(forceSlot)) {
      slot = forceSlot;
    } else if (excludeSlot && SLOTS.includes(excludeSlot)) {
      const allowed = SLOTS.filter(s => s !== excludeSlot);
      slot = allowed[Math.floor(nextRand(rng) * allowed.length)];
    } else {
      // Weighted slot roll: weapons drop noticeably more often (42%) while preserving all 4 slots.
      const sr = nextRand(rng);
      slot = sr < 0.42 ? 'weapon' : sr < 0.61 ? 'shield' : sr < 0.80 ? 'thruster' : 'utility';
    }
    const nouns = SLOT_NOUNS[slot];
    const nounIdx = Math.floor(nextRand(rng) * nouns.length);
    const noun = nouns[nounIdx];
    if (slot === 'weapon') {
      weaponFamily = WEAPON_FAMILIES[nounIdx] || 'laser';
    }
    const prefix = RARITY_PREFIXES[rarity] || (rarity === 'legendary' ? 'Legendary' : 'Standard');
    name = `${prefix} ${noun}`;
    minLevel = SECTOR_MIN_LEVEL[sectorId] || 1;
    perks = rollPerksForSlot(slot, rarityInfo.perks, rarityInfo.highRoll, rng);
    archetype = ARCHETYPE_IDS[Math.floor(nextRand(rng) * ARCHETYPE_IDS.length)];
  }

  const stats = rollItemStats(rarity, archetype, rng);

  return {
    id: itemId,
    name,
    slot,
    weaponFamily,
    rarity,
    color: rarityInfo.color,
    minLevel,
    powerMult: rarityInfo.statMult,
    archetype,
    stats,
    perks,
    uniqueId: uniqueDef ? uniqueDef.id : null,
    oneOfOne,
    sectorId,
    createdAt: now,
  };
}

// New bonus rolls from fully Dockbot-supplied recipes carry this server limit
// through equip, transfer and reload. Existing gear and ordinary drops are unchanged.
function salvageValue(item) {
  const normal = (RARITIES[item.rarity] || RARITIES.common).salvageCredits;
  return Number.isSafeInteger(item.salvageLimit) && item.salvageLimit >= 0
    ? Math.min(normal, item.salvageLimit)
    : normal;
}

/**
 * Adds an item to `prof.gear.inventory`, or auto-salvages it for credits if bag is full (40).
 */
function addLootToProfile(prof, item) {
  const gear = ensureGear(prof);
  if (!item || typeof item !== 'object') {
    return { added: false, autoSalvaged: false, credits: 0, item: null, gear };
  }

  if (gear.inventory.length >= BAG_CAP) {
    const credits = salvageValue(item);
    prof.credits = (Number(prof.credits) || 0) + credits;
    return {
      added: false,
      autoSalvaged: true,
      credits,
      item,
      gear,
    };
  }

  gear.inventory.push(item);
  return {
    added: true,
    autoSalvaged: false,
    credits: 0,
    item,
    gear,
  };
}

/**
 * Equips an item from `prof.gear.inventory`, validating ownership & `pilotLevel >= item.minLevel`.
 * Swaps with any currently equipped item in the same slot.
 */
function equipGear(prof, itemId) {
  const gear = ensureGear(prof);
  ensureProgression(prof);

  const idx = gear.inventory.findIndex(it => it && it.id === itemId);
  if (idx === -1) {
    return { ok: false, error: 'Item not found in inventory', gear };
  }

  const item = gear.inventory[idx];
  if (!SLOTS.includes(item.slot)) {
    return { ok: false, error: `Invalid gear slot: ${String(item.slot)}`, gear };
  }

  const requiredLevel = Number(item.minLevel) || 1;
  if (prof.pilotLevel < requiredLevel) {
    return {
      ok: false,
      error: `Requires Pilot Level ${requiredLevel} (current: ${prof.pilotLevel})`,
      gear,
    };
  }

  gear.inventory.splice(idx, 1);
  const previous = gear.equipped[item.slot];
  if (previous) {
    gear.inventory.push(previous);
  }
  gear.equipped[item.slot] = item;

  return { ok: true, error: null, gear };
}

/**
 * Unequips the item in `slot` and returns it to `prof.gear.inventory`.
 */
function unequipSlot(prof, slot) {
  const gear = ensureGear(prof);
  if (!SLOTS.includes(slot)) {
    return { ok: false, error: `Invalid gear slot: ${String(slot)}`, gear };
  }

  const current = gear.equipped[slot];
  if (!current) {
    return { ok: false, error: `Slot ${slot} is empty`, gear };
  }

  if (gear.inventory.length >= BAG_CAP) {
    return { ok: false, error: 'Inventory is full', gear };
  }

  gear.equipped[slot] = null;
  gear.inventory.push(current);
  return { ok: true, error: null, gear };
}

/**
 * Salvages an unequipped item from `prof.gear.inventory` for credits (+1 Nova Token for Exotic+).
 */
function salvageGear(prof, itemId) {
  const gear = ensureGear(prof);

  for (const slot of SLOTS) {
    const eq = gear.equipped[slot];
    if (eq && eq.id === itemId) {
      return {
        ok: false,
        error: 'Cannot salvage equipped gear',
        credits: 0,
        novaTokens: 0,
        gear,
      };
    }
  }

  const idx = gear.inventory.findIndex(it => it && it.id === itemId);
  if (idx === -1) {
    return {
      ok: false,
      error: 'Item not found in inventory',
      credits: 0,
      novaTokens: 0,
      gear,
    };
  }

  if (gear.inventory[idx].starter || gear.inventory[idx].hubStandard) {
    return {
      ok: false,
      error: 'Standardized Hub/PvP base gear cannot be salvaged',
      credits: 0,
      novaTokens: 0,
      gear,
    };
  }

  const [item] = gear.inventory.splice(idx, 1);
  const credits = salvageValue(item);
  const novaTokens = item.salvageLimit === undefined && ['exotic', 'ascended', 'unique'].includes(item.rarity) ? 1 : 0;

  prof.credits = (Number(prof.credits) || 0) + credits;
  if (novaTokens > 0) {
    prof.novaTokens = (Number(prof.novaTokens) || 0) + novaTokens;
  }

  return {
    ok: true,
    error: null,
    credits,
    novaTokens,
    gear,
  };
}

/**
 * Rolls a crafted weapon, module, or tool with a random rarity from Common to Legendary,
 * weighted by the pilot's Engineering skill level (higher Engineering => higher Rare/Exotic/Legendary odds).
 */
function rollCraftedGear({
  craftId,
  name,
  slot = 'weapon',
  weaponFamily = null,
  toolFamily = null,
  tier = 1,
  engineeringLevel = 1,
  rng = Math.random,
} = {}) {
  const craftRarities = craftRarityWeights(engineeringLevel);
  let roll = nextRand(rng) * 100;
  let rarity = 'common';
  for (const [r, w] of craftRarities) {
    roll -= w;
    if (roll <= 0) {
      rarity = r;
      break;
    }
  }
  const rarityInfo = RARITIES[rarity] || RARITIES.common;
  const isScoop = toolFamily === 'scoop' || String(craftId || '').startsWith('scoop');
  const scoopArchetypes = ['sharpshooter', 'speedster', 'balanced'];
  const archetype = isScoop
    ? scoopArchetypes[Math.floor(nextRand(rng) * scoopArchetypes.length)]
    : ARCHETYPE_IDS[Math.floor(nextRand(rng) * ARCHETYPE_IDS.length)];
  const perks = rollPerksForSlot(slot, rarityInfo.perks, rarityInfo.highRoll, rng);
  const stats = rollItemStats(rarity, archetype, rng);
  const cleanTier = Math.max(1, Number(tier) || 1);
  const minLevel = Math.max(1, (cleanTier - 1) * 10 + 1);
  const item = {
    id: makeItemId(),
    name: `${rarityInfo.name} ${name || craftId || 'Module'}`,
    slot,
    weaponFamily,
    toolFamily: toolFamily || null,
    tier: cleanTier,
    rarity,
    color: rarityInfo.color,
    minLevel,
    powerMult: rarityInfo.statMult,
    archetype,
    stats,
    perks,
    uniqueId: null,
    oneOfOne: false,
    craftId: craftId || null,
    craftedFrom: craftId || null,
    engineeringLevel: Math.max(1, Math.min(60, Math.floor(Number(engineeringLevel) || 1))),
    sectorId: 'hub',
    createdAt: Date.now(),
  };
  if (isScoop) {
    item.scoopTier = cleanTier;
    item.scoopYieldBonus = Math.round(((RARITY_SCOOP_MULT[rarity] || 1) - 1) * 100);
    item.scoopSpeedBonus = Math.round((1 - (RARITY_SCOOP_CD_MULT[rarity] || 1)) * 100);
  }
  return item;
}

/**
 * Aggregates equipped items + allocated pilot level stat points into bounded PvE ship modifiers.
 */
function computeGearModifiers(prof) {
  const gear = ensureGear(prof);
  const eq = gear.equipped;

  const totalStats = { atk: 0, def: 0, dex: 0, agi: 0, mnd: 0 };
  for (const slot of SLOTS) {
    const item = eq[slot];
    if (!item || !item.stats || typeof item.stats !== 'object') continue;
    for (const k of STAT_KEYS) {
      totalStats[k] += Math.max(0, Number(item.stats[k]) || 0);
    }
  }
  // Fold pilot level stat allocations (STR->atk, DEX, DEF, AGI, MND) into totalStats.
  const ps = prof && prof.pilotStats && typeof prof.pilotStats === 'object' ? prof.pilotStats : null;
  if (ps) {
    totalStats.atk += Math.max(0, Math.floor(Number(ps.str) || 0));
    totalStats.def += Math.max(0, Math.floor(Number(ps.def) || 0));
    totalStats.dex += Math.max(0, Math.floor(Number(ps.dex) || 0));
    totalStats.agi += Math.max(0, Math.floor(Number(ps.agi) || 0));
    totalStats.mnd += Math.max(0, Math.floor(Number(ps.mnd) || 0));
  }
  const buildArchetype = detectBuildArchetype(totalStats);

  const mods = {
    weaponDmgMult: (eq.weapon ? Math.min(1.25, Number(eq.weapon.powerMult) || 1.0) : 1.0) + totalStats.atk * 0.0035,
    rofMult: 1.0 + totalStats.dex * 0.004,
    shieldCapMult: (eq.shield ? Math.min(1.25, Number(eq.shield.powerMult) || 1.0) : 1.0) + totalStats.def * 0.004,
    hullCapMult: 1.0 + totalStats.def * 0.004,
    shieldRegenMult: 1.0 + totalStats.mnd * 0.004,
    speedMult:
      (eq.thruster ? 1.0 + (Math.min(1.25, Number(eq.thruster.powerMult) || 1.0) - 1.0) * 0.6 : 1.0) +
      totalStats.agi * 0.0025,
    boostEffMult: (eq.thruster ? Math.min(1.25, Number(eq.thruster.powerMult) || 1.0) : 1.0) + totalStats.agi * 0.0035,
    miningYieldMult: (eq.utility ? Math.min(1.25, Number(eq.utility.powerMult) || 1.0) : 1.0) + totalStats.dex * 0.002,
    fishingLuckMult: (eq.utility ? Math.min(1.25, Number(eq.utility.powerMult) || 1.0) : 1.0) + totalStats.dex * 0.002,
    heatVentMult: 1.0 + totalStats.dex * 0.0035,
    healMult: 1.0 + totalStats.mnd * 0.007,
  };

  const activePerks = [];

  for (const slot of SLOTS) {
    const item = eq[slot];
    if (!item || !Array.isArray(item.perks)) continue;
    for (const perk of item.perks) {
      if (!perk || typeof perk !== 'object') continue;
      const perkDef = PERKS_BY_ID[perk.id];
      const statKey = perk.statKey || (perkDef && perkDef.statKey);
      const val = Number(perk.value) || 0;
      if (statKey && Object.prototype.hasOwnProperty.call(mods, statKey) && val > 0) {
        mods[statKey] += val / 100;
      }
      activePerks.push({
        id: perk.id,
        name: perk.name,
        slot,
        statKey: statKey || null,
        value: val,
        unit: perk.unit || '%',
        itemId: item.id,
      });
    }
  }

  for (const key of Object.keys(MODIFIER_CAPS)) {
    mods[key] = round4(Math.min(MODIFIER_CAPS[key], Math.max(1.0, mods[key])));
  }

  return {
    ...mods,
    stats: { ...totalStats, str: totalStats.atk },
    buildArchetype,
    activePerks,
  };
}

/**
 * Returns a UI/protocol-friendly gear snapshot for `prof`.
 */
function gearSnapshot(prof) {
  const gear = ensureGear(prof);
  const modifiers = computeGearModifiers(prof);
  return {
    equipped: gear.equipped,
    inventory: gear.inventory,
    modifiers,
    stats: modifiers.stats,
    buildArchetype: modifiers.buildArchetype,
    bagCap: BAG_CAP,
  };
}

module.exports = {
  RARITIES,
  RARITY_ORDER,
  RARITY_RANK,
  RARITY_SCOOP_MULT,
  RARITY_SCOOP_CD_MULT,
  SLOTS,
  STAT_KEYS,
  STAT_ARCHETYPES,
  RARITY_STAT_BUDGET,
  WEAPON_FAMILIES,
  SLOT_NOUNS,
  PERK_POOL,
  UNIQUES,
  ensureGear,
  craftRarityWeights,
  rollDrop,
  rollCraftedGear,
  addLootToProfile,
  equipGear,
  unequipSlot,
  salvageGear,
  computeGearModifiers,
  gearSnapshot,
};
