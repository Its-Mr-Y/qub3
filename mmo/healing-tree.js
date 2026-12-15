'use strict';

/**
 * QUB3 — Dedicated Healing Mastery Tree
 * Pure CommonJS, zero external dependencies.
 *
 * 6 talents across 2 branches (Field Medic & Support Tactician).
 * Pilots earn 1 talent point at Lv 1, and +1 point every 3 Healing Mastery levels.
 */

const MAX_HEALING_LEVEL = 30;

const HEALING_TALENTS = Object.freeze([
  // Field Medic Branch
  Object.freeze({
    id: 'nanite_surge',
    name: 'Nanite Surge',
    branch: 'field_medic',
    branchName: 'Field Medic',
    reqLevel: 1,
    desc: '+15% Repair Beam healing output',
  }),
  Object.freeze({
    id: 'triage_shielding',
    name: 'Triage Shielding',
    branch: 'field_medic',
    branchName: 'Field Medic',
    reqLevel: 4,
    desc: '+20% bonus healing to allies below 50% HP',
  }),
  Object.freeze({
    id: 'emergency_overheal',
    name: 'Emergency Overheal',
    branch: 'field_medic',
    branchName: 'Field Medic',
    reqLevel: 8,
    desc: 'Excess hull healing overflows into ally Shields up to 100%',
  }),

  // Support Tactician Branch
  Object.freeze({
    id: 'combat_mend',
    name: 'Combat Mend',
    branch: 'support_tactician',
    branchName: 'Support Tactician',
    reqLevel: 1,
    desc: 'Healing allies restores 25% of healed amount to your own shields',
  }),
  Object.freeze({
    id: 'aegis_link',
    name: 'Aegis Link',
    branch: 'support_tactician',
    branchName: 'Support Tactician',
    reqLevel: 4,
    desc: '+12% beam range & -15% Repair Beam heat',
  }),
  Object.freeze({
    id: 'revival_pulse',
    name: 'Revival Pulse',
    branch: 'support_tactician',
    branchName: 'Support Tactician',
    reqLevel: 8,
    desc: 'Burst-heals nearby allies within 240m for +10% of every Repair Beam tick',
  }),
]);

const HEALING_TALENTS_BY_ID = Object.freeze(
  HEALING_TALENTS.reduce((acc, t) => {
    acc[t.id] = t;
    return acc;
  }, Object.create(null)),
);

function xpForHealingLevel(level) {
  const lvl = Math.floor(Number(level) || 1);
  if (lvl <= 1) return 0;
  const clamped = Math.min(MAX_HEALING_LEVEL, lvl);
  const n = clamped - 1;
  return Math.round(120 * n + 35 * n * n);
}

function healingLevelForXp(xp) {
  const val = Math.max(0, Math.floor(Number(xp) || 0));
  let lvl = 1;
  while (lvl < MAX_HEALING_LEVEL && val >= xpForHealingLevel(lvl + 1)) {
    lvl += 1;
  }
  return lvl;
}

function talentPointsForLevel(level) {
  const lvl = Math.max(1, Math.min(MAX_HEALING_LEVEL, Math.floor(Number(level) || 1)));
  return 1 + Math.floor((lvl - 1) / 3);
}

function ensureHealing(prof) {
  if (!prof || typeof prof !== 'object') {
    throw new TypeError('ensureHealing requires a profile object');
  }
  if (!prof.healing || typeof prof.healing !== 'object') {
    prof.healing = { xp: 0, level: 1, talents: [] };
  }
  const xp = Math.max(0, Math.floor(Number(prof.healing.xp) || 0));
  prof.healing.xp = xp;
  prof.healing.level = healingLevelForXp(xp);

  const rawTalents = Array.isArray(prof.healing.talents) ? prof.healing.talents : [];
  const valid = [];
  const seen = new Set();
  for (const tid of rawTalents) {
    if (typeof tid === 'string' && HEALING_TALENTS_BY_ID[tid] && !seen.has(tid)) {
      seen.add(tid);
      valid.push(tid);
    }
  }
  prof.healing.talents = valid;
  return prof.healing;
}

