'use strict';

// Update 3: Dynamic Sector World Events & Co-op Boss Director
// Pure CommonJS, zero external dependencies (Node.js v20+ compatible).

const { randomUUID } = require('node:crypto');

const VALID_SECTORS = Object.freeze(['haven', 'drift', 'rim']);

const EVENT_ARCHETYPES = Object.freeze({
  'dreadnought-incursion': Object.freeze({
    id: 'dreadnought-incursion',
    name: 'Dreadnought Incursion',
    bossName: 'Crimson Sovereign',
    description:
      'A hostile capital dreadnought has warped into the sector. Break its shields, survive escort waves, and destroy its hull.',
    allowedSectors: Object.freeze(['drift', 'rim']),
    durationMs: 15 * 60 * 1000,
    tierThresholds: Object.freeze({ bronze: 1000, silver: 4000, gold: 9000 }),
    baseRewards: Object.freeze({
      participant: { credits: 600, novaTokens: 1, materials: { scrap: 6 } },
      bronze: { credits: 1800, novaTokens: 2, materials: { scrap: 12, circuitry: 4 } },
      silver: { credits: 4200, novaTokens: 4, materials: { circuitry: 10, core: 2 } },
      gold: { credits: 8500, novaTokens: 8, materials: { core: 4, hcore: 1, lattice: 2 } },
    }),
    podiumBonus: Object.freeze([
      { credits: 2500, novaTokens: 3 },
      { credits: 1500, novaTokens: 2 },
      { credits: 800, novaTokens: 1 },
    ]),
  }),

  'rich-vein-storm': Object.freeze({
    id: 'rich-vein-storm',
    name: 'Rich Vein Storm',
    description:
      'A super-rich asteroid cluster has drifted into the sector. Mining yield is boosted by +50% for the duration of the surge.',
    allowedSectors: Object.freeze(['haven', 'drift']),
    durationMs: 12 * 60 * 1000,
    bonusYieldPct: 50,
    miningYieldMultiplier: 1.5,
    communityGoal: 600,
    tierThresholds: Object.freeze({ bronze: 40, silver: 120, gold: 250 }),
    baseRewards: Object.freeze({
      participant: { credits: 350, novaTokens: 1, materials: { ferrite: 10 } },
      bronze: { credits: 1100, novaTokens: 2, materials: { ferrite: 20, lumen: 10 } },
      silver: { credits: 2600, novaTokens: 3, materials: { lumen: 20, pyrene: 12, plate: 3 } },
      gold: { credits: 5200, novaTokens: 6, materials: { pyrene: 25, lens: 4, charge: 3 } },
    }),
    podiumBonus: Object.freeze([
      { credits: 1500, novaTokens: 2 },
      { credits: 900, novaTokens: 1 },
      { credits: 450, novaTokens: 1 },
    ]),
  }),

  'cloud-migration': Object.freeze({
    id: 'cloud-migration',
    name: 'Exotic Cloud Migration',
    description:
      'Migrating exotic gas clouds have flooded the sector, sharply boosting rare and legendary creature bite rates.',
    allowedSectors: Object.freeze(['haven', 'drift']),
    durationMs: 12 * 60 * 1000,
    rareBiteMultiplier: 2.5,
    legendaryBiteMultiplier: 3.0,
    biteRateBonusPct: 40,
    communityGoal: 800,
    tierThresholds: Object.freeze({ bronze: 50, silver: 150, gold: 320 }),
    baseRewards: Object.freeze({
      participant: { credits: 350, novaTokens: 1, materials: { lumen: 6 } },
      bronze: { credits: 1200, novaTokens: 2, materials: { lumen: 14, circuitry: 4 } },
      silver: { credits: 2800, novaTokens: 3, materials: { pyrene: 14, lens: 3 } },
      gold: { credits: 5400, novaTokens: 6, materials: { qubite: 8, prism: 1, lens: 5 } },
    }),
    podiumBonus: Object.freeze([
      { credits: 1600, novaTokens: 2 },
      { credits: 950, novaTokens: 1 },
      { credits: 500, novaTokens: 1 },
    ]),
  }),

  'derelict-raid': Object.freeze({
    id: 'derelict-raid',
    name: 'Capital Derelict Raid',
    description:
      'A high-value capital wreck has surfaced with intact vaults. Breach its bulkheads and decrypt its cores for escalating salvage bonuses.',
    allowedSectors: Object.freeze(['drift', 'rim']),
    durationMs: 14 * 60 * 1000,
    stages: Object.freeze([
      Object.freeze({
        stage: 1,
        id: 'perimeter-breach',
        name: 'Perimeter Breach',
        thresholdPct: 0,
        salvageBonusMultiplier: 1.25,
      }),
      Object.freeze({
        stage: 2,
        id: 'core-decryption',
        name: 'Core Decryption',
        thresholdPct: 33,
        salvageBonusMultiplier: 1.6,
      }),
      Object.freeze({
        stage: 3,
        id: 'vault-extraction',
        name: 'Vault Extraction',
        thresholdPct: 66,
        salvageBonusMultiplier: 2.0,
      }),
    ]),
    totalProgressRequired: 300,
    tierThresholds: Object.freeze({ bronze: 30, silver: 90, gold: 180 }),
    baseRewards: Object.freeze({
      participant: { credits: 500, novaTokens: 1, materials: { scrap: 8 } },
      bronze: { credits: 1600, novaTokens: 2, materials: { scrap: 15, circuitry: 6 } },
      silver: { credits: 3600, novaTokens: 4, materials: { circuitry: 12, core: 2, plate: 4 } },
      gold: { credits: 7200, novaTokens: 7, materials: { core: 4, lattice: 2, charge: 4 } },
    }),
    podiumBonus: Object.freeze([
      { credits: 2000, novaTokens: 3 },
      { credits: 1200, novaTokens: 2 },
      { credits: 650, novaTokens: 1 },
    ]),
  }),
});

