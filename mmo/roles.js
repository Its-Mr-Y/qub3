'use strict';

/**
 * QUB3 Update 6 — Co-op Ship Roles, Fleet Synergy & Tier-2 Hulls
 * Pure CommonJS, zero external dependencies (Node.js v20+).
 */

const T2_HULLS = Object.freeze({
  valkyrie_logi: Object.freeze({
    id: 'valkyrie_logi',
    name: 'Valkyrie',
    tier: 2,
    role: 'logistics',
    blurb: 'Dedicated fleet logistics cruiser. Projects long-range shield and hull nanite beams.',
    stats: Object.freeze({
      hp: 1050,
      sh: 820,
      spd: 68,
      turn: 2.05,
      cargo: 110,
      energy: 140,
      r: 4.8,
      size: 1.2,
    }),
    roleBonuses: Object.freeze({
      shieldTransferBonus: 0.35,
      hullRepairBonus: 0.35,
      supportRangeMult: 1.3,
      supportEnergyDiscount: 0.2,
    }),
    recipe: Object.freeze({
      credits: 18500,
      engLevel: 35,
      materials: Object.freeze({
        plate: 60,
        lens: 32,
        circuitry: 24,
        lattice: 4,
        core: 2,
      }),
    }),
  }),

  spectre_recon: Object.freeze({
    id: 'spectre_recon',
    name: 'Spectre',
    tier: 2,
    role: 'recon',
    blurb: 'Electronic warfare hunter. Amplifies fleet focus-fire with enhanced Target Painters.',
    stats: Object.freeze({
      hp: 620,
      sh: 440,
      spd: 96,
      turn: 3.15,
      cargo: 70,
      energy: 125,
      r: 3.2,
      size: 0.86,
    }),
    roleBonuses: Object.freeze({
      targetPainterBonus: 0.25,
      lockSpeedMult: 1.4,
      cloakDurationMult: 1.35,
      signatureMult: 0.7,
    }),
    recipe: Object.freeze({
      credits: 17500,
      engLevel: 35,
      materials: Object.freeze({
        plate: 40,
        lens: 36,
        circuitry: 30,
        lattice: 4,
        core: 2,
      }),
    }),
  }),

  titan_barge: Object.freeze({
    id: 'titan_barge',
    name: 'Titan Barge',
    tier: 2,
    role: 'industrial',
    blurb: 'Heavy fleet industrial flagship. Expands ore holds and broadcasts Fleet Mining Links.',
    stats: Object.freeze({
      hp: 1450,
      sh: 680,
      spd: 52,
      turn: 1.45,
      cargo: 360,
      energy: 130,
      r: 5.6,
      size: 1.4,
    }),
    roleBonuses: Object.freeze({
      miningYieldMult: 1.35,
      fishingYieldMult: 1.25,
      auraRadiusBonus: 80,
      cargoBonus: 0.5,
    }),
    recipe: Object.freeze({
      credits: 16000,
      engLevel: 30,
      materials: Object.freeze({
        plate: 90,
        lens: 24,
        charge: 16,
        lattice: 3,
        core: 1,
      }),
    }),
  }),
});