function computeHealingModifiers(prof) {
  const h = ensureHealing(prof);
  const unlocked = new Set(h.talents);
  return {
    healOutputMult: unlocked.has('nanite_surge') ? 1.15 : 1.0,
    triageMult: unlocked.has('triage_shielding') ? 1.2 : 1.0,
    emergencyOverheal: unlocked.has('emergency_overheal'),
    combatMendRatio: unlocked.has('combat_mend') ? 0.25 : 0,
    beamRangeMult: unlocked.has('aegis_link') ? 1.12 : 1.0,
    beamHeatMult: unlocked.has('aegis_link') ? 0.85 : 1.0,
    revivalPulseRatio: unlocked.has('revival_pulse') ? 0.1 : 0,
    revivalPulseRadius: unlocked.has('revival_pulse') ? 240 : 0,
  };
}

function healingSnapshot(prof) {
  const h = ensureHealing(prof);
  const curFloor = xpForHealingLevel(h.level);
  const nextFloor = h.level >= MAX_HEALING_LEVEL ? curFloor : xpForHealingLevel(h.level + 1);
  const xpIntoLevel = h.level >= MAX_HEALING_LEVEL ? 0 : Math.max(0, h.xp - curFloor);
  const xpForNext = h.level >= MAX_HEALING_LEVEL ? 0 : Math.max(0, nextFloor - curFloor);
  const pct =
    h.level >= MAX_HEALING_LEVEL
      ? 1
      : xpForNext > 0
        ? Math.min(1, Math.max(0, Math.round((xpIntoLevel / xpForNext) * 10000) / 10000))
        : 0;

  const totalPoints = talentPointsForLevel(h.level);
  const spentPoints = h.talents.length;
  const availablePoints = Math.max(0, totalPoints - spentPoints);
  const unlockedSet = new Set(h.talents);

  return {
    level: h.level,
    maxLevel: MAX_HEALING_LEVEL,
    xp: h.xp,
    xpIntoLevel,
    xpForNext,
    pct,
    totalPoints,
    spentPoints,
    availablePoints,
    unlockedTalents: h.talents.slice(),
    talents: HEALING_TALENTS.map(t => ({
      ...t,
      unlocked: unlockedSet.has(t.id),
      canUnlock: !unlockedSet.has(t.id) && h.level >= t.reqLevel && availablePoints > 0,
    })),
    modifiers: computeHealingModifiers(prof),
  };
}

function grantHealingXp(prof, amount) {
  const h = ensureHealing(prof);
  const gained = Math.max(0, Math.floor(Number(amount) || 0));
  const oldLevel = h.level;
  h.xp += gained;
  h.level = healingLevelForXp(h.xp);
  const newLevel = h.level;
  return {
    gained,
    oldLevel,
    newLevel,
    leveledUp: newLevel > oldLevel,
    snapshot: healingSnapshot(prof),
  };
}

function unlockTalent(prof, talentId) {
  const h = ensureHealing(prof);
  const talent = typeof talentId === 'string' ? HEALING_TALENTS_BY_ID[talentId] : null;
  if (!talent) {
    return {
      ok: false,
      error: `Unknown healing talent: ${String(talentId)}`,
      talent: null,
      snapshot: healingSnapshot(prof),
    };
  }
  if (h.talents.includes(talent.id)) {
    return { ok: false, error: `${talent.name} is already unlocked`, talent, snapshot: healingSnapshot(prof) };
  }
  if (h.level < talent.reqLevel) {
    return {
      ok: false,
      error: `Requires Healing Mastery Level ${talent.reqLevel} (current: ${h.level})`,
      talent,
      snapshot: healingSnapshot(prof),
    };
  }
  const totalPoints = talentPointsForLevel(h.level);
  const availablePoints = totalPoints - h.talents.length;
  if (availablePoints <= 0) {
    return {
      ok: false,
      error: 'No Healing Mastery talent points available',
      talent,
      snapshot: healingSnapshot(prof),
    };
  }
  h.talents.push(talent.id);
  return {
    ok: true,
    error: null,
    talent,
    snapshot: healingSnapshot(prof),
  };
}

module.exports = {
  MAX_HEALING_LEVEL,
  HEALING_TALENTS,
  HEALING_TALENTS_BY_ID,
  xpForHealingLevel,
  healingLevelForXp,
  talentPointsForLevel,
  ensureHealing,
  grantHealingXp,
  unlockTalent,
  computeHealingModifiers,
  healingSnapshot,
};
