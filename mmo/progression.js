'use strict';

/**
 * QUB3 Phase 1 — Pilot Progression Engine (Levels 1–60)
 * Pure CommonJS, zero external dependencies.
 *
 * Smooth GW2-style XP curve: early levels (1–10) are brisk (~300–1200 XP per level)
 * and higher levels scale smoothly up to MAX_LEVEL (60) without an exponential wall.
 */

const MAX_LEVEL = 60;
const STAT_POINTS_PER_LEVEL = 2;
const STAT_RESET_COST = 500;
const ALLOC_STAT_KEYS = Object.freeze(['str', 'dex', 'def', 'agi', 'mnd']);

const SECTOR_LEVELS = Object.freeze({
  hub: Object.freeze({ min: 1, max: 60, band: 'All Levels' }),
  quarry: Object.freeze({ min: 1, max: 60, band: 'Peaceful Mining (T1–T3)' }),
  haven: Object.freeze({ min: 1, max: 10, band: 'Lv 1–10' }),
  abyss: Object.freeze({ min: 10, max: 20, band: 'Lv 10–20' }),
  drift: Object.freeze({ min: 20, max: 30, band: 'Lv 20–30' }),
  foundry: Object.freeze({ min: 30, max: 40, band: 'Lv 30–40' }),
  reach: Object.freeze({ min: 40, max: 50, band: 'Lv 40–50' }),
  rim: Object.freeze({ min: 50, max: 60, band: 'Lv 50–60' }),
});

const TIER_MIN_LEVEL = Object.freeze({
  common: 1,
  uncommon: 10,
  rare: 20,
  exotic: 35,
  ascended: 50,
  unique: 50,
});

const TIER_ORDER = Object.freeze(['common', 'uncommon', 'rare', 'exotic', 'ascended', 'unique']);

const PROGRESSION_GATES = Object.freeze([
  Object.freeze({
    level: 10,
    tiers: Object.freeze(['uncommon']),
    sectors: Object.freeze(['abyss']),
    label: 'Uncommon Gear & Velvet Abyss',
  }),
  Object.freeze({
    level: 20,
    tiers: Object.freeze(['rare']),
    sectors: Object.freeze(['drift']),
    label: 'Rare Gear & The Drift',
  }),
  Object.freeze({ level: 30, tiers: Object.freeze([]), sectors: Object.freeze(['foundry']), label: 'The Foundry' }),
  Object.freeze({ level: 35, tiers: Object.freeze(['exotic']), sectors: Object.freeze([]), label: 'Exotic Gear' }),
  Object.freeze({ level: 40, tiers: Object.freeze([]), sectors: Object.freeze(['reach']), label: 'Shattered Reach' }),
  Object.freeze({
    level: 50,
    tiers: Object.freeze(['ascended', 'unique']),
    sectors: Object.freeze(['rim']),
    label: 'Ascended & Unique Gear, Black Rim',
  }),
  Object.freeze({ level: 60, tiers: Object.freeze([]), sectors: Object.freeze([]), label: 'Max Pilot Level' }),
]);

/**
 * XP delta required to advance from `level` to `level + 1` (1 <= level < MAX_LEVEL).
 * Early levels (1–20) receive a smooth playtest pacing boost (~25–30% faster early
 * level-ups: Lv 1->2 = 211 XP, Lv 9->10 = 969 XP) and smoothly rejoin the standard
 * curve by Lv 21, scaling up to ~25,532 XP at 59->60 without changing MAX_LEVEL.
 */
function xpDeltaForLevel(level) {
  const base = 250 + 45 * level + 6.5 * level * level;
  if (level <= 20) {
    const earlyMult = 0.7 + 0.015 * (level - 1); // 0.70 at Lv 1 -> 0.985 at Lv 20
    return Math.round(base * earlyMult);
  }
  return Math.round(base);
}

// Precomputed cumulative XP table indexed by level (1..MAX_LEVEL).
const XP_TABLE = (() => {
  const table = new Array(MAX_LEVEL + 1);
  table[0] = 0;
  table[1] = 0;
  for (let lvl = 2; lvl <= MAX_LEVEL; lvl += 1) {
    table[lvl] = table[lvl - 1] + xpDeltaForLevel(lvl - 1);
  }
  return Object.freeze(table);
})();

/**
 * Cumulative XP required to reach `level` (1..MAX_LEVEL).
 * `xpForLevel(1) === 0`.
 */
function xpForLevel(level) {
  const n = Math.floor(Number(level));
  if (!Number.isFinite(n) || n <= 1) return 0;
  if (n >= MAX_LEVEL) return XP_TABLE[MAX_LEVEL];
  return XP_TABLE[n];
}

/**
 * Pilot level (integer 1..MAX_LEVEL) for a given cumulative XP total.
 */
function levelForXp(totalXp) {
  const xp = Number(totalXp);
  if (!Number.isFinite(xp) || xp <= 0) return 1;
  if (xp >= XP_TABLE[MAX_LEVEL]) return MAX_LEVEL;

  let lo = 1;
  let hi = MAX_LEVEL;
  while (lo < hi) {
    const mid = Math.ceil((lo + hi) / 2);
    if (XP_TABLE[mid] <= xp) {
      lo = mid;
    } else {
      hi = mid - 1;
    }
  }
  return lo;
}

/**
 * Ensures `prof.pilotXp` and `prof.pilotLevel` are initialized and synchronized.
 */