const SUPPORT_MODULES = Object.freeze({
  shield_transfer: Object.freeze({
    id: 'shield_transfer',
    name: 'Logistics Shield Beam',
    kind: 'beam',
    role: 'logistics',
    targetTeam: 'ally',
    range: 260,
    shieldPerSec: 48,
    energyPerSec: 18,
    blurb: 'Channels shield energy into a friendly hull.',
    recipe: Object.freeze({
      credits: 4200,
      engLevel: 20,
      materials: Object.freeze({ lens: 16, circuitry: 12, qubite: 8 }),
    }),
  }),

  hull_nanite_beam: Object.freeze({
    id: 'hull_nanite_beam',
    name: 'Logistics Hull Repair Beam',
    kind: 'beam',
    role: 'logistics',
    targetTeam: 'ally',
    range: 240,
    hullPerSec: 42,
    energyPerSec: 20,
    blurb: 'Streams repair nanites to restore an allied ship hull.',
    recipe: Object.freeze({
      credits: 4500,
      engLevel: 22,
      materials: Object.freeze({ plate: 20, circuitry: 14, qubite: 8 }),
    }),
  }),

  target_painter: Object.freeze({
    id: 'target_painter',
    name: 'Target Painter',
    kind: 'beam',
    role: 'recon',
    targetTeam: 'enemy',
    range: 340,
    incomingDamageBonus: 0.2,
    duration: 6,
    energyPerSec: 12,
    blurb: 'Paints a hostile target, increasing all incoming damage by +20%.',
    recipe: Object.freeze({
      credits: 3800,
      engLevel: 20,
      materials: Object.freeze({ lens: 18, circuitry: 16, pyrene: 12 }),
    }),
  }),

  fleet_mining_link: Object.freeze({
    id: 'fleet_mining_link',
    name: 'Fleet Mining Link',
    kind: 'aura',
    role: 'industrial',
    targetTeam: 'ally',
    range: 300,
    miningBonus: 0.2,
    fishingBonus: 0.2,
    energyPerSec: 8,
    blurb: 'Broadcasts a +20% mining and fishing yield aura to nearby fleet allies.',
    recipe: Object.freeze({
      credits: 4000,
      engLevel: 18,
      materials: Object.freeze({ plate: 18, lens: 12, circuitry: 10, pyrene: 10 }),
    }),
  }),
});

function getT2Hull(hullId) {
  return typeof hullId === 'string' ? T2_HULLS[hullId] || null : null;
}

function getSupportModule(moduleId) {
  return typeof moduleId === 'string' ? SUPPORT_MODULES[moduleId] || null : null;
}

function shipDistance(a, b) {
  const pa = (a && a.pos) || { x: 0, y: 0, z: 0 };
  const pb = (b && b.pos) || { x: 0, y: 0, z: 0 };
  const dx = (pb.x || 0) - (pa.x || 0);
  const dy = (pb.y || 0) - (pa.y || 0);
  const dz = (pb.z || 0) - (pa.z || 0);
  return Math.hypot(dx, dy, dz);
}

function isShipAlive(ship) {
  if (!ship) return false;
  if (ship.alive === false) return false;
  if (typeof ship.hp === 'number' && ship.hp <= 0) return false;
  return true;
}

function getShipAffiliation(ship) {
  if (!ship) return null;
  if (ship.fleetId != null && ship.fleetId !== '') return `fleet:${ship.fleetId}`;
  if (ship.team != null && ship.team !== '') return `team:${ship.team}`;
  return null;
}

function areAllies(a, b) {
  const affA = getShipAffiliation(a);
  const affB = getShipAffiliation(b);
  return affA !== null && affA === affB;
}

function shipHasModule(ship, moduleId) {
  if (!ship || !Array.isArray(ship.modules)) return false;
  return ship.modules.includes(moduleId);
}

function round4(n) {
  return Math.round(n * 10000) / 10000;
}

/**
 * Pure calculation of active fleet auras for a set of ships.
 * Non-stacking rule: each ship takes the strongest matching aura bonus from nearby fleet allies.
 *
 * @param {Array<object>} ships
 * @param {{ includeSelf?: boolean }} [options]
 * @returns {Record<string, { miningBonus: number, fishingBonus: number, miningMult: number, fishingMult: number, sources: Array<object> }>}
 */