const CATCH_RARITY_POINTS = Object.freeze({
  common: 10,
  uncommon: 25,
  rare: 60,
  legendary: 150,
});

const DEFAULT_MODIFIERS = Object.freeze({
  miningYieldMultiplier: 1.0,
  bonusYieldPct: 0,
  rareBiteMultiplier: 1.0,
  legendaryBiteMultiplier: 1.0,
  biteRateBonusPct: 0,
  salvageBonusMultiplier: 1.0,
});

function cloneMaterials(mats) {
  const out = {};
  if (!mats) return out;
  for (const [k, v] of Object.entries(mats)) {
    if (v > 0) out[k] = v;
  }
  return out;
}

function mergeMaterials(target, extra, scale = 1) {
  if (!extra) return target;
  for (const [k, v] of Object.entries(extra)) {
    const qty = Math.max(0, Math.round(v * scale));
    if (qty > 0) target[k] = (target[k] || 0) + qty;
  }
  return target;
}

function makeBossState(sector, opts = {}) {
  const rimScale = sector === 'rim' ? 1.25 : 1.0;
  const maxShield = Math.round((opts.maxShield || 12000) * rimScale);
  const maxHull = Math.round((opts.maxHull || 24000) * rimScale);
  return {
    name: opts.bossName || EVENT_ARCHETYPES['dreadnought-incursion'].bossName,
    maxShield,
    shield: maxShield,
    maxHull,
    hull: maxHull,
    phase: 1,
    phaseId: 'shield-assault',
    enraged: false,
    escortWaves: [],
    triggeredWaveIds: new Set(),
    defeated: false,
  };
}

function serializeBoss(boss) {
  if (!boss) return null;
  return {
    name: boss.name,
    shield: boss.shield,
    maxShield: boss.maxShield,
    shieldPct: boss.maxShield > 0 ? Math.round((boss.shield / boss.maxShield) * 1000) / 10 : 0,
    hull: boss.hull,
    maxHull: boss.maxHull,
    hullPct: boss.maxHull > 0 ? Math.round((boss.hull / boss.maxHull) * 1000) / 10 : 0,
    phase: boss.phase,
    phaseId: boss.phaseId,
    enraged: boss.enraged,
    escortWavesTriggered: boss.escortWaves.length,
    escortWaves: boss.escortWaves.map(w => ({ ...w })),
    defeated: boss.defeated,
  };
}

