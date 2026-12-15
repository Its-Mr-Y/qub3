'use strict';

/**
 * QUB3 Phase 2 — GW2-Style Multi-Phase Sector Meta-Events & 6 Signature World Bosses
 * Pure CommonJS, zero external dependencies (Node.js v20+ compatible).
 *
 * Each of the 6 frontier/belt gates runs a bespoke 3-stage open-world Meta-Event chain:
 *   Stage 0: Pre-Event Prep
 *   Stage 1: Stage 1 Assault (scaled community objective)
 *   Stage 2: Stage 2 Convergence (scaled community objective)
 *   Stage 3: Signature World Boss Encounter (3-phase fight: <=60% shield/escort surge, <=25% enrage)
 *   Stage 4: Post-Meta Cooldown
 */

const META_STAGES = Object.freeze({
  PREP: 0,
  ASSAULT: 1,
  CONVERGENCE: 2,
  BOSS: 3,
  COOLDOWN: 4,
});

const STAGE_LABELS = Object.freeze({
  0: 'Pre-Event Prep',
  1: 'Stage 1: Assault',
  2: 'Stage 2: Convergence',
  3: 'Stage 3: World Boss',
  4: 'Cooldown',
});

const BOSS_PHASE_THRESHOLDS = Object.freeze({
  PHASE_2: 0.6,
  PHASE_3: 0.25,
});

const DEFAULT_TIMINGS = Object.freeze({
  prepDurationMs: 2 * 60 * 1000,
  stage1DurationMs: 8 * 60 * 1000,
  stage2DurationMs: 8 * 60 * 1000,
  bossDurationMs: 12 * 60 * 1000,
  cooldownMs: 10 * 60 * 1000,
});

const UNIQUE_DROP_CHANCES = Object.freeze({
  bronze: 0.04,
  silver: 0.1,
  gold: 0.22,
});

const RELIC_DROP_CHANCES = Object.freeze({
  bronze: 0.0,
  silver: 0.005,
  gold: 0.015,
});