function computeFleetAuras(ships, options = {}) {
  const list = Array.isArray(ships) ? ships : [];
  const includeSelf = Boolean(options.includeSelf);
  const result = {};

  for (const ship of list) {
    if (!ship || ship.id == null) continue;
    result[ship.id] = {
      miningBonus: 0,
      fishingBonus: 0,
      miningMult: 1,
      fishingMult: 1,
      sources: [],
    };
  }

  const linkDef = SUPPORT_MODULES.fleet_mining_link;

  for (const source of list) {
    if (!source || source.id == null || !isShipAlive(source)) continue;
    if (!shipHasModule(source, 'fleet_mining_link')) continue;
    if (source.auraActive === false) continue;

    const hullDef = getT2Hull(source.hull);
    const radiusBonus = (hullDef && hullDef.roleBonuses && hullDef.roleBonuses.auraRadiusBonus) || 0;
    const effectiveRange = linkDef.range + radiusBonus;

    for (const target of list) {
      if (!target || target.id == null || !isShipAlive(target)) continue;
      if (target.id === source.id && !includeSelf) continue;
      if (target.id !== source.id && !areAllies(source, target)) continue;

      const dist = shipDistance(source, target);
      if (dist > effectiveRange) continue;

      const entry = result[target.id];
      if (linkDef.miningBonus > entry.miningBonus) {
        entry.miningBonus = linkDef.miningBonus;
      }
      if (linkDef.fishingBonus > entry.fishingBonus) {
        entry.fishingBonus = linkDef.fishingBonus;
      }
      entry.miningMult = round4(1 + entry.miningBonus);
      entry.fishingMult = round4(1 + entry.fishingBonus);
      entry.sources.push({
        sourceId: source.id,
        moduleId: 'fleet_mining_link',
        distance: Math.round(dist * 100) / 100,
        effectiveRange,
      });
    }
  }

  return result;
}

/**
 * Pure calculation for applying a co-op support beam tick from source to target.
 * Does NOT mutate source or target; returns computed deltas and post-tick values.
 *
 * @param {object} source
 * @param {object} target
 * @param {string} moduleId
 * @param {number} dt Delta time in seconds
 */