class WorldEventDirector {
  constructor(options = {}) {
    this._now = typeof options.now === 'function' ? options.now : () => Date.now();
    this._rng = typeof options.rng === 'function' ? options.rng : () => Math.random();
    this._maxPerSector = Number.isInteger(options.maxPerSector) && options.maxPerSector > 0 ? options.maxPerSector : 1;
    this._maxGlobal = Number.isInteger(options.maxGlobal) && options.maxGlobal > 0 ? options.maxGlobal : 3;
    this._autoSpawn = options.autoSpawn === true;
    this._spawnCooldownMs = Number.isFinite(options.spawnCooldownMs) ? options.spawnCooldownMs : 5 * 60 * 1000;
    this._historyLimit = Number.isInteger(options.historyLimit) && options.historyLimit > 0 ? options.historyLimit : 25;

    this._onEventStarted = typeof options.onEventStarted === 'function' ? options.onEventStarted : null;
    this._onEventCompleted = typeof options.onEventCompleted === 'function' ? options.onEventCompleted : null;
    this._onPhaseChanged = typeof options.onPhaseChanged === 'function' ? options.onPhaseChanged : null;

    /** @type {Map<string, object>} */
    this._activeEvents = new Map();
    /** @type {Map<string, object>} */
    this._completedEvents = new Map();
    /** @type {string[]} */
    this._historyOrder = [];
    /** @type {Map<string, number>} */
    this._sectorLastEndedAt = new Map();
  }

  /**
   * Spawn a new live world event in a sector.
   */
  spawnEvent(archetypeId, sector, opts = {}) {
    const def = EVENT_ARCHETYPES[archetypeId];
    if (!def) {
      return { ok: false, error: `Unknown event archetype: ${archetypeId}` };
    }
    if (!VALID_SECTORS.includes(sector)) {
      return { ok: false, error: `Invalid sector: ${sector}` };
    }
    if (!def.allowedSectors.includes(sector)) {
      return { ok: false, error: `Event ${archetypeId} is not allowed in sector ${sector}` };
    }
    if (this._activeEvents.size >= this._maxGlobal) {
      return { ok: false, error: 'Maximum global active world events reached' };
    }
    const sectorCount = this.getActiveEventsForSector(sector).length;
    if (sectorCount >= this._maxPerSector) {
      return { ok: false, error: `Sector ${sector} already has the maximum number of active events` };
    }

    const now = this._now();
    const durationMs =
      Number.isFinite(opts.durationMs) && opts.durationMs > 0 ? Math.floor(opts.durationMs) : def.durationMs;
    const id = opts.id || `evt_${randomUUID()}`;

    const event = {
      id,
      archetype: archetypeId,
      name: def.name,
      description: def.description,
      sector,
      status: 'active',
      outcome: null,
      startedAt: now,
      endsAt: now + durationMs,
      endedAt: null,
      durationMs,
      contributions: new Map(),
      totalProgress: 0,
      communityGoal: Number.isFinite(opts.communityGoal)
        ? opts.communityGoal
        : def.communityGoal || def.totalProgressRequired || null,
      boss: archetypeId === 'dreadnought-incursion' ? makeBossState(sector, opts) : null,
      raid:
        archetypeId === 'derelict-raid'
          ? {
              stage: 1,
              stageId: def.stages[0].id,
              stageName: def.stages[0].name,
              salvageBonusMultiplier: def.stages[0].salvageBonusMultiplier,
              progress: 0,
              required: Number.isFinite(opts.totalProgressRequired)
                ? opts.totalProgressRequired
                : def.totalProgressRequired,
              completedStages: [],
            }
          : null,
      payouts: new Map(),
      claimedBy: new Set(),
    };

    this._activeEvents.set(id, event);
    if (this._onEventStarted) {
      this._onEventStarted(this._serializeEvent(event, now));
    }
    return { ok: true, event: this._serializeEvent(event, now) };
  }

  getActiveEventsForSector(sector) {
    const list = [];
    for (const evt of this._activeEvents.values()) {
      if (evt.sector === sector && evt.status === 'active') list.push(evt);
    }
    return list;
  }

  getEvent(eventId) {
    return this._activeEvents.get(eventId) || this._completedEvents.get(eventId) || null;
  }