const META_DEFINITIONS = Object.freeze({
  haven: Object.freeze({
    sectorId: 'haven',
    sectorName: 'Haven',
    levelBand: Object.freeze({ min: 1, max: 10, label: 'Lv 1-10' }),
    metaId: 'solaris-relay-defense',
    name: 'Solaris Relay Defense',
    description:
      'Corsair raiders are jamming the Haven navigation relays. Repel the raid, recharge the Solaris array, and destroy the frigate Sunspear.',
    bossId: 'sunspear',
    bossName: 'Corsair Frigate "Sunspear"',
    uniqueDrop: 'prismatic_qubite_matrix',
    relicEligible: false,
    stages: Object.freeze({
      1: Object.freeze({
        stage: 1,
        name: 'Relay Perimeter Sweep',
        objective: 'Clear corsair scout drones and secure the Solaris relay perimeter.',
        kind: 'combat',
        baseTarget: 60,
        durationMs: DEFAULT_TIMINGS.stage1DurationMs,
      }),
      2: Object.freeze({
        stage: 2,
        name: 'Solaris Capacitor Charge',
        objective: 'Deliver charged lumen cells to stabilize the relay array.',
        kind: 'delivery',
        baseTarget: 90,
        durationMs: DEFAULT_TIMINGS.stage2DurationMs,
      }),
      3: Object.freeze({
        stage: 3,
        name: 'Corsair Frigate "Sunspear"',
        objective: 'Defeat the Corsair Frigate "Sunspear" before it overloads the relay.',
        kind: 'boss',
        durationMs: DEFAULT_TIMINGS.bossDurationMs,
      }),
    }),
    boss: Object.freeze({
      bossId: 'sunspear',
      id: 'sunspear',
      name: 'Corsair Frigate "Sunspear"',
      baseHp: 16000,
      pos: Object.freeze({ x: 180, y: 24, z: -140 }),
      phase2Threshold: BOSS_PHASE_THRESHOLDS.PHASE_2,
      phase3Threshold: BOSS_PHASE_THRESHOLDS.PHASE_3,
      phase2Callout: 'Sunspear raises solar deflector shields and launches corsair skiffs!',
      phase3Callout: 'Sunspear vents its main reactor and enters Overdrive Enrage!',
      uniqueDrop: 'prismatic_qubite_matrix',
      relicEligible: false,
    }),
    timings: DEFAULT_TIMINGS,
    medalThresholds: Object.freeze({ bronze: 60, silver: 300, gold: 750 }),
    rewards: Object.freeze({
      bronze: Object.freeze({ xp: 550, credits: 1200, novaTokens: 2, lootRolls: 1, guaranteedRarity: 'uncommon' }),
      silver: Object.freeze({ xp: 1050, credits: 2600, novaTokens: 4, lootRolls: 2, guaranteedRarity: 'uncommon' }),
      gold: Object.freeze({ xp: 1800, credits: 4800, novaTokens: 7, lootRolls: 3, guaranteedRarity: 'rare' }),
    }),
  }),

  abyss: Object.freeze({
    sectorId: 'abyss',
    sectorName: 'Velvet Abyss',
    levelBand: Object.freeze({ min: 10, max: 20, label: 'Lv 10-20' }),
    metaId: 'biolume-bloom-convergence',
    name: 'Biolume Bloom Convergence',
    description:
      'A radiant synth-nebula bloom is awakening deep-cloud fauna. Harvest spore currents, attune resonance lures, and confront the Abyssal Broodmother Leviathan.',
    bossId: 'leviathan',
    bossName: 'Abyssal Broodmother Leviathan',
    uniqueDrop: 'velvet_leviathan_reel',
    relicEligible: false,
    stages: Object.freeze({
      1: Object.freeze({
        stage: 1,
        name: 'Spore Current Harvest',
        objective: 'Harvest bioluminescent spore pockets across the Velvet Abyss.',
        kind: 'fishing',
        baseTarget: 75,
        durationMs: DEFAULT_TIMINGS.stage1DurationMs,
      }),
      2: Object.freeze({
        stage: 2,
        name: 'Harmonic Lure Beacon',
        objective: 'Attune the nebula resonance beacons to surface the Broodmother.',
        kind: 'resonance',
        baseTarget: 110,
        durationMs: DEFAULT_TIMINGS.stage2DurationMs,
      }),
      3: Object.freeze({
        stage: 3,
        name: 'Abyssal Broodmother Leviathan',
        objective: 'Subdue the Abyssal Broodmother Leviathan before it consumes the bloom.',
        kind: 'boss',
        durationMs: DEFAULT_TIMINGS.bossDurationMs,
      }),
    }),
    boss: Object.freeze({
      bossId: 'leviathan',
      id: 'leviathan',
      name: 'Abyssal Broodmother Leviathan',
      baseHp: 28000,
      pos: Object.freeze({ x: -120, y: 65, z: -260 }),
      phase2Threshold: BOSS_PHASE_THRESHOLDS.PHASE_2,
      phase3Threshold: BOSS_PHASE_THRESHOLDS.PHASE_3,
      phase2Callout: 'Broodmother Leviathan cocoons in a bio-luminescent shell and spawns broodlings!',
      phase3Callout: 'Broodmother Leviathan shrieks across the nebula in a frenzied Enrage!',
      uniqueDrop: 'velvet_leviathan_reel',
      relicEligible: false,
    }),
    timings: DEFAULT_TIMINGS,
    medalThresholds: Object.freeze({ bronze: 100, silver: 450, gold: 1100 }),
    rewards: Object.freeze({
      bronze: Object.freeze({ xp: 1000, credits: 2000, novaTokens: 3, lootRolls: 1, guaranteedRarity: 'uncommon' }),
      silver: Object.freeze({ xp: 2000, credits: 4400, novaTokens: 5, lootRolls: 2, guaranteedRarity: 'rare' }),
      gold: Object.freeze({ xp: 3400, credits: 8200, novaTokens: 9, lootRolls: 3, guaranteedRarity: 'rare' }),
    }),
  }),

  drift: Object.freeze({
    sectorId: 'drift',
    sectorName: 'The Drift',
    levelBand: Object.freeze({ min: 20, max: 30, label: 'Lv 20-30' }),
    metaId: 'scavenger-armada-siege',
    name: 'Scavenger Armada Siege',
    description:
      'An armada of scrap raiders has blockaded The Drift. Break their convoy, breach the wreck-wall, and dismantle the Ironclad Scrap-Barge "Maw".',
    bossId: 'scrap_maw',
    bossName: 'Ironclad Scrap-Barge "Maw"',
    uniqueDrop: null,
    relicEligible: false,
    stages: Object.freeze({
      1: Object.freeze({
        stage: 1,
        name: 'Raider Convoy Interception',
        objective: 'Intercept scavenger gunboats blockading the Drift trade lanes.',
        kind: 'combat',
        baseTarget: 90,
        durationMs: DEFAULT_TIMINGS.stage1DurationMs,
      }),
      2: Object.freeze({
        stage: 2,
        name: 'Wreck-Wall Breach',
        objective: 'Cut through armored salvage barricades shielding the barge.',
        kind: 'salvage',
        baseTarget: 130,
        durationMs: DEFAULT_TIMINGS.stage2DurationMs,
      }),
      3: Object.freeze({
        stage: 3,
        name: 'Ironclad Scrap-Barge "Maw"',
        objective: 'Destroy the Ironclad Scrap-Barge "Maw" before it grinds the lane.',
        kind: 'boss',
        durationMs: DEFAULT_TIMINGS.bossDurationMs,
      }),
    }),
    boss: Object.freeze({
      bossId: 'scrap_maw',
      id: 'scrap_maw',
      name: 'Ironclad Scrap-Barge "Maw"',
      baseHp: 42000,
      pos: Object.freeze({ x: 240, y: -30, z: -190 }),
      phase2Threshold: BOSS_PHASE_THRESHOLDS.PHASE_2,
      phase3Threshold: BOSS_PHASE_THRESHOLDS.PHASE_3,
      phase2Callout: 'Scrap-Barge "Maw" engages magnetic junk-shields and deploys salvage cutters!',
      phase3Callout: 'Scrap-Barge "Maw" ignites its crusher furnace and enters Rampage Enrage!',
      uniqueDrop: null,
      relicEligible: false,
    }),
    timings: DEFAULT_TIMINGS,
    medalThresholds: Object.freeze({ bronze: 140, silver: 650, gold: 1600 }),
    rewards: Object.freeze({
      bronze: Object.freeze({ xp: 1600, credits: 3200, novaTokens: 4, lootRolls: 1, guaranteedRarity: 'uncommon' }),
      silver: Object.freeze({ xp: 3400, credits: 6800, novaTokens: 7, lootRolls: 2, guaranteedRarity: 'rare' }),
      gold: Object.freeze({ xp: 5800, credits: 12500, novaTokens: 12, lootRolls: 3, guaranteedRarity: 'exotic' }),
    }),
  }),

  foundry: Object.freeze({
    sectorId: 'foundry',
    sectorName: 'The Foundry',
    levelBand: Object.freeze({ min: 30, max: 40, label: 'Lv 30-40' }),
    metaId: 'crucible-smelter-meltdown',
    name: 'Crucible Smelter Meltdown',
    description:
      'Industrial smelters in The Foundry are going critical. Purge thermal vents, override core containment, and halt the Molten Dredger "Hephaestus".',
    bossId: 'hephaestus',
    bossName: 'Molten Dredger "Hephaestus"',
    uniqueDrop: 'foundry_slag_core',
    relicEligible: false,
    stages: Object.freeze({
      1: Object.freeze({
        stage: 1,
        name: 'Thermal Vent Purge',
        objective: 'Mine unstable pyrene crusts and clear clogged thermal vents.',
        kind: 'mining',
        baseTarget: 110,
        durationMs: DEFAULT_TIMINGS.stage1DurationMs,
      }),
      2: Object.freeze({
        stage: 2,
        name: 'Core Containment Override',
        objective: 'Hold the coolant relays while stabilizing the crucible core.',
        kind: 'defense',
        baseTarget: 160,
        durationMs: DEFAULT_TIMINGS.stage2DurationMs,
      }),
      3: Object.freeze({
        stage: 3,
        name: 'Molten Dredger "Hephaestus"',
        objective: 'Shut down the Molten Dredger "Hephaestus" before core meltdown.',
        kind: 'boss',
        durationMs: DEFAULT_TIMINGS.bossDurationMs,
      }),
    }),
    boss: Object.freeze({
      bossId: 'hephaestus',
      id: 'hephaestus',
      name: 'Molten Dredger "Hephaestus"',
      baseHp: 60000,
      pos: Object.freeze({ x: 310, y: 45, z: 120 }),
      phase2Threshold: BOSS_PHASE_THRESHOLDS.PHASE_2,
      phase3Threshold: BOSS_PHASE_THRESHOLDS.PHASE_3,
      phase2Callout: 'Hephaestus wraps itself in a slag-plasma barrier and calls smelter drones!',
      phase3Callout: 'Hephaestus breaches thermal limits and enters Meltdown Enrage!',
      uniqueDrop: 'foundry_slag_core',
      relicEligible: false,
    }),
    timings: DEFAULT_TIMINGS,
    medalThresholds: Object.freeze({ bronze: 200, silver: 900, gold: 2200 }),
    rewards: Object.freeze({
      bronze: Object.freeze({ xp: 2600, credits: 4800, novaTokens: 5, lootRolls: 2, guaranteedRarity: 'rare' }),
      silver: Object.freeze({ xp: 5400, credits: 10200, novaTokens: 9, lootRolls: 2, guaranteedRarity: 'exotic' }),
      gold: Object.freeze({ xp: 9200, credits: 18500, novaTokens: 15, lootRolls: 3, guaranteedRarity: 'exotic' }),
    }),
  }),

  reach: Object.freeze({
    sectorId: 'reach',
    sectorName: 'Shattered Reach',
    levelBand: Object.freeze({ min: 40, max: 50, label: 'Lv 40-50' }),
    metaId: 'phantom-fleet-awakening',
    name: 'Phantom Fleet Awakening',
    description:
      'Ghost signals are reactivating derelict warships in Shattered Reach. Triangulate transponders, break phantom wings, and banish the Spectral Carrier "Wraith".',
    bossId: 'spectral_wraith',
    bossName: 'Spectral Carrier "Wraith"',
    uniqueDrop: 'ghost_of_reach',
    relicEligible: false,
    stages: Object.freeze({
      1: Object.freeze({
        stage: 1,
        name: 'Derelict Signal Triangulation',
        objective: 'Hack encrypted carrier transponders across the derelict graveyard.',
        kind: 'hacking',
        baseTarget: 125,
        durationMs: DEFAULT_TIMINGS.stage1DurationMs,
      }),
      2: Object.freeze({
        stage: 2,
        name: 'Spectral Escort Collapse',
        objective: 'Destroy awakened phantom interceptor wings guarding the carrier.',
        kind: 'combat',
        baseTarget: 185,
        durationMs: DEFAULT_TIMINGS.stage2DurationMs,
      }),
      3: Object.freeze({
        stage: 3,
        name: 'Spectral Carrier "Wraith"',
        objective: 'Banish the Spectral Carrier "Wraith" from Shattered Reach.',
        kind: 'boss',
        durationMs: DEFAULT_TIMINGS.bossDurationMs,
      }),
    }),
    boss: Object.freeze({
      bossId: 'spectral_wraith',
      id: 'spectral_wraith',
      name: 'Spectral Carrier "Wraith"',
      baseHp: 82000,
      pos: Object.freeze({ x: 290, y: -85, z: 340 }),
      phase2Threshold: BOSS_PHASE_THRESHOLDS.PHASE_2,
      phase3Threshold: BOSS_PHASE_THRESHOLDS.PHASE_3,
      phase2Callout: 'Spectral Carrier "Wraith" phases its hull shields and scrambles phantom wings!',
      phase3Callout: 'Spectral Carrier "Wraith" overloads its warp core in a Void Enrage!',
      uniqueDrop: 'ghost_of_reach',
      relicEligible: false,
    }),
    timings: DEFAULT_TIMINGS,
    medalThresholds: Object.freeze({ bronze: 260, silver: 1200, gold: 3000 }),
    rewards: Object.freeze({
      bronze: Object.freeze({ xp: 4000, credits: 7200, novaTokens: 7, lootRolls: 2, guaranteedRarity: 'rare' }),
      silver: Object.freeze({ xp: 8200, credits: 15000, novaTokens: 12, lootRolls: 3, guaranteedRarity: 'exotic' }),
      gold: Object.freeze({ xp: 14000, credits: 26000, novaTokens: 20, lootRolls: 4, guaranteedRarity: 'ascended' }),
    }),
  }),

  rim: Object.freeze({
    sectorId: 'rim',
    sectorName: 'Black Rim',
    levelBand: Object.freeze({ min: 50, max: 60, label: 'Lv 50-60' }),
    metaId: 'sovereign-eclipse',
    name: 'Sovereign Eclipse',
    description:
      'The Black Crown is eclipsing the Rim with a dreadnought armada. Shatter eclipse pylons, overload warp tethers, and topple the Crimson Sovereign Dreadnought.',
    bossId: 'crimson_sovereign',
    bossName: 'Crimson Sovereign Dreadnought',
    uniqueDrop: 'sovereigns_lance',
    relicEligible: true,
    stages: Object.freeze({
      1: Object.freeze({
        stage: 1,
        name: 'Eclipse Pylon Disruption',
        objective: 'Destroy outer Black Crown pylons masking the dreadnought.',
        kind: 'combat',
        baseTarget: 145,
        durationMs: DEFAULT_TIMINGS.stage1DurationMs,
      }),
      2: Object.freeze({
        stage: 2,
        name: 'Sovereign Tether Overload',
        objective: 'Overload qubite warp tethers to pull the Sovereign out of eclipse.',
        kind: 'convergence',
        baseTarget: 215,
        durationMs: DEFAULT_TIMINGS.stage2DurationMs,
      }),
      3: Object.freeze({
        stage: 3,
        name: 'Crimson Sovereign Dreadnought',
        objective: 'Defeat the Crimson Sovereign Dreadnought to claim endgame spoils.',
        kind: 'boss',
        durationMs: DEFAULT_TIMINGS.bossDurationMs,
      }),
    }),
    boss: Object.freeze({
      bossId: 'crimson_sovereign',
      id: 'crimson_sovereign',
      name: 'Crimson Sovereign Dreadnought',
      baseHp: 110000,
      pos: Object.freeze({ x: 110, y: -60, z: 420 }),
      phase2Threshold: BOSS_PHASE_THRESHOLDS.PHASE_2,
      phase3Threshold: BOSS_PHASE_THRESHOLDS.PHASE_3,
      phase2Callout: 'Crimson Sovereign raises its Aegis Barrier and deploys Black Crown escorts!',
      phase3Callout: 'Crimson Sovereign ignites Eclipse Protocol — Full Enrage!',
      uniqueDrop: 'sovereigns_lance',
      relicEligible: true,
    }),
    timings: DEFAULT_TIMINGS,
    medalThresholds: Object.freeze({ bronze: 350, silver: 1600, gold: 4000 }),
    rewards: Object.freeze({
      bronze: Object.freeze({ xp: 6000, credits: 10500, novaTokens: 10, lootRolls: 2, guaranteedRarity: 'exotic' }),
      silver: Object.freeze({ xp: 12000, credits: 22000, novaTokens: 16, lootRolls: 3, guaranteedRarity: 'exotic' }),
      gold: Object.freeze({ xp: 20000, credits: 38000, novaTokens: 28, lootRolls: 4, guaranteedRarity: 'ascended' }),
    }),
  }),
});