function ensureProgression(prof) {
  if (!prof || typeof prof !== 'object') {
    throw new TypeError('ensureProgression requires a profile object');
  }
  const rawXp = Number(prof.pilotXp);
  prof.pilotXp = Number.isFinite(rawXp) && rawXp > 0 ? Math.floor(rawXp) : 0;
  prof.pilotLevel = levelForXp(prof.pilotXp);
  if (!prof.pilotStats || typeof prof.pilotStats !== 'object') {
    prof.pilotStats = { str: 0, dex: 0, def: 0, agi: 0, mnd: 0 };
  }
  for (const k of ALLOC_STAT_KEYS) {
    const v = Math.floor(Number(prof.pilotStats[k]) || 0);
    prof.pilotStats[k] = v > 0 ? v : 0;
  }
  return prof;
}

function statPointsSummary(prof) {
  ensureProgression(prof);
  const totalStatPoints = prof.pilotLevel * STAT_POINTS_PER_LEVEL;
  let spentStatPoints = 0;
  for (const k of ALLOC_STAT_KEYS) spentStatPoints += prof.pilotStats[k] || 0;
  const unspentStatPoints = Math.max(0, totalStatPoints - spentStatPoints);
  return {
    pilotStats: { ...prof.pilotStats },
    totalStatPoints,
    spentStatPoints,
    unspentStatPoints,
    statResetCost: STAT_RESET_COST,
  };
}

function allocateStatPoint(prof, statKey, amount = 1) {
  ensureProgression(prof);
  const key = statKey === 'atk' ? 'str' : String(statKey || '').toLowerCase();
  if (!ALLOC_STAT_KEYS.includes(key)) {
    return { ok: false, error: `Unknown stat: ${String(statKey)}` };
  }
  const n = Math.max(1, Math.min(20, Math.floor(Number(amount) || 1)));
  const sum = statPointsSummary(prof);
  if (sum.unspentStatPoints < n) {
    return { ok: false, error: 'Not enough unspent stat points.' };
  }
  prof.pilotStats[key] += n;
  return { ok: true, stat: key, amount: n, snapshot: progressionSnapshot(prof) };
}

function resetStatPoints(prof) {
  ensureProgression(prof);
  const sum = statPointsSummary(prof);
  if (sum.spentStatPoints <= 0) {
    return { ok: false, error: 'No stat points allocated to reset.' };
  }
  const cr = Number(prof.credits) || 0;
  if (cr < STAT_RESET_COST) {
    return { ok: false, error: `Stat reset costs ${STAT_RESET_COST} cr (you have ${cr} cr).` };
  }
  prof.credits = cr - STAT_RESET_COST;
  for (const k of ALLOC_STAT_KEYS) prof.pilotStats[k] = 0;
  return { ok: true, cost: STAT_RESET_COST, snapshot: progressionSnapshot(prof) };
}

/**
 * Returns a UI/protocol-friendly progression snapshot for `prof`.
 */
function progressionSnapshot(prof) {
  const target = prof && typeof prof === 'object' ? prof : { pilotXp: 0 };
  ensureProgression(target);

  const level = target.pilotLevel;
  const totalXp = target.pilotXp;
  const curFloor = xpForLevel(level);

  let xpIntoLevel = 0;
  let xpForNext = 0;
  let pct = 1;

  if (level < MAX_LEVEL) {
    const nextFloor = xpForLevel(level + 1);
    xpIntoLevel = totalXp - curFloor;
    xpForNext = nextFloor - curFloor;
    pct = xpForNext > 0 ? Math.min(1, Math.max(0, Math.round((xpIntoLevel / xpForNext) * 10000) / 10000)) : 1;
  } else {
    xpIntoLevel = totalXp - curFloor;
    xpForNext = 0;
    pct = 1;
  }

  const unlockedTiers = TIER_ORDER.filter(tier => level >= TIER_MIN_LEVEL[tier]);
  const gate = PROGRESSION_GATES.find(g => g.level > level) || null;
  const nextGate = gate
    ? {
        level: gate.level,
        label: gate.label,
        tiers: gate.tiers.slice(),
        sectors: gate.sectors.slice(),
      }
    : null;

  const statSum = statPointsSummary(target);
  return {
    level,
    maxLevel: MAX_LEVEL,
    totalXp,
    xpIntoLevel,
    xpForNext,
    pct,
    nextGate,
    unlockedTiers,
    ...statSum,
  };
}

/**
 * Grants Pilot XP to `prof`, updates `pilotLevel`, and returns a level-up result.
 */
function grantPilotXp(prof, amount, source = 'unknown') {
  ensureProgression(prof);
  const raw = Number(amount);
  const gained = Number.isFinite(raw) && raw > 0 ? Math.floor(raw) : 0;
  const oldLevel = prof.pilotLevel;

  prof.pilotXp += gained;
  const newLevel = levelForXp(prof.pilotXp);
  prof.pilotLevel = newLevel;

  return {
    gained,
    source: typeof source === 'string' && source.length > 0 ? source : 'unknown',
    oldLevel,
    newLevel,
    leveledUp: newLevel > oldLevel,
    snapshot: progressionSnapshot(prof),
  };
}

module.exports = {
  MAX_LEVEL,
  STAT_POINTS_PER_LEVEL,
  STAT_RESET_COST,
  ALLOC_STAT_KEYS,
  SECTOR_LEVELS,
  TIER_MIN_LEVEL,
  xpForLevel,
  levelForXp,
  ensureProgression,
  allocateStatPoint,
  resetStatPoints,
  grantPilotXp,
  progressionSnapshot,
};