  /**
   * Returns active gameplay modifiers for a sector (mining yield, fishing rarity, salvage bonus).
   */
  getSectorModifiers(sector) {
    const mods = { ...DEFAULT_MODIFIERS };
    for (const evt of this.getActiveEventsForSector(sector)) {
      const def = EVENT_ARCHETYPES[evt.archetype];
      if (evt.archetype === 'rich-vein-storm') {
        mods.miningYieldMultiplier = Math.max(mods.miningYieldMultiplier, def.miningYieldMultiplier);
        mods.bonusYieldPct = Math.max(mods.bonusYieldPct, def.bonusYieldPct);
      } else if (evt.archetype === 'cloud-migration') {
        mods.rareBiteMultiplier = Math.max(mods.rareBiteMultiplier, def.rareBiteMultiplier);
        mods.legendaryBiteMultiplier = Math.max(mods.legendaryBiteMultiplier, def.legendaryBiteMultiplier);
        mods.biteRateBonusPct = Math.max(mods.biteRateBonusPct, def.biteRateBonusPct);
      } else if (evt.archetype === 'derelict-raid' && evt.raid) {
        mods.salvageBonusMultiplier = Math.max(mods.salvageBonusMultiplier, evt.raid.salvageBonusMultiplier);
      }
    }
    return mods;
  }

  /**
   * Record contribution for a pilot on any active event.
   * For dreadnought-incursion, use recordBossDamage / recordEscortKill (or pass meta.type).
   */
  recordContribution(eventId, pilotId, pilotName, amount, meta = {}) {
    const evt = this._activeEvents.get(eventId);
    if (!evt || evt.status !== 'active') {
      return { ok: false, error: 'Event is not active' };
    }
    if (!pilotId || typeof pilotId !== 'string') {
      return { ok: false, error: 'Valid pilotId is required' };
    }
    const now = this._now();
    if (now >= evt.endsAt) {
      this._finishEvent(evt, 'expired', now);
      return { ok: false, error: 'Event has expired' };
    }

    let scoreDelta = Number(amount);
    if (evt.archetype === 'cloud-migration' && meta.rarity && Object.hasOwn(CATCH_RARITY_POINTS, meta.rarity)) {
      const count = Number.isFinite(scoreDelta) && scoreDelta > 0 ? scoreDelta : 1;
      scoreDelta = CATCH_RARITY_POINTS[meta.rarity] * count;
    }

    if (!Number.isFinite(scoreDelta) || scoreDelta <= 0) {
      return { ok: false, error: 'Contribution amount must be a positive number' };
    }
    scoreDelta = Math.round(scoreDelta);

    const entry = this._addPilotScore(evt, pilotId, pilotName, scoreDelta, meta.kind || evt.archetype, now);
    let phaseChanged = null;
    let completed = false;

    if (evt.archetype === 'rich-vein-storm' || evt.archetype === 'cloud-migration') {
      evt.totalProgress += scoreDelta;
      if (evt.communityGoal && evt.totalProgress >= evt.communityGoal) {
        this._finishEvent(evt, 'success', now);
        completed = true;
      }
    } else if (evt.archetype === 'derelict-raid' && evt.raid) {
      evt.raid.progress = Math.min(evt.raid.required, evt.raid.progress + scoreDelta);
      evt.totalProgress = evt.raid.progress;
      phaseChanged = this._updateRaidStage(evt, now);
      if (evt.raid.progress >= evt.raid.required) {
        this._finishEvent(evt, 'success', now);
        completed = true;
      }
    }

    return {
      ok: true,
      eventId: evt.id,
      pilotScore: entry.score,
      totalProgress: evt.totalProgress,
      phaseChanged,
      completed,
      leaderboard: this.getLeaderboard(evt.id, 3),
    };
  }