const META_SECTOR_IDS = Object.freeze(Object.keys(META_DEFINITIONS));

/**
 * Dynamic GW2-style scaling formula for stage targets and world boss HP.
 * `Math.round(base * (1 + 0.55 * Math.max(0, n - 1)))`
 */
function scaleTarget(base, participantCount) {
  const b = Number(base);
  if (!Number.isFinite(b) || b <= 0) return 0;
  const n = Math.max(0, Math.floor(Number(participantCount) || 0));
  return Math.round(b * (1 + 0.55 * Math.max(0, n - 1)));
}

function computePct(value, total) {
  if (!Number.isFinite(total) || total <= 0) return 0;
  const pct = (value / total) * 100;
  return Math.max(0, Math.min(100, Math.round(pct * 10) / 10));
}

function cloneBoss(boss) {
  if (!boss) return null;
  return {
    id: boss.id,
    name: boss.name,
    hp: boss.hp,
    maxHp: boss.maxHp,
    hpPct: computePct(boss.hp, boss.maxHp),
    phase: boss.phase,
    shieldActive: boss.shieldActive,
    enraged: boss.enraged,
    pos: { x: boss.pos.x, y: boss.pos.y, z: boss.pos.z },
  };
}

function resolveMedal(score, thresholds) {
  if (score >= thresholds.gold) return 'gold';
  if (score >= thresholds.silver) return 'silver';
  if (score >= thresholds.bronze || score > 0) return 'bronze';
  return 'none';
}