function applySupportBeam(source, target, moduleId, dt) {
  const mod = getSupportModule(moduleId);
  if (!mod || mod.kind !== 'beam') {
    return { ok: false, reason: 'invalid_beam_module', moduleId };
  }
  if (typeof dt !== 'number' || !Number.isFinite(dt) || dt <= 0) {
    return { ok: false, reason: 'invalid_dt', moduleId };
  }
  if (!isShipAlive(source)) {
    return { ok: false, reason: 'source_destroyed', moduleId };
  }
  if (!isShipAlive(target)) {
    return { ok: false, reason: 'target_destroyed', moduleId };
  }
  if (source.id != null && target.id != null && source.id === target.id) {
    return { ok: false, reason: 'cannot_self_target', moduleId };
  }

  const allies = areAllies(source, target);
  if (mod.targetTeam === 'ally' && !allies) {
    return { ok: false, reason: 'target_not_ally', moduleId };
  }
  if (mod.targetTeam === 'enemy' && allies) {
    return { ok: false, reason: 'target_is_ally', moduleId };
  }

  const hullDef = getT2Hull(source.hull);
  const bonuses = (hullDef && hullDef.roleBonuses) || {};
  const rangeMult = bonuses.supportRangeMult || 1;
  const effectiveRange = round4(mod.range * rangeMult);
  const distance = round4(shipDistance(source, target));

  if (distance > effectiveRange) {
    return {
      ok: false,
      reason: 'out_of_range',
      moduleId,
      distance,
      effectiveRange,
    };
  }

  const energyDiscount = bonuses.supportEnergyDiscount || 0;
  const energyPerSec = mod.energyPerSec * (1 - energyDiscount);
  const requestedEnergy = energyPerSec * dt;
  const availableEnergy = typeof source.energy === 'number' ? source.energy : Infinity;

  if (availableEnergy <= 0) {
    return { ok: false, reason: 'insufficient_energy', moduleId, distance, effectiveRange };
  }

  const efficiency = availableEnergy < requestedEnergy ? availableEnergy / requestedEnergy : 1;
  const energyCost = round4(requestedEnergy * efficiency);
  const sourceEnergyAfter = Number.isFinite(availableEnergy)
    ? round4(Math.max(0, availableEnergy - energyCost))
    : availableEnergy;

  if (moduleId === 'shield_transfer') {
    const bonusMult = 1 + (bonuses.shieldTransferBonus || 0);
    const rawAmount = mod.shieldPerSec * bonusMult * dt * efficiency;
    const currentSh = typeof target.sh === 'number' ? target.sh : 0;
    const maxSh = typeof target.maxSh === 'number' ? target.maxSh : currentSh + rawAmount;
    const shieldRestored = round4(Math.max(0, Math.min(rawAmount, maxSh - currentSh)));
    return {
      ok: true,
      moduleId,
      dt,
      distance,
      effectiveRange,
      efficiency: round4(efficiency),
      energyCost,
      sourceEnergyAfter,
      shieldRestored,
      hullRestored: 0,
      targetShieldAfter: round4(currentSh + shieldRestored),
      targetHullAfter: typeof target.hp === 'number' ? target.hp : null,
      debuffApplied: null,
      incomingDamageMult: 1,
    };
  }

  if (moduleId === 'hull_nanite_beam') {
    const bonusMult = 1 + (bonuses.hullRepairBonus || 0);
    const rawAmount = mod.hullPerSec * bonusMult * dt * efficiency;
    const currentHp = typeof target.hp === 'number' ? target.hp : 0;
    const maxHp = typeof target.maxHp === 'number' ? target.maxHp : currentHp + rawAmount;
    const hullRestored = round4(Math.max(0, Math.min(rawAmount, maxHp - currentHp)));
    return {
      ok: true,
      moduleId,
      dt,
      distance,
      effectiveRange,
      efficiency: round4(efficiency),
      energyCost,
      sourceEnergyAfter,
      shieldRestored: 0,
      hullRestored,
      targetShieldAfter: typeof target.sh === 'number' ? target.sh : null,
      targetHullAfter: round4(currentHp + hullRestored),
      debuffApplied: null,
      incomingDamageMult: 1,
    };
  }

  if (moduleId === 'target_painter') {
    const bonusMult = 1 + (bonuses.targetPainterBonus || 0);
    const incomingDamageBonus = round4(mod.incomingDamageBonus * bonusMult);
    const incomingDamageMult = round4(1 + incomingDamageBonus);
    return {
      ok: true,
      moduleId,
      dt,
      distance,
      effectiveRange,
      efficiency: round4(efficiency),
      energyCost,
      sourceEnergyAfter,
      shieldRestored: 0,
      hullRestored: 0,
      targetShieldAfter: typeof target.sh === 'number' ? target.sh : null,
      targetHullAfter: typeof target.hp === 'number' ? target.hp : null,
      debuffApplied: {
        id: 'target_painted',
        sourceId: source.id || null,
        incomingDamageBonus,
        incomingDamageMult,
        duration: mod.duration,
      },
      incomingDamageMult,
    };
  }

  return { ok: false, reason: 'unsupported_module', moduleId };
}

/**
 * Checks whether a pilot meets Workshop requirements to craft a Tier-2 hull.
 */
function canCraftT2Hull(hullId, inventory = {}, credits = 0, engLevel = 0) {
  const hull = getT2Hull(hullId);
  if (!hull) return { ok: false, missing: ['unknown_hull'] };

  const missing = [];
  const { recipe } = hull;
  if (engLevel < recipe.engLevel) {
    missing.push(`engLevel:${recipe.engLevel - engLevel}`);
  }
  if (credits < recipe.credits) {
    missing.push(`credits:${recipe.credits - credits}`);
  }
  for (const [mat, qty] of Object.entries(recipe.materials)) {
    const have = Math.floor(Number(inventory[mat]) || 0);
    if (have < qty) missing.push(`${mat}:${qty - have}`);
  }
  return { ok: missing.length === 0, missing };
}

module.exports = {
  T2_HULLS,
  SUPPORT_MODULES,
  getT2Hull,
  getSupportModule,
  computeFleetAuras,
  applySupportBeam,
  canCraftT2Hull,
};