  /**
   * Apply weapon damage to the Crimson Sovereign boss in a dreadnought-incursion event.
   * Handles shield-before-hull damage absorption, phase transitions, and escort wave triggers.
   */
  recordBossDamage(eventId, pilotId, pilotName, damage) {
    const evt = this._activeEvents.get(eventId);
    if (!evt || evt.status !== 'active') {
      return { ok: false, error: 'Event is not active' };
    }
    if (evt.archetype !== 'dreadnought-incursion' || !evt.boss) {
      return { ok: false, error: 'Event is not a dreadnought-incursion' };
    }
    if (!pilotId || typeof pilotId !== 'string') {
      return { ok: false, error: 'Valid pilotId is required' };
    }
    const now = this._now();
    if (now >= evt.endsAt) {
      this._finishEvent(evt, 'expired', now);
      return { ok: false, error: 'Event has expired' };
    }
    if (!Number.isFinite(damage) || damage <= 0) {
      return { ok: false, error: 'Damage must be a positive number' };
    }

    const boss = evt.boss;
    const rawDamage = Math.round(damage);
    let remaining = rawDamage;
    let shieldDamage = 0;
    let hullDamage = 0;

    if (boss.shield > 0) {
      shieldDamage = Math.min(boss.shield, remaining);
      boss.shield -= shieldDamage;
      remaining -= shieldDamage;
    }
    if (remaining > 0 && boss.hull > 0) {
      hullDamage = Math.min(boss.hull, remaining);
      boss.hull -= hullDamage;
    }

    const effectiveDamage = shieldDamage + hullDamage;
    const entry = this._addPilotScore(evt, pilotId, pilotName, effectiveDamage, 'boss-damage', now);
    evt.totalProgress += effectiveDamage;

    const transitions = this._evaluateBossPhases(evt, now);
    let completed = false;
    if (boss.hull <= 0) {
      boss.hull = 0;
      boss.defeated = true;
      this._finishEvent(evt, 'success', now);
      completed = true;
    }

    return {
      ok: true,
      eventId: evt.id,
      shieldDamage,
      hullDamage,
      effectiveDamage,
      pilotScore: entry.score,
      boss: serializeBoss(boss),
      transitions,
      completed,
      leaderboard: this.getLeaderboard(evt.id, 3),
    };
  }

  /**
   * Credit a pilot for destroying a boss escort ship during a dreadnought-incursion.
   */
  recordEscortKill(eventId, pilotId, pilotName, count = 1, pointsPerEscort = 350) {
    const evt = this._activeEvents.get(eventId);
    if (!evt || evt.status !== 'active' || evt.archetype !== 'dreadnought-incursion') {
      return { ok: false, error: 'Active dreadnought-incursion event not found' };
    }
    if (!pilotId || typeof pilotId !== 'string') {
      return { ok: false, error: 'Valid pilotId is required' };
    }
    const n = Number.isInteger(count) && count > 0 ? count : 1;
    const scoreDelta = n * Math.max(1, Math.round(pointsPerEscort));
    const now = this._now();
    const entry = this._addPilotScore(evt, pilotId, pilotName, scoreDelta, 'escort-kill', now);
    return {
      ok: true,
      eventId: evt.id,
      pilotScore: entry.score,
      leaderboard: this.getLeaderboard(evt.id, 3),
    };
  }

  _addPilotScore(evt, pilotId, pilotName, scoreDelta, kind, now) {
    let entry = evt.contributions.get(pilotId);
    if (!entry) {
      entry = {
        pilotId,
        name: pilotName || pilotId,
        score: 0,
        actions: 0,
        breakdown: {},
        lastActionAt: now,
      };
      evt.contributions.set(pilotId, entry);
    } else if (pilotName) {
      entry.name = pilotName;
    }
    entry.score += scoreDelta;
    entry.actions += 1;
    entry.breakdown[kind] = (entry.breakdown[kind] || 0) + scoreDelta;
    entry.lastActionAt = now;
    return entry;
  }

  _evaluateBossPhases(evt, now) {
    const boss = evt.boss;
    const transitions = [];
    const shieldRatio = boss.maxShield > 0 ? boss.shield / boss.maxShield : 0;
    const hullRatio = boss.maxHull > 0 ? boss.hull / boss.maxHull : 0;

    // Phase 2: Shield drops to <= 50% -> Escort Wave 1
    if (boss.phase < 2 && shieldRatio <= 0.5) {
      boss.phase = 2;
      boss.phaseId = 'shield-break';
      const wave = { wave: 1, kind: 'raider', count: 4, triggeredAt: now, reason: 'shield-50' };
      boss.escortWaves.push(wave);
      boss.triggeredWaveIds.add(1);
      const info = { phase: 2, phaseId: boss.phaseId, wave };
      transitions.push(info);
      if (this._onPhaseChanged) this._onPhaseChanged(this._serializeEvent(evt, now), info);
    }

    // Phase 3: Shield depleted -> Hull Breach + Escort Wave 2
    if (boss.phase < 3 && boss.shield <= 0) {
      boss.phase = 3;
      boss.phaseId = 'hull-breach';
      const wave = { wave: 2, kind: 'interceptor', count: 5, triggeredAt: now, reason: 'shield-broken' };
      boss.escortWaves.push(wave);
      boss.triggeredWaveIds.add(2);
      const info = { phase: 3, phaseId: boss.phaseId, wave };
      transitions.push(info);
      if (this._onPhaseChanged) this._onPhaseChanged(this._serializeEvent(evt, now), info);
    }

    // Phase 4: Hull drops to <= 50% -> Desperation + Enrage + Escort Wave 3
    if (boss.phase < 4 && hullRatio <= 0.5) {
      boss.phase = 4;
      boss.phaseId = 'desperation';
      boss.enraged = true;
      const wave = { wave: 3, kind: 'elite-raider', count: 6, triggeredAt: now, reason: 'hull-50' };
      boss.escortWaves.push(wave);
      boss.triggeredWaveIds.add(3);
      const info = { phase: 4, phaseId: boss.phaseId, enraged: true, wave };
      transitions.push(info);
      if (this._onPhaseChanged) this._onPhaseChanged(this._serializeEvent(evt, now), info);
    }

    return transitions;
  }