function buildLootDropSpecs(def, medal) {
  const tier = def.rewards[medal];
  if (!tier) return [];
  const drops = [
    {
      kind: 'gear',
      sectorId: def.sectorId,
      bossId: def.boss.bossId,
      guaranteedRarity: tier.guaranteedRarity,
      rolls: tier.lootRolls,
      source: 'meta_boss',
    },
  ];
  if (def.boss.uniqueDrop) {
    drops.push({
      kind: 'unique_chance',
      sectorId: def.sectorId,
      bossId: def.boss.bossId,
      itemId: def.boss.uniqueDrop,
      chance: UNIQUE_DROP_CHANCES[medal] || 0,
      source: 'meta_boss',
    });
  }
  if (def.boss.relicEligible) {
    drops.push({
      kind: 'relic_chance',
      sectorId: def.sectorId,
      bossId: def.boss.bossId,
      eligible: true,
      chance: RELIC_DROP_CHANCES[medal] || 0,
      source: 'meta_boss',
    });
  }
  return drops;
}

function getStageInfo(def, stage) {
  if (stage === META_STAGES.PREP) {
    return { name: STAGE_LABELS[0], objective: `Preparing for ${def.name}.` };
  }
  if (stage === META_STAGES.COOLDOWN) {
    return { name: STAGE_LABELS[4], objective: `Sector stabilizing after ${def.name}.` };
  }
  const st = def.stages[stage];
  if (!st) return { name: STAGE_LABELS[stage] || 'Unknown', objective: '' };
  return { name: st.name, objective: st.objective };
}