  _updateRaidStage(evt, now) {
    const def = EVENT_ARCHETYPES['derelict-raid'];
    const raid = evt.raid;
    const pct = raid.required > 0 ? (raid.progress / raid.required) * 100 : 100;
    let newStage = def.stages[0];
    for (const s of def.stages) {
      if (pct >= s.thresholdPct) newStage = s;
    }
    if (newStage.stage > raid.stage) {
      for (let st = raid.stage; st < newStage.stage; st++) {
        if (!raid.completedStages.includes(st)) raid.completedStages.push(st);
      }
      raid.stage = newStage.stage;
      raid.stageId = newStage.id;
      raid.stageName = newStage.name;
      raid.salvageBonusMultiplier = newStage.salvageBonusMultiplier;
      const info = {
        stage: raid.stage,
        stageId: raid.stageId,
        stageName: raid.stageName,
        salvageBonusMultiplier: raid.salvageBonusMultiplier,
      };
      if (this._onPhaseChanged) this._onPhaseChanged(this._serializeEvent(evt, now), info);
      return info;
    }
    return null;
  }

  /**
   * Returns sorted leaderboard for an active or completed event.
   */
  getLeaderboard(eventId, limit = 3) {
    const evt = this.getEvent(eventId);
    if (!evt) return [];
    const sorted = Array.from(evt.contributions.values()).sort((a, b) => {
      if (b.score !== a.score) return b.score - a.score;
      if (a.lastActionAt !== b.lastActionAt) return a.lastActionAt - b.lastActionAt;
      return a.pilotId.localeCompare(b.pilotId);
    });
    const max = Number.isInteger(limit) && limit > 0 ? limit : sorted.length;
    return sorted.slice(0, max).map((entry, idx) => ({
      rank: idx + 1,
      pilotId: entry.pilotId,
      name: entry.name,
      score: entry.score,
      actions: entry.actions,
      tier: this._resolveTier(evt, entry.score),
    }));
  }

  _resolveTier(evt, score) {
    const t = EVENT_ARCHETYPES[evt.archetype].tierThresholds;
    if (score >= t.gold) return 'gold';
    if (score >= t.silver) return 'silver';
    if (score >= t.bronze) return 'bronze';
    return 'participant';
  }

  _computePayouts(evt, outcome) {
    const def = EVENT_ARCHETYPES[evt.archetype];
    const leaderboard = this.getLeaderboard(evt.id, evt.contributions.size || 1);
    const payouts = new Map();

    // Scale factor: full payout on success; for timed resource events (vein storm / cloud migration)
    // timer expiry still pays 100% of earned tiers, while incomplete boss/raid pays 50% consolation.
    const timedHarvestEvent = evt.archetype === 'rich-vein-storm' || evt.archetype === 'cloud-migration';
    const outcomeScale = outcome === 'success' || timedHarvestEvent ? 1.0 : 0.5;
    const communityBonusScale = timedHarvestEvent && outcome === 'success' ? 1.25 : 1.0;
    const raidStageScale = evt.archetype === 'derelict-raid' && evt.raid ? evt.raid.salvageBonusMultiplier : 1.0;

    for (const row of leaderboard) {
      if (row.score <= 0) continue;
      const base = def.baseRewards[row.tier] || def.baseRewards.participant;
      let credits = Math.round(base.credits * outcomeScale * communityBonusScale);
      let novaTokens = Math.max(1, Math.round(base.novaTokens * outcomeScale));
      const materials = {};
      mergeMaterials(materials, base.materials, outcomeScale * raidStageScale);

      // Top-3 podium bonus on successful or completed harvest events
      if ((outcome === 'success' || timedHarvestEvent) && row.rank >= 1 && row.rank <= 3) {
        const bonus = def.podiumBonus[row.rank - 1];
        if (bonus) {
          credits += bonus.credits;
          novaTokens += bonus.novaTokens;
        }
      }

      payouts.set(row.pilotId, {
        eventId: evt.id,
        archetype: evt.archetype,
        sector: evt.sector,
        pilotId: row.pilotId,
        name: row.name,
        rank: row.rank,
        score: row.score,
        tier: row.tier,
        credits,
        novaTokens,
        materials: cloneMaterials(materials),
        claimed: false,
      });
    }

    return payouts;
  }

  _finishEvent(evt, outcome, now) {
    if (evt.status !== 'active') return;
    evt.status = 'completed';
    evt.outcome = outcome;
    evt.endedAt = now;
    if (evt.archetype === 'derelict-raid' && evt.raid && outcome === 'success') {
      if (!evt.raid.completedStages.includes(3)) evt.raid.completedStages.push(3);
    }

    evt.payouts = this._computePayouts(evt, outcome);
    this._activeEvents.delete(evt.id);
    this._completedEvents.set(evt.id, evt);
    this._historyOrder.unshift(evt.id);
    this._sectorLastEndedAt.set(evt.sector, now);

    while (this._historyOrder.length > this._historyLimit) {
      const oldest = this._historyOrder.pop();
      this._completedEvents.delete(oldest);
    }

    if (this._onEventCompleted) {
      this._onEventCompleted(
        this._serializeEvent(evt, now),
        Array.from(evt.payouts.values()).map(p => ({ ...p, materials: cloneMaterials(p.materials) })),
      );
    }
  }

  /**
   * Retrieve calculated payouts for a completed event.
   */
  getPayouts(eventId) {
    const evt = this._completedEvents.get(eventId);
    if (!evt) return [];
    return Array.from(evt.payouts.values()).map(p => ({
      ...p,
      materials: cloneMaterials(p.materials),
    }));
  }

  /**
   * Idempotently claim a pilot's reward for a completed event.
   */
  claimReward(eventId, pilotId) {
    const evt = this._completedEvents.get(eventId);
    if (!evt) return { ok: false, error: 'Completed event not found' };
    const payout = evt.payouts.get(pilotId);
    if (!payout) return { ok: false, error: 'No reward available for this pilot' };
    if (evt.claimedBy.has(pilotId) || payout.claimed) {
      return { ok: false, error: 'Reward already claimed' };
    }
    evt.claimedBy.add(pilotId);
    payout.claimed = true;
    return {
      ok: true,
      payout: { ...payout, materials: cloneMaterials(payout.materials) },
    };
  }

  /**
   * Advance timers, expire ended events, and optionally auto-spawn new events.
   */
  tick(nowOverride) {
    const now = Number.isFinite(nowOverride) ? nowOverride : this._now();
    const ended = [];

    for (const evt of Array.from(this._activeEvents.values())) {
      if (now >= evt.endsAt) {
        const timedHarvest = evt.archetype === 'rich-vein-storm' || evt.archetype === 'cloud-migration';
        const outcome = timedHarvest ? 'completed' : 'expired';
        this._finishEvent(evt, outcome, now);
        ended.push(evt.id);
      }
    }

    const spawned = [];
    if (this._autoSpawn && this._activeEvents.size < this._maxGlobal) {
      for (const sector of VALID_SECTORS) {
        if (this._activeEvents.size >= this._maxGlobal) break;
        if (this.getActiveEventsForSector(sector).length >= this._maxPerSector) continue;
        const lastEnd = this._sectorLastEndedAt.get(sector) || 0;
        if (lastEnd > 0 && now - lastEnd < this._spawnCooldownMs) continue;

        const eligible = Object.values(EVENT_ARCHETYPES).filter(a => a.allowedSectors.includes(sector));
        if (eligible.length === 0) continue;
        const pick = eligible[Math.floor(this._rng() * eligible.length) % eligible.length];
        const res = this.spawnEvent(pick.id, sector);
        if (res.ok) spawned.push(res.event.id);
      }
    }

    return { now, ended, spawned };
  }