function topParticipants(participantsMap, limit = 5) {
  const list = [];
  for (const [pilotId, entry] of participantsMap.entries()) {
    list.push({
      pilotId,
      name: entry.name,
      score: entry.score,
      damage: entry.damage,
      contributions: entry.contributions,
    });
  }
  list.sort((a, b) => b.score - a.score || b.damage - a.damage || a.pilotId.localeCompare(b.pilotId));
  return list.slice(0, limit);
}

/**
 * Creates a GW2-style Meta-Event Director managing all 6 sectors.
 *
 * @param {object} [opts]
 * @param {function} [opts.onPhaseChange]
 * @param {function} [opts.onBossSpawn]
 * @param {function} [opts.onComplete]
 * @param {function} [opts.nowFn]
 * @param {number} [opts.maxConcurrentMetas=2]
 * @param {number} [opts.staggerMs=180000]
 */
function createMetaDirector(opts = {}) {
  const onPhaseChange = typeof opts.onPhaseChange === 'function' ? opts.onPhaseChange : null;
  const onBossSpawn = typeof opts.onBossSpawn === 'function' ? opts.onBossSpawn : null;
  const onComplete = typeof opts.onComplete === 'function' ? opts.onComplete : null;
  const nowFn = typeof opts.nowFn === 'function' ? opts.nowFn : () => Date.now();
  const maxConcurrentMetas = Math.max(
    1,
    Math.min(META_SECTOR_IDS.length, Number.isFinite(opts.maxConcurrentMetas) ? opts.maxConcurrentMetas : 2),
  );
  const staggerMs = Number.isFinite(opts.staggerMs) && opts.staggerMs >= 0 ? opts.staggerMs : 3 * 60 * 1000;

  const initNow = nowFn();
  const states = new Map();

  META_SECTOR_IDS.forEach((sectorId, idx) => {
    states.set(sectorId, {
      sectorId,
      stage: META_STAGES.PREP,
      progress: 0,
      target: 0,
      boss: null,
      participants: new Map(),
      startedAt: null,
      stageStartedAt: null,
      endsAt: null,
      nextStartAt: initNow + idx * staggerMs,
      lastStartedAt: null,
      lastOutcome: null,
      completionCount: 0,
    });
  });

  function resolveNow(now) {
    return typeof now === 'number' && Number.isFinite(now) ? now : nowFn();
  }

  function getSectorState(sectorId) {
    if (typeof sectorId !== 'string') return null;
    return states.get(sectorId) || null;
  }

  function ensureParticipant(state, pilotId, pilotName) {
    const id = String(pilotId);
    let entry = state.participants.get(id);
    if (!entry) {
      entry = {
        name: pilotName ? String(pilotName) : id,
        score: 0,
        damage: 0,
        contributions: 0,
      };
      state.participants.set(id, entry);
    } else if (pilotName) {
      entry.name = String(pilotName);
    }
    return entry;
  }

  function emitPhaseChange(payload) {
    if (onPhaseChange) onPhaseChange(payload);
  }

  function sectorSnapshot(sectorId, now) {
    const state = getSectorState(sectorId);
    if (!state) return null;
    const def = META_DEFINITIONS[sectorId];
    const ts = resolveNow(now);
    const info = getStageInfo(def, state.stage);
    const active = state.stage >= META_STAGES.ASSAULT && state.stage <= META_STAGES.BOSS;
    return {
      sectorId: def.sectorId,
      sectorName: def.sectorName,
      levelBand: def.levelBand.label,
      minLevel: def.levelBand.min,
      maxLevel: def.levelBand.max,
      metaId: def.metaId,
      metaName: def.name,
      stage: state.stage,
      stageLabel: STAGE_LABELS[state.stage],
      stageName: info.name,
      objective: info.objective,
      active,
      progress: state.progress,
      target: state.target,
      progressPct:
        state.stage === META_STAGES.BOSS && state.boss
          ? computePct(state.boss.maxHp - state.boss.hp, state.boss.maxHp)
          : computePct(state.progress, state.target),
      boss: cloneBoss(state.boss),
      participantCount: state.participants.size,
      topParticipants: topParticipants(state.participants, 5),
      startedAt: state.startedAt,
      endsAt: state.endsAt,
      nextStartAt: state.nextStartAt,
      remainingMs: active && state.endsAt != null ? Math.max(0, state.endsAt - ts) : 0,
      cooldownRemainingMs:
        state.stage === META_STAGES.COOLDOWN && state.nextStartAt != null ? Math.max(0, state.nextStartAt - ts) : 0,
      uniqueDrop: def.boss.uniqueDrop,
      relicEligible: def.boss.relicEligible,
      lastOutcome: state.lastOutcome,
      completionCount: state.completionCount,
    };
  }

  function globalSnapshot(now) {
    const ts = resolveNow(now);
    const sectors = {};
    const activeSectors = [];
    for (const sectorId of META_SECTOR_IDS) {
      const snap = sectorSnapshot(sectorId, ts);
      sectors[sectorId] = snap;
      if (snap.active) activeSectors.push(sectorId);
    }
    return {
      generatedAt: ts,
      activeCount: activeSectors.length,
      activeSectors,
      sectors,
    };
  }

  function startMeta(sectorId, now) {
    const state = getSectorState(sectorId);
    if (!state) return { ok: false, error: `Unknown sector: ${sectorId}` };
    const def = META_DEFINITIONS[sectorId];
    const ts = resolveNow(now);
    const prevStage = state.stage;
    const stage1 = def.stages[1];

    state.stage = META_STAGES.ASSAULT;
    state.progress = 0;
    state.target = scaleTarget(stage1.baseTarget, 1);
    state.boss = null;
    state.participants.clear();
    state.startedAt = ts;
    state.stageStartedAt = ts;
    state.lastStartedAt = ts;
    state.endsAt = ts + stage1.durationMs;
    state.nextStartAt = null;

    const snapshot = sectorSnapshot(sectorId, ts);
    emitPhaseChange({
      sectorId,
      metaId: def.metaId,
      prevStage,
      stage: META_STAGES.ASSAULT,
      stageName: stage1.name,
      reason: 'started',
      now: ts,
      snapshot,
    });

    return { ok: true, sectorId, stage: state.stage, snapshot };
  }

  function transitionToStage2(state, def, ts) {
    const prevStage = state.stage;
    const stage2 = def.stages[2];
    const n = Math.max(1, state.participants.size);

    state.stage = META_STAGES.CONVERGENCE;
    state.progress = 0;
    state.target = scaleTarget(stage2.baseTarget, n);
    state.stageStartedAt = ts;
    state.endsAt = ts + stage2.durationMs;

    const snapshot = sectorSnapshot(def.sectorId, ts);
    emitPhaseChange({
      sectorId: def.sectorId,
      metaId: def.metaId,
      prevStage,
      stage: META_STAGES.CONVERGENCE,
      stageName: stage2.name,
      reason: 'stage_complete',
      now: ts,
      snapshot,
    });
    return snapshot;
  }

  function transitionToBoss(state, def, ts) {
    const prevStage = state.stage;
    const stage3 = def.stages[3];
    const n = Math.max(1, state.participants.size);
    const scaledHp = scaleTarget(def.boss.baseHp, n);

    state.stage = META_STAGES.BOSS;
    state.progress = 0;
    state.target = scaledHp;
    state.stageStartedAt = ts;
    state.endsAt = ts + stage3.durationMs;
    state.boss = {
      id: def.boss.bossId,
      name: def.boss.name,
      hp: scaledHp,
      maxHp: scaledHp,
      scaledParticipants: n,
      phase: 1,
      shieldActive: false,
      enraged: false,
      pos: { x: def.boss.pos.x, y: def.boss.pos.y, z: def.boss.pos.z },
    };

    const snapshot = sectorSnapshot(def.sectorId, ts);
    emitPhaseChange({
      sectorId: def.sectorId,
      metaId: def.metaId,
      prevStage,
      stage: META_STAGES.BOSS,
      stageName: stage3.name,
      reason: 'boss_spawned',
      now: ts,
      snapshot,
    });
    if (onBossSpawn) {
      onBossSpawn({
        sectorId: def.sectorId,
        metaId: def.metaId,
        metaName: def.name,
        boss: cloneBoss(state.boss),
        participantCount: state.participants.size,
        now: ts,
        snapshot,
      });
    }
    return snapshot;
  }

  function recordContribution(sectorId, pilotId, pilotName, amount, kind, now) {
    const state = getSectorState(sectorId);
    if (!state) return { ok: false, error: `Unknown sector: ${sectorId}` };
    if (!pilotId) return { ok: false, error: 'pilotId is required' };
    const amt = Number(amount);
    if (!Number.isFinite(amt) || amt <= 0) {
      return { ok: false, error: 'amount must be a positive number' };
    }
    if (state.stage !== META_STAGES.ASSAULT && state.stage !== META_STAGES.CONVERGENCE) {
      return {
        ok: false,
        error: `Sector ${sectorId} is not in a contribution stage (current stage: ${state.stage})`,
        stage: state.stage,
      };
    }

    const def = META_DEFINITIONS[sectorId];
    const ts = resolveNow(now);
    const stageDef = def.stages[state.stage];
    const entry = ensureParticipant(state, pilotId, pilotName);

    // Rescale target dynamically as participants join.
    state.target = scaleTarget(stageDef.baseTarget, Math.max(1, state.participants.size));

    entry.contributions += amt;
    entry.score += Math.round(amt);
    state.progress += amt;

    let transitionedTo = null;
    if (state.progress >= state.target) {
      if (state.stage === META_STAGES.ASSAULT) {
        transitionToStage2(state, def, ts);
        transitionedTo = META_STAGES.CONVERGENCE;
      } else if (state.stage === META_STAGES.CONVERGENCE) {
        transitionToBoss(state, def, ts);
        transitionedTo = META_STAGES.BOSS;
      }
    }

    return {
      ok: true,
      sectorId,
      kind: kind || stageDef.kind,
      stage: state.stage,
      transitionedTo,
      progress: state.progress,
      target: state.target,
      pilotScore: entry.score,
      snapshot: sectorSnapshot(sectorId, ts),
    };
  }

  function settleBossVictory(state, def, ts) {
    const settlements = [];
    for (const [pilotId, entry] of state.participants.entries()) {
      const medal = resolveMedal(entry.score, def.medalThresholds);
      if (medal === 'none') continue;
      const tier = def.rewards[medal];
      settlements.push({
        pilotId,
        name: entry.name,
        medal,
        score: entry.score,
        damage: entry.damage,
        contributions: entry.contributions,
        xp: tier.xp,
        credits: tier.credits,
        novaTokens: tier.novaTokens,
        lootDrops: buildLootDropSpecs(def, medal),
      });
    }
    settlements.sort((a, b) => b.score - a.score || b.damage - a.damage || a.pilotId.localeCompare(b.pilotId));

    const completion = {
      sectorId: def.sectorId,
      metaId: def.metaId,
      metaName: def.name,
      bossId: def.boss.bossId,
      bossName: def.boss.name,
      uniqueDrop: def.boss.uniqueDrop,
      relicEligible: def.boss.relicEligible,
      completedAt: ts,
      durationMs: state.startedAt != null ? Math.max(0, ts - state.startedAt) : 0,
      participantCount: settlements.length,
      settlements,
    };

    const prevStage = state.stage;
    state.stage = META_STAGES.COOLDOWN;
    state.boss = null;
    state.progress = 0;
    state.target = 0;
    state.endsAt = null;
    state.nextStartAt = ts + def.timings.cooldownMs;
    state.completionCount += 1;
    state.lastOutcome = 'victory';

    const snapshot = sectorSnapshot(def.sectorId, ts);
    emitPhaseChange({
      sectorId: def.sectorId,
      metaId: def.metaId,
      prevStage,
      stage: META_STAGES.COOLDOWN,
      stageName: STAGE_LABELS[META_STAGES.COOLDOWN],
      reason: 'victory',
      now: ts,
      snapshot,
    });
    if (onComplete) {
      onComplete(completion);
    }
    return { completion, snapshot };
  }

  function damageBoss(sectorId, pilotId, pilotName, damage, now) {
    const state = getSectorState(sectorId);
    if (!state) return { ok: false, error: `Unknown sector: ${sectorId}` };
    if (!pilotId) return { ok: false, error: 'pilotId is required' };
    const dmg = Number(damage);
    if (!Number.isFinite(dmg) || dmg <= 0) {
      return { ok: false, error: 'damage must be a positive number' };
    }
    if (state.stage !== META_STAGES.BOSS || !state.boss || state.boss.hp <= 0) {
      return {
        ok: false,
        error: `No active world boss in sector ${sectorId}`,
        stage: state.stage,
      };
    }

    const def = META_DEFINITIONS[sectorId];
    const ts = resolveNow(now);
    const boss = state.boss;
    const prevCount = state.participants.size;
    const entry = ensureParticipant(state, pilotId, pilotName);
    const curCount = Math.max(1, state.participants.size);

    // Dynamically scale boss HP upward as new pilots join mid-fight,
    // preserving current HP percentage so existing damage progress is kept.
    if (curCount > (boss.scaledParticipants || prevCount || 1)) {
      const newMaxHp = scaleTarget(def.boss.baseHp, curCount);
      if (newMaxHp > boss.maxHp) {
        const ratio = boss.maxHp > 0 ? boss.hp / boss.maxHp : 1;
        boss.maxHp = newMaxHp;
        boss.hp = Math.max(1, Math.round(ratio * newMaxHp));
        state.target = newMaxHp;
      }
      boss.scaledParticipants = curCount;
    }

    const applied = Math.min(boss.hp, dmg);
    boss.hp = Math.max(0, boss.hp - applied);
    entry.damage += applied;
    entry.score += Math.max(1, Math.round(applied / 10));

    const hpRatio = boss.maxHp > 0 ? boss.hp / boss.maxHp : 0;
    const phaseTransitions = [];

    // Phase 2 (<= 60% HP): Shield & escort surge
    if (boss.phase < 2 && hpRatio <= def.boss.phase2Threshold) {
      boss.phase = 2;
      boss.shieldActive = true;
      const info = {
        sectorId,
        metaId: def.metaId,
        stage: META_STAGES.BOSS,
        prevStage: META_STAGES.BOSS,
        bossPhase: 2,
        shieldActive: true,
        enraged: false,
        escortSurge: true,
        callout: def.boss.phase2Callout,
        reason: 'boss_phase_2',
        now: ts,
        snapshot: sectorSnapshot(sectorId, ts),
      };
      phaseTransitions.push(info);
      emitPhaseChange(info);
    }

    // Phase 3 (<= 25% HP): Enrage (drops shield barrier, enters full enrage)
    if (boss.phase < 3 && hpRatio <= def.boss.phase3Threshold) {
      boss.phase = 3;
      boss.shieldActive = false;
      boss.enraged = true;
      const info = {
        sectorId,
        metaId: def.metaId,
        stage: META_STAGES.BOSS,
        prevStage: META_STAGES.BOSS,
        bossPhase: 3,
        shieldActive: false,
        enraged: true,
        callout: def.boss.phase3Callout,
        reason: 'boss_phase_3_enrage',
        now: ts,
        snapshot: sectorSnapshot(sectorId, ts),
      };
      phaseTransitions.push(info);
      emitPhaseChange(info);
    }

    if (boss.hp <= 0) {
      const { completion, snapshot } = settleBossVictory(state, def, ts);
      return {
        ok: true,
        sectorId,
        damageApplied: applied,
        defeated: true,
        bossHp: 0,
        bossPhase: 3,
        phaseTransitions,
        completion,
        snapshot,
      };
    }

    return {
      ok: true,
      sectorId,
      damageApplied: applied,
      defeated: false,
      bossHp: boss.hp,
      bossMaxHp: boss.maxHp,
      bossPhase: boss.phase,
      shieldActive: boss.shieldActive,
      enraged: boss.enraged,
      phaseTransitions,
      snapshot: sectorSnapshot(sectorId, ts),
    };
  }

  function tick(now) {
    const ts = resolveNow(now);
    const expired = [];
    const cooldownCleared = [];
    const started = [];

    // 1. Expire stalled active metas & advance finished cooldowns
    for (const sectorId of META_SECTOR_IDS) {
      const state = states.get(sectorId);
      const def = META_DEFINITIONS[sectorId];

      if (
        state.stage >= META_STAGES.ASSAULT &&
        state.stage <= META_STAGES.BOSS &&
        state.endsAt != null &&
        ts >= state.endsAt
      ) {
        const prevStage = state.stage;
        state.stage = META_STAGES.COOLDOWN;
        state.boss = null;
        state.progress = 0;
        state.target = 0;
        state.endsAt = null;
        state.nextStartAt = ts + def.timings.cooldownMs;
        state.lastOutcome = 'expired';
        expired.push(sectorId);

        emitPhaseChange({
          sectorId,
          metaId: def.metaId,
          prevStage,
          stage: META_STAGES.COOLDOWN,
          stageName: STAGE_LABELS[META_STAGES.COOLDOWN],
          reason: 'expired',
          now: ts,
          snapshot: sectorSnapshot(sectorId, ts),
        });
      } else if (state.stage === META_STAGES.COOLDOWN && state.nextStartAt != null && ts >= state.nextStartAt) {
        state.stage = META_STAGES.PREP;
        state.nextStartAt = ts + def.timings.prepDurationMs;
        cooldownCleared.push(sectorId);

        emitPhaseChange({
          sectorId,
          metaId: def.metaId,
          prevStage: META_STAGES.COOLDOWN,
          stage: META_STAGES.PREP,
          stageName: STAGE_LABELS[META_STAGES.PREP],
          reason: 'cooldown_complete',
          now: ts,
          snapshot: sectorSnapshot(sectorId, ts),
        });
      }
    }

    // 2. Auto-rotate active metas across sectors up to maxConcurrentMetas
    let activeCount = 0;
    const readyCandidates = [];
    for (const sectorId of META_SECTOR_IDS) {
      const state = states.get(sectorId);
      if (state.stage >= META_STAGES.ASSAULT && state.stage <= META_STAGES.BOSS) {
        activeCount += 1;
      } else if (state.stage === META_STAGES.PREP && state.nextStartAt != null && ts >= state.nextStartAt) {
        readyCandidates.push(state);
      }
    }

    // Prefer sectors that have waited longest / ran least recently
    readyCandidates.sort((a, b) => {
      const aLast = a.lastStartedAt == null ? -Infinity : a.lastStartedAt;
      const bLast = b.lastStartedAt == null ? -Infinity : b.lastStartedAt;
      if (aLast !== bLast) return aLast - bLast;
      return a.nextStartAt - b.nextStartAt;
    });

    for (const candidate of readyCandidates) {
      if (activeCount >= maxConcurrentMetas) break;
      startMeta(candidate.sectorId, ts);
      started.push(candidate.sectorId);
      activeCount += 1;
    }

    return {
      now: ts,
      activeCount,
      expired,
      cooldownCleared,
      started,
    };
  }

  return {
    startMeta,
    recordContribution,
    damageBoss,
    tick,
    sectorSnapshot,
    globalSnapshot,
    getState: getSectorState,
  };
}

module.exports = {
  META_STAGES,
  META_SECTOR_IDS,
  META_DEFINITIONS,
  BOSS_PHASE_THRESHOLDS,
  scaleTarget,
  createMetaDirector,
};