  _serializeEvent(evt, now, pilotId = null) {
    const remainingMs = evt.status === 'active' ? Math.max(0, evt.endsAt - now) : 0;
    const def = EVENT_ARCHETYPES[evt.archetype];
    const snapshot = {
      id: evt.id,
      archetype: evt.archetype,
      name: evt.name,
      description: evt.description,
      sector: evt.sector,
      status: evt.status,
      outcome: evt.outcome,
      startedAt: evt.startedAt,
      endsAt: evt.endsAt,
      endedAt: evt.endedAt,
      remainingMs,
      totalProgress: evt.totalProgress,
      communityGoal: evt.communityGoal,
      participantCount: evt.contributions.size,
      leaderboard: this.getLeaderboard(evt.id, 3),
      tierThresholds: { ...def.tierThresholds },
    };

    if (evt.boss) {
      snapshot.boss = serializeBoss(evt.boss);
    }
    if (evt.raid) {
      snapshot.raid = {
        stage: evt.raid.stage,
        stageId: evt.raid.stageId,
        stageName: evt.raid.stageName,
        salvageBonusMultiplier: evt.raid.salvageBonusMultiplier,
        progress: evt.raid.progress,
        required: evt.raid.required,
        progressPct: evt.raid.required > 0 ? Math.round((evt.raid.progress / evt.raid.required) * 1000) / 10 : 0,
        completedStages: evt.raid.completedStages.slice(),
      };
    }
    if (evt.archetype === 'rich-vein-storm') {
      snapshot.modifiers = {
        miningYieldMultiplier: def.miningYieldMultiplier,
        bonusYieldPct: def.bonusYieldPct,
      };
    } else if (evt.archetype === 'cloud-migration') {
      snapshot.modifiers = {
        rareBiteMultiplier: def.rareBiteMultiplier,
        legendaryBiteMultiplier: def.legendaryBiteMultiplier,
        biteRateBonusPct: def.biteRateBonusPct,
      };
    } else if (evt.archetype === 'derelict-raid' && evt.raid) {
      snapshot.modifiers = {
        salvageBonusMultiplier: evt.raid.salvageBonusMultiplier,
      };
    }

    if (pilotId) {
      const me = evt.contributions.get(pilotId);
      snapshot.myContribution = me
        ? {
            score: me.score,
            actions: me.actions,
            tier: this._resolveTier(evt, me.score),
          }
        : { score: 0, actions: 0, tier: null };
    }

    return snapshot;
  }

  /**
   * Wire snapshot for a specific sector.
   */
  snapshotForSector(sector, opts = {}) {
    const now = Number.isFinite(opts.now) ? opts.now : this._now();
    const pilotId = opts.pilotId || null;
    const events = this.getActiveEventsForSector(sector).map(evt => this._serializeEvent(evt, now, pilotId));
    return {
      sector,
      timestamp: now,
      activeCount: events.length,
      modifiers: this.getSectorModifiers(sector),
      events,
    };
  }

  /**
   * Global wire snapshot across haven, drift, and rim.
   */
  snapshotGlobal(opts = {}) {
    const now = Number.isFinite(opts.now) ? opts.now : this._now();
    const pilotId = opts.pilotId || null;
    const historyLimit = Number.isInteger(opts.historyLimit) ? opts.historyLimit : 5;

    const sectors = {};
    const activeEvents = [];
    for (const sector of VALID_SECTORS) {
      const sectorEvents = this.getActiveEventsForSector(sector).map(evt => this._serializeEvent(evt, now, pilotId));
      sectors[sector] = {
        activeCount: sectorEvents.length,
        modifiers: this.getSectorModifiers(sector),
        events: sectorEvents,
      };
      activeEvents.push(...sectorEvents);
    }

    const recentCompleted = this._historyOrder.slice(0, historyLimit).map(id => {
      const evt = this._completedEvents.get(id);
      return this._serializeEvent(evt, now, pilotId);
    });

    return {
      timestamp: now,
      activeCount: activeEvents.length,
      sectors,
      activeEvents,
      recentCompleted,
    };
  }
}

function createWorldEventDirector(options) {
  return new WorldEventDirector(options);
}

module.exports = {
  VALID_SECTORS,
  EVENT_ARCHETYPES,
  CATCH_RARITY_POINTS,
  WorldEventDirector,
  createWorldEventDirector,
};
