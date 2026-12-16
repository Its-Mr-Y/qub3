'use strict';

/**
 * QUB3 Phase 3 — WvW Frontier Zone: "The Crucible" (Sector `crucible`)
 * Pure CommonJS, zero external dependencies (Node.js v20+ compatible).
 *
 * Dedicated persistent 2-Team PvPvE Warfront with auto-balanced team assignment
 * (completely decoupled from Guilds):
 * - Solaris Vanguard (#3cf0ff)
 * - Obsidian Syndicate (#ff4db8)
 *
 * Entering pilots are auto-assigned to whichever side has fewer active players
 * (random tie-break), with optional `partyId` cohesion to keep grouped parties
 * together on the same side. All Warfront XP & rewards accrue to the pilot's
 * personal 10-tier Warfront Reward Track.
 */

const SECTOR_ID = 'crucible';
const ASSIGNMENT_MODE = 'auto-balanced';

const SECTOR_META = Object.freeze({
  id: SECTOR_ID,
  name: 'The Crucible',
  subtitle: 'Persistent 2-Team Auto-Balanced PvPvE Warfront',
  description:
    'Contested frontier warfront where Team Solaris Vanguard and Team Obsidian Syndicate clash over Keeps, Supply Depots, and the Central Spire.',
  pvp: true,
  pve: true,
  wvw: true,
  safe: false,
  security: 0.0,
  securityBand: 'warfront',
  threat: 'extreme',
  color: '#ff4db8',
  coords: Object.freeze({ x: 0, y: 36, z: 92 }),
});

const FACTIONS = Object.freeze({
  solaris: Object.freeze({
    id: 'solaris',
    name: 'Solaris Vanguard',
    shortName: 'Solaris',
    color: '#3cf0ff',
    motto: 'Light breaks every blockade.',
  }),
  obsidian: Object.freeze({
    id: 'obsidian',
    name: 'Obsidian Syndicate',
    shortName: 'Obsidian',
    color: '#ff4db8',
    motto: 'Control the lanes, own the war.',
  }),
});

const FACTION_IDS = Object.freeze(Object.keys(FACTIONS));

const OBJECTIVES = Object.freeze({
  north_bastion: Object.freeze({
    id: 'north_bastion',
    name: 'North Bastion',
    type: 'keep',
    typeLabel: 'Keep',
    ptsPerTick: 15,
    capturePoints: 25,
    captureXp: 150,
    maxFortification: 3,
    coords: Object.freeze({ x: 0, y: 12, z: -260 }),
  }),
  south_citadel: Object.freeze({
    id: 'south_citadel',
    name: 'South Citadel',
    type: 'keep',
    typeLabel: 'Keep',
    ptsPerTick: 15,
    capturePoints: 25,
    captureXp: 150,
    maxFortification: 3,
    coords: Object.freeze({ x: 0, y: -12, z: 260 }),
  }),
  central_spire: Object.freeze({
    id: 'central_spire',
    name: 'Central Spire',
    type: 'grand_keep',
    typeLabel: 'Grand Keep',
    ptsPerTick: 25,
    capturePoints: 40,
    captureXp: 250,
    maxFortification: 5,
    coords: Object.freeze({ x: 0, y: 24, z: 0 }),
  }),
  alpha_refinery: Object.freeze({
    id: 'alpha_refinery',
    name: 'Alpha Refinery',
    type: 'supply_depot',
    typeLabel: 'Supply Depot',
    ptsPerTick: 8,
    capturePoints: 15,
    captureXp: 100,
    maxFortification: 1,
    coords: Object.freeze({ x: -240, y: 0, z: -60 }),
  }),
  beta_relay: Object.freeze({
    id: 'beta_relay',
    name: 'Beta Relay',
    type: 'supply_depot',
    typeLabel: 'Supply Depot',
    ptsPerTick: 8,
    capturePoints: 15,
    captureXp: 100,
    maxFortification: 1,
    coords: Object.freeze({ x: 240, y: 0, z: 60 }),
  }),
});

const OBJECTIVE_IDS = Object.freeze(Object.keys(OBJECTIVES));

const REWARD_TRACK = Object.freeze([
  Object.freeze({
    tier: 1,
    xpRequired: 250,
    label: 'Skirmish Recruit Crate',
    credits: 1500,
    novaTokens: 2,
    gearBox: null,
    title: 'Crucible Recruit',
  }),
  Object.freeze({
    tier: 2,
    xpRequired: 600,
    label: 'Warfront Supply Cache',
    credits: 2500,
    novaTokens: 3,
    gearBox: Object.freeze({ rarity: 'exotic', count: 1, label: 'Exotic Warfront Gear Box' }),
    title: null,
  }),
  Object.freeze({
    tier: 3,
    xpRequired: 1000,
    label: 'Vanguard Stipend',
    credits: 3500,
    novaTokens: 4,
    gearBox: null,
    title: null,
  }),
  Object.freeze({
    tier: 4,
    xpRequired: 1500,
    label: 'Exotic Armory Box',
    credits: 4500,
    novaTokens: 5,
    gearBox: Object.freeze({ rarity: 'exotic', count: 1, label: 'Exotic Warfront Gear Box' }),
    title: 'Frontline Corsair',
  }),
  Object.freeze({
    tier: 5,
    xpRequired: 2000,
    label: 'Keepbreaker Chest',
    credits: 6000,
    novaTokens: 6,
    gearBox: Object.freeze({ rarity: 'exotic', count: 1, label: 'Exotic Warfront Gear Box' }),
    title: null,
  }),
  Object.freeze({
    tier: 6,
    xpRequired: 2600,
    label: 'Ascended Warchest',
    credits: 7500,
    novaTokens: 8,
    gearBox: Object.freeze({ rarity: 'ascended', count: 1, label: 'Ascended Warfront Gear Box' }),
    title: null,
  }),
  Object.freeze({
    tier: 7,
    xpRequired: 3200,
    label: 'Siege Commander Cache',
    credits: 9000,
    novaTokens: 10,
    gearBox: Object.freeze({ rarity: 'exotic', count: 2, label: 'Twin Exotic Gear Boxes' }),
    title: 'Spire Siegebreaker',
  }),
  Object.freeze({
    tier: 8,
    xpRequired: 3800,
    label: 'Ascended Arsenal Box',
    credits: 11000,
    novaTokens: 12,
    gearBox: Object.freeze({ rarity: 'ascended', count: 1, label: 'Ascended Warfront Gear Box' }),
    title: null,
  }),
  Object.freeze({
    tier: 9,
    xpRequired: 4400,
    label: 'Crucible Veteran Vault',
    credits: 14000,
    novaTokens: 15,
    gearBox: Object.freeze({ rarity: 'ascended', count: 1, label: 'Ascended Warfront Gear Box' }),
    title: 'Crucible Warlord',
  }),
  Object.freeze({
    tier: 10,
    xpRequired: 5000,
    label: 'Grand Sovereign Trove',
    credits: 20000,
    novaTokens: 25,
    gearBox: Object.freeze({ rarity: 'ascended', count: 2, label: 'Grand Ascended Warfront Cache' }),
    title: 'Sovereign of the Crucible',
  }),
]);

const DEFAULT_TICK_INTERVAL_MS = 60 * 1000; // 1 minute per skirmish scoring tick
const DEFAULT_SKIRMISH_DURATION_MS = 7 * 24 * 60 * 60 * 1000; // 7 days (weekly skirmish)
const CONVOY_SPEED_PER_SEC = 5; // 20 seconds to traverse 0..100
const CONVOY_ARRIVAL_POINTS = 20;
const CONVOY_INTERCEPT_POINTS = 35;
const CONVOY_INTERCEPT_XP = 120;
const PVP_KILL_XP = 75;
const PVP_KILL_POINTS = 10;

const SKIRMISH_STORAGE_KEY = 'wvw:skirmish';
const PILOT_STORAGE_PREFIX = 'wvw:pilot:';

function deepClone(value) {
  if (value === null || value === undefined || typeof value !== 'object') return value;
  return JSON.parse(JSON.stringify(value));
}

function normalizePartyId(partyId) {
  if (typeof partyId !== 'string') return null;
  const trimmed = partyId.trim();
  return trimmed.length > 0 ? trimmed : null;
}

function isValidFaction(factionId) {
  return typeof factionId === 'string' && Object.prototype.hasOwnProperty.call(FACTIONS, factionId);
}

function isValidObjective(objectiveId) {
  return typeof objectiveId === 'string' && Object.prototype.hasOwnProperty.call(OBJECTIVES, objectiveId);
}

function computeTrackTier(warfrontXp) {
  const xp = typeof warfrontXp === 'number' && Number.isFinite(warfrontXp) ? warfrontXp : 0;
  let tier = 0;
  for (let i = 0; i < REWARD_TRACK.length; i += 1) {
    if (xp >= REWARD_TRACK[i].xpRequired) {
      tier = REWARD_TRACK[i].tier;
    } else {
      break;
    }
  }
  return tier;
}

function createInitialObjectives() {
  const out = {};
  for (const id of OBJECTIVE_IDS) {
    out[id] = {
      id,
      ownerFaction: null,
      capturingFaction: null,
      captureProgress: 0,
      fortification: 0,
      capturedAt: null,
    };
  }
  return out;
}

function createInitialScores() {
  return {
    solaris: 0,
    obsidian: 0,
  };
}

function createSkirmishState(now, skirmishDurationMs) {
  const weekIndex = Math.floor(now / skirmishDurationMs);
  const startedAt = weekIndex * skirmishDurationMs;
  const endsAt = startedAt + skirmishDurationMs;
  return {
    skirmishId: `crucible-w${weekIndex}`,
    weekIndex,
    startedAt,
    endsAt,
    lastTickAt: now,
    lastConvoyAdvanceAt: now,
    tickCount: 0,
    convoySeq: 0,
    scores: createInitialScores(),
    objectives: createInitialObjectives(),
    convoys: {},
    history: [],
  };
}

function createDefaultPilot(pilotId) {
  return {
    pilotId,
    faction: null,
    partyId: null,
    factionLockedSkirmishId: null,
    warfrontXp: 0,
    claimedTiers: [],
    titles: [],
    kills: 0,
    deaths: 0,
    captures: 0,
    convoys: 0,
    convoysIntercepted: 0,
  };
}

function resolveWalTable(walDb) {
  if (!walDb) return null;
  if (walDb.tables && Object.prototype.hasOwnProperty.call(walDb.tables, 'wvw')) {
    return 'wvw';
  }
  return 'meta';
}

/**
 * Create a persistent 2-Team auto-balanced WvW engine for Sector `crucible` ("The Crucible").
 *
 * @param {object} [options]
 * @param {object|null} [options.walDb] Optional WalDatabase instance (in-memory if null)
 * @param {function} [options.nowFn] Clock function returning epoch ms (defaults to Date.now)
 * @param {function} [options.randomFn] PRNG function in [0, 1) for tie-breaks (defaults to Math.random)
 * @param {function|null} [options.onEvent] Optional callback `(eventType, payload) => void`
 * @param {number} [options.tickIntervalMs] Skirmish scoring interval in ms (default 60000)
 * @param {number} [options.skirmishDurationMs] Weekly skirmish duration in ms (default 7 days)
 */
function createWvwEngine(options = {}) {
  const walDb = options && options.walDb ? options.walDb : null;
  const walTable = resolveWalTable(walDb);
  const nowFn = typeof options.nowFn === 'function' ? options.nowFn : () => Date.now();
  const randomFn = typeof options.randomFn === 'function' ? options.randomFn : () => Math.random();
  const onEvent = typeof options.onEvent === 'function' ? options.onEvent : null;
  const tickIntervalMs =
    typeof options.tickIntervalMs === 'number' && options.tickIntervalMs > 0
      ? options.tickIntervalMs
      : DEFAULT_TICK_INTERVAL_MS;
  const skirmishDurationMs =
    typeof options.skirmishDurationMs === 'number' && options.skirmishDurationMs > 0
      ? options.skirmishDurationMs
      : DEFAULT_SKIRMISH_DURATION_MS;

  let state = null;
  const pilots = new Map();

  function emit(type, payload) {
    if (!onEvent) return;
    try {
      onEvent(type, deepClone(payload));
    } catch (_) {
      // Never let listener exceptions break warfront state transitions.
    }
  }

  function loadFromWal() {
    if (!walDb) return;
    const savedState = walDb.get(walTable, SKIRMISH_STORAGE_KEY);
    if (savedState && typeof savedState === 'object' && savedState.skirmishId) {
      state = savedState;
      if (!state.objectives || typeof state.objectives !== 'object') {
        state.objectives = createInitialObjectives();
      } else {
        for (const id of OBJECTIVE_IDS) {
          if (!state.objectives[id]) {
            state.objectives[id] = createInitialObjectives()[id];
          }
        }
      }
      if (!state.scores || typeof state.scores !== 'object') {
        state.scores = createInitialScores();
      } else {
        state.scores = {
          solaris: typeof state.scores.solaris === 'number' ? state.scores.solaris : 0,
          obsidian: typeof state.scores.obsidian === 'number' ? state.scores.obsidian : 0,
        };
      }
      if (!state.convoys || typeof state.convoys !== 'object') {
        state.convoys = {};
      }
      if (!Array.isArray(state.history)) {
        state.history = [];
      }
    }

    const keys = typeof walDb.keys === 'function' ? walDb.keys(walTable) : [];
    for (const key of keys) {
      if (key.startsWith(PILOT_STORAGE_PREFIX)) {
        const record = walDb.get(walTable, key);
        if (record && typeof record === 'object' && record.pilotId) {
          pilots.set(record.pilotId, record);
        }
      }
    }
  }

  function persistState() {
    if (!walDb) return;
    walDb.set(walTable, SKIRMISH_STORAGE_KEY, state);
  }

  function persistPilot(pilot) {
    if (!walDb || !pilot) return;
    walDb.set(walTable, `${PILOT_STORAGE_PREFIX}${pilot.pilotId}`, pilot);
  }

  function persistBatch(pilotList) {
    if (!walDb) return;
    const write = () => {
      walDb.set(walTable, SKIRMISH_STORAGE_KEY, state);
      if (Array.isArray(pilotList)) {
        for (const p of pilotList) {
          if (p) walDb.set(walTable, `${PILOT_STORAGE_PREFIX}${p.pilotId}`, p);
        }
      }
    };
    if (typeof walDb.transaction === 'function') {
      walDb.transaction(write);
    } else {
      write();
    }
  }

  function getOrCreatePilot(pilotId) {
    let pilot = pilots.get(pilotId);
    if (!pilot) {
      pilot = createDefaultPilot(pilotId);
      pilots.set(pilotId, pilot);
    }
    return pilot;
  }

  function getLeaderFaction(scores) {
    const s = scores.solaris || 0;
    const o = scores.obsidian || 0;
    if (s === o || (s === 0 && o === 0)) return null;
    return s > o ? 'solaris' : 'obsidian';
  }

  function formatPilotState(pilot) {
    const trackTier = computeTrackTier(pilot.warfrontXp);
    const claimedSet = new Set(pilot.claimedTiers);
    const unclaimedTiers = [];
    for (const entry of REWARD_TRACK) {
      if (entry.tier <= trackTier && !claimedSet.has(entry.tier)) {
        unclaimedTiers.push(entry.tier);
      }
    }
    const isLockedCurrent = isValidFaction(pilot.faction) && pilot.factionLockedSkirmishId === state.skirmishId;
    const activeFaction = isLockedCurrent ? pilot.faction : null;
    return {
      pilotId: pilot.pilotId,
      faction: activeFaction,
      team: activeFaction,
      factionInfo: activeFaction ? FACTIONS[activeFaction] : null,
      partyId: pilot.partyId || null,
      factionLockedSkirmishId: isLockedCurrent ? pilot.factionLockedSkirmishId : null,
      warfrontXp: pilot.warfrontXp,
      trackTier,
      claimedTiers: [...pilot.claimedTiers].sort((a, b) => a - b),
      unclaimedTiers,
      titles: [...pilot.titles],
      kills: pilot.kills,
      deaths: pilot.deaths,
      captures: pilot.captures,
      convoys: pilot.convoys,
      convoysIntercepted: pilot.convoysIntercepted,
    };
  }

  function extractActiveCount(activeCounts, factionId) {
    if (
      activeCounts &&
      typeof activeCounts === 'object' &&
      Object.prototype.hasOwnProperty.call(activeCounts, factionId)
    ) {
      const entry = activeCounts[factionId];
      if (typeof entry === 'number' && Number.isFinite(entry)) {
        return Math.max(0, Math.floor(entry));
      }
      if (Array.isArray(entry)) {
        return entry.length;
      }
      if (entry instanceof Set) {
        return entry.size;
      }
    }
    let count = 0;
    for (const p of pilots.values()) {
      if (p.factionLockedSkirmishId === state.skirmishId && p.faction === factionId) {
        count += 1;
      }
    }
    return count;
  }

  function findPartyTeam(partyId, excludePilotId) {
    if (!partyId) return null;
    for (const p of pilots.values()) {
      if (p.pilotId === excludePilotId) continue;
      if (p.factionLockedSkirmishId !== state.skirmishId) continue;
      if (p.partyId === partyId && isValidFaction(p.faction)) {
        return p.faction;
      }
    }
    return null;
  }

  // Initialize from WAL or fresh weekly skirmish.
  loadFromWal();
  if (!state) {
    state = createSkirmishState(nowFn(), skirmishDurationMs);
    persistState();
  }

  /**
   * Explicitly lock a pilot into one of the 2 teams for the current weekly skirmish
   * (override/test helper; production matchmaking uses `assignBalancedTeam`).
   */
  function joinFaction(pilotId, factionId, partyId) {
    if (typeof pilotId !== 'string' || pilotId.trim().length === 0) {
      return { ok: false, error: 'invalid_pilot' };
    }
    if (!isValidFaction(factionId)) {
      return { ok: false, error: 'invalid_faction' };
    }

    const pilot = getOrCreatePilot(pilotId);
    const normalizedParty = normalizePartyId(partyId);

    if (pilot.factionLockedSkirmishId === state.skirmishId && isValidFaction(pilot.faction)) {
      if (pilot.faction !== factionId) {
        return {
          ok: false,
          error: 'faction_locked',
          faction: FACTIONS[pilot.faction],
          team: FACTIONS[pilot.faction],
          lockedSkirmishId: state.skirmishId,
        };
      }
      if (normalizedParty && pilot.partyId !== normalizedParty) {
        pilot.partyId = normalizedParty;
        persistPilot(pilot);
      }
      return {
        ok: true,
        alreadyJoined: true,
        faction: FACTIONS[pilot.faction],
        team: FACTIONS[pilot.faction],
        partyId: pilot.partyId,
        lockedSkirmishId: state.skirmishId,
      };
    }

    pilot.faction = factionId;
    pilot.factionLockedSkirmishId = state.skirmishId;
    if (normalizedParty !== null) {
      pilot.partyId = normalizedParty;
    }
    persistPilot(pilot);

    emit('faction_joined', {
      pilotId,
      factionId,
      partyId: pilot.partyId,
      skirmishId: state.skirmishId,
    });

    return {
      ok: true,
      alreadyJoined: false,
      faction: FACTIONS[factionId],
      team: FACTIONS[factionId],
      partyId: pilot.partyId,
      lockedSkirmishId: state.skirmishId,
    };
  }

  /**
   * Auto-assign an entering pilot to whichever of the 2 teams (`solaris` vs `obsidian`)
   * has fewer active players, flipping randomly on ties. An optional `partyId` keeps
   * a grouped party together on the same team (completely separate from Guilds).
   *
   * @param {string} pilotId
   * @param {object|null} [activeCounts] Optional `{ solaris: number|Array|Set, obsidian: number|Array|Set }`
   * @param {string|null} [partyId] Optional grouped party ID for party cohesion
   */
  function assignBalancedTeam(pilotId, activeCounts, partyId) {
    if (typeof pilotId !== 'string' || pilotId.trim().length === 0) {
      return { ok: false, error: 'invalid_pilot' };
    }

    const pilot = getOrCreatePilot(pilotId);
    const normalizedParty = normalizePartyId(partyId);

    // Keep existing team assignment for the current weekly skirmish.
    if (pilot.factionLockedSkirmishId === state.skirmishId && isValidFaction(pilot.faction)) {
      if (normalizedParty && pilot.partyId !== normalizedParty) {
        pilot.partyId = normalizedParty;
        persistPilot(pilot);
      }
      return {
        ok: true,
        alreadyAssigned: true,
        assignmentMode: ASSIGNMENT_MODE,
        reason: 'already_assigned',
        faction: FACTIONS[pilot.faction],
        team: FACTIONS[pilot.faction],
        partyId: pilot.partyId,
        lockedSkirmishId: state.skirmishId,
      };
    }

    const solarisCount = extractActiveCount(activeCounts, 'solaris');
    const obsidianCount = extractActiveCount(activeCounts, 'obsidian');
    const counts = { solaris: solarisCount, obsidian: obsidianCount };

    let chosenTeam = null;
    let reason = 'balance';

    // 1. Keep grouped party members on the same side when a partyId is active.
    const effectiveParty = normalizedParty || pilot.partyId;
    const partyTeam = findPartyTeam(effectiveParty, pilotId);
    if (partyTeam) {
      chosenTeam = partyTeam;
      reason = 'party_cohesion';
    }

    // 2. Otherwise assign to whichever team has fewer active players (random tie-break).
    if (!chosenTeam) {
      if (solarisCount < obsidianCount) {
        chosenTeam = 'solaris';
        reason = 'balance';
      } else if (obsidianCount < solarisCount) {
        chosenTeam = 'obsidian';
        reason = 'balance';
      } else {
        chosenTeam = randomFn() < 0.5 ? 'solaris' : 'obsidian';
        reason = 'tie_random';
      }
    }

    const joined = joinFaction(pilotId, chosenTeam, effectiveParty);
    if (!joined.ok) {
      return joined;
    }

    return {
      ok: true,
      alreadyAssigned: false,
      assignmentMode: ASSIGNMENT_MODE,
      reason,
      faction: joined.faction,
      team: joined.team,
      partyId: joined.partyId,
      counts,
      lockedSkirmishId: state.skirmishId,
    };
  }

  /**
   * Return a pilot's personal WvW state (team, Warfront XP, reward track, stats).
   */
  function getPilotState(pilotId) {
    if (typeof pilotId !== 'string' || pilotId.trim().length === 0) {
      return null;
    }
    const existing = pilots.get(pilotId);
    if (!existing) {
      return formatPilotState(createDefaultPilot(pilotId));
    }
    return formatPilotState(existing);
  }

  /**
   * Advance an objective's capture ring (0..100) and flip ownership between
   * Team Solaris and Team Obsidian on 100. All capture XP goes to the pilot's
   * personal Warfront Reward Track.
   */
  function captureStep(objectiveId, factionId, pilotId, progressDelta) {
    if (!isValidObjective(objectiveId)) {
      return { ok: false, error: 'invalid_objective' };
    }
    if (!isValidFaction(factionId)) {
      return { ok: false, error: 'invalid_faction' };
    }
    if (typeof progressDelta !== 'number' || !Number.isFinite(progressDelta) || progressDelta <= 0) {
      return { ok: false, error: 'invalid_progress_delta' };
    }

    let pilot = null;
    if (typeof pilotId === 'string' && pilotId.trim().length > 0) {
      pilot = getOrCreatePilot(pilotId);
      if (
        pilot.factionLockedSkirmishId === state.skirmishId &&
        isValidFaction(pilot.faction) &&
        pilot.faction !== factionId
      ) {
        return { ok: false, error: 'faction_mismatch' };
      }
    }

    const def = OBJECTIVES[objectiveId];
    const obj = state.objectives[objectiveId];
    const now = nowFn();

    // Case 1: Objective is already owned by this team — push back enemy capture progress.
    if (obj.ownerFaction === factionId) {
      let changed = false;
      if (obj.capturingFaction && obj.capturingFaction !== factionId && obj.captureProgress > 0) {
        obj.captureProgress = Math.max(0, obj.captureProgress - progressDelta);
        if (obj.captureProgress === 0) {
          obj.capturingFaction = null;
        }
        changed = true;
      }
      if (changed) persistState();
      return {
        ok: true,
        objectiveId,
        ownerFaction: obj.ownerFaction,
        capturingFaction: obj.capturingFaction,
        captureProgress: obj.captureProgress,
        flipped: false,
        warfrontXpAwarded: 0,
        factionPointsAwarded: 0,
      };
    }

    // Case 2: Contesting neutral or enemy-owned objective.
    if (obj.capturingFaction && obj.capturingFaction !== factionId && obj.captureProgress > 0) {
      const remaining = obj.captureProgress - progressDelta;
      if (remaining > 0) {
        obj.captureProgress = remaining;
      } else {
        obj.capturingFaction = factionId;
        obj.captureProgress = Math.min(100, Math.abs(remaining));
      }
    } else {
      obj.capturingFaction = factionId;
      obj.captureProgress = Math.min(100, obj.captureProgress + progressDelta);
    }

    let flipped = false;
    let warfrontXpAwarded = 0;
    let factionPointsAwarded = 0;
    const previousOwner = obj.ownerFaction;
    const reportedProgress = obj.captureProgress;

    if (obj.captureProgress >= 100) {
      flipped = true;
      obj.ownerFaction = factionId;
      obj.capturingFaction = null;
      obj.captureProgress = 0;
      obj.fortification = 0;
      obj.capturedAt = now;

      factionPointsAwarded = def.capturePoints;
      state.scores[factionId] = (state.scores[factionId] || 0) + factionPointsAwarded;

      if (pilot) {
        warfrontXpAwarded = def.captureXp;
        pilot.warfrontXp += warfrontXpAwarded;
        pilot.captures += 1;
      }
    }

    persistBatch(pilot ? [pilot] : []);

    if (flipped) {
      emit('objective_captured', {
        objectiveId,
        objectiveName: def.name,
        previousOwner,
        ownerFaction: factionId,
        pilotId: pilot ? pilot.pilotId : null,
        factionPointsAwarded,
        warfrontXpAwarded,
      });
    }

    return {
      ok: true,
      objectiveId,
      ownerFaction: obj.ownerFaction,
      capturingFaction: obj.capturingFaction,
      captureProgress: reportedProgress,
      flipped,
      warfrontXpAwarded,
      factionPointsAwarded,
    };
  }

  /**
   * Spawn an escortable supply convoy from a Supply Depot to a Keep / Grand Keep.
   */
  function spawnConvoy(fromDepotId, toKeepId, factionId) {
    if (!isValidObjective(fromDepotId) || OBJECTIVES[fromDepotId].type !== 'supply_depot') {
      return { ok: false, error: 'invalid_supply_depot' };
    }
    if (
      !isValidObjective(toKeepId) ||
      (OBJECTIVES[toKeepId].type !== 'keep' && OBJECTIVES[toKeepId].type !== 'grand_keep')
    ) {
      return { ok: false, error: 'invalid_destination_keep' };
    }
    if (!isValidFaction(factionId)) {
      return { ok: false, error: 'invalid_faction' };
    }

    state.convoySeq += 1;
    const convoyId = `convoy-${state.skirmishId}-${state.convoySeq}`;
    const now = nowFn();
    const convoy = {
      id: convoyId,
      fromDepotId,
      toKeepId,
      factionId,
      status: 'en_route',
      progress: 0,
      speedPerSec: CONVOY_SPEED_PER_SEC,
      supplyAmount: 1,
      spawnedAt: now,
      completedAt: null,
      interceptedBy: null,
    };

    state.convoys[convoyId] = convoy;
    persistState();

    emit('convoy_spawned', { convoy });

    return { ok: true, convoy: deepClone(convoy) };
  }

  /**
   * Advance all active supply convoys by `dt` seconds.
   * Arriving convoys fortify their destination Keep (if owned by the convoy's team)
   * and award supply delivery Warfront Points.
   */
  function advanceConvoys(dt) {
    if (typeof dt !== 'number' || !Number.isFinite(dt) || dt < 0) {
      return { ok: false, error: 'invalid_dt', arrived: [], activeCount: 0 };
    }

    const now = nowFn();
    const arrived = [];
    let activeCount = 0;

    for (const convoy of Object.values(state.convoys)) {
      if (convoy.status !== 'en_route') continue;

      convoy.progress = Math.min(100, convoy.progress + dt * convoy.speedPerSec);
      if (convoy.progress >= 100) {
        convoy.status = 'arrived';
        convoy.progress = 100;
        convoy.completedAt = now;

        const targetDef = OBJECTIVES[convoy.toKeepId];
        const targetObj = state.objectives[convoy.toKeepId];
        let fortified = false;
        let pointsAwarded = 0;

        if (targetObj && targetObj.ownerFaction === convoy.factionId) {
          if (targetObj.fortification < targetDef.maxFortification) {
            targetObj.fortification += 1;
            fortified = true;
          }
          pointsAwarded = CONVOY_ARRIVAL_POINTS;
          state.scores[convoy.factionId] = (state.scores[convoy.factionId] || 0) + pointsAwarded;
        }

        const summary = {
          convoyId: convoy.id,
          fromDepotId: convoy.fromDepotId,
          toKeepId: convoy.toKeepId,
          factionId: convoy.factionId,
          fortified,
          fortification: targetObj ? targetObj.fortification : 0,
          pointsAwarded,
        };
        arrived.push(summary);
        emit('convoy_arrived', summary);
      } else {
        activeCount += 1;
      }
    }

    state.lastConvoyAdvanceAt = now;
    if (arrived.length > 0 || activeCount > 0) {
      persistState();
    }

    return { ok: true, arrived, activeCount };
  }

  /**
   * Intercept an enemy supply convoy in transit, awarding Warfront Points & personal XP.
   */
  function interceptConvoy(convoyId, attackerFaction, pilotId) {
    const convoy = state.convoys[convoyId];
    if (!convoy) {
      return { ok: false, error: 'convoy_not_found' };
    }
    if (convoy.status !== 'en_route') {
      return { ok: false, error: 'convoy_not_active', status: convoy.status };
    }
    if (!isValidFaction(attackerFaction)) {
      return { ok: false, error: 'invalid_faction' };
    }
    if (attackerFaction === convoy.factionId) {
      return { ok: false, error: 'cannot_intercept_friendly_convoy' };
    }

    let pilot = null;
    if (typeof pilotId === 'string' && pilotId.trim().length > 0) {
      pilot = getOrCreatePilot(pilotId);
      if (
        pilot.factionLockedSkirmishId === state.skirmishId &&
        isValidFaction(pilot.faction) &&
        pilot.faction !== attackerFaction
      ) {
        return { ok: false, error: 'faction_mismatch' };
      }
    }

    const now = nowFn();
    convoy.status = 'intercepted';
    convoy.completedAt = now;
    convoy.interceptedBy = {
      factionId: attackerFaction,
      pilotId: pilot ? pilot.pilotId : null,
      at: now,
    };

    const warfrontPointsAwarded = CONVOY_INTERCEPT_POINTS;
    state.scores[attackerFaction] = (state.scores[attackerFaction] || 0) + warfrontPointsAwarded;

    let warfrontXpAwarded = 0;
    if (pilot) {
      warfrontXpAwarded = CONVOY_INTERCEPT_XP;
      pilot.warfrontXp += warfrontXpAwarded;
      pilot.convoys += 1;
      pilot.convoysIntercepted += 1;
    }

    persistBatch(pilot ? [pilot] : []);

    emit('convoy_intercepted', {
      convoyId,
      convoyFaction: convoy.factionId,
      attackerFaction,
      pilotId: pilot ? pilot.pilotId : null,
      warfrontPointsAwarded,
      warfrontXpAwarded,
    });

    return {
      ok: true,
      convoy: deepClone(convoy),
      warfrontPointsAwarded,
      warfrontXpAwarded,
    };
  }

  /**
   * Record a PvP kill in The Crucible, awarding personal Warfront XP & team skirmish points.
   */
  function recordPvpKill(killerId, killerFaction, victimId, victimFaction) {
    if (typeof killerId !== 'string' || killerId.trim().length === 0) {
      return { ok: false, error: 'invalid_killer' };
    }
    if (typeof victimId !== 'string' || victimId.trim().length === 0) {
      return { ok: false, error: 'invalid_victim' };
    }
    if (killerId === victimId) {
      return { ok: false, error: 'self_kill_not_scored' };
    }
    if (!isValidFaction(killerFaction) || !isValidFaction(victimFaction)) {
      return { ok: false, error: 'invalid_faction' };
    }
    if (killerFaction === victimFaction) {
      return { ok: false, error: 'friendly_fire_not_scored' };
    }

    const killer = getOrCreatePilot(killerId);
    const victim = getOrCreatePilot(victimId);

    if (
      killer.factionLockedSkirmishId === state.skirmishId &&
      isValidFaction(killer.faction) &&
      killer.faction !== killerFaction
    ) {
      return { ok: false, error: 'faction_mismatch' };
    }

    killer.kills += 1;
    killer.warfrontXp += PVP_KILL_XP;
    victim.deaths += 1;
    state.scores[killerFaction] = (state.scores[killerFaction] || 0) + PVP_KILL_POINTS;

    persistBatch([killer, victim]);

    const killerTrackTier = computeTrackTier(killer.warfrontXp);
    emit('pvp_kill', {
      killerId,
      killerFaction,
      victimId,
      victimFaction,
      warfrontXpAwarded: PVP_KILL_XP,
      factionPointsAwarded: PVP_KILL_POINTS,
      killerTrackTier,
    });

    return {
      ok: true,
      killerId,
      killerFaction,
      victimId,
      victimFaction,
      warfrontXpAwarded: PVP_KILL_XP,
      factionPointsAwarded: PVP_KILL_POINTS,
      killerTrackTier,
    };
  }

  /**
   * Idempotent personal Warfront Reward Track tier claim returning `{ ok, reward }`.
   */
  function claimTrackReward(pilotId, tier) {
    if (typeof pilotId !== 'string' || pilotId.trim().length === 0) {
      return { ok: false, error: 'invalid_pilot', reward: null };
    }
    if (!Number.isInteger(tier) || tier < 1 || tier > REWARD_TRACK.length) {
      return { ok: false, error: 'invalid_tier', reward: null };
    }

    const pilot = getOrCreatePilot(pilotId);
    const tierDef = REWARD_TRACK[tier - 1];

    if (pilot.warfrontXp < tierDef.xpRequired) {
      return {
        ok: false,
        error: 'tier_not_unlocked',
        requiredXp: tierDef.xpRequired,
        currentXp: pilot.warfrontXp,
        reward: null,
      };
    }

    if (pilot.claimedTiers.includes(tier)) {
      return {
        ok: false,
        error: 'already_claimed',
        alreadyClaimed: true,
        tier,
        reward: null,
      };
    }

    pilot.claimedTiers.push(tier);
    pilot.claimedTiers.sort((a, b) => a - b);
    if (tierDef.title && !pilot.titles.includes(tierDef.title)) {
      pilot.titles.push(tierDef.title);
    }

    persistPilot(pilot);

    const reward = {
      tier: tierDef.tier,
      label: tierDef.label,
      credits: tierDef.credits,
      novaTokens: tierDef.novaTokens,
      gearBox: tierDef.gearBox ? deepClone(tierDef.gearBox) : null,
      title: tierDef.title,
    };

    emit('reward_claimed', { pilotId, tier, reward });

    return { ok: true, tier, reward };
  }

  /**
   * Advance the weekly skirmish clock: score held objectives on each skirmish tick,
   * advance active convoys, and handle weekly skirmish rollover if elapsed.
   */
  function tick(now) {
    const currentNow = typeof now === 'number' && Number.isFinite(now) ? now : nowFn();
    let rolledOver = false;
    let completedSkirmish = null;

    const convoyDtSec = Math.max(0, (currentNow - state.lastConvoyAdvanceAt) / 1000);
    const convoyRes = convoyDtSec > 0 ? advanceConvoys(convoyDtSec) : { arrived: [], activeCount: 0 };

    const scoreUntil = Math.min(currentNow, state.endsAt);
    const elapsedForTicks = scoreUntil - state.lastTickAt;
    const ticksElapsed = elapsedForTicks >= tickIntervalMs ? Math.floor(elapsedForTicks / tickIntervalMs) : 0;

    const scoredByFaction = createInitialScores();

    if (ticksElapsed > 0) {
      for (const id of OBJECTIVE_IDS) {
        const obj = state.objectives[id];
        if (!isValidFaction(obj.ownerFaction)) continue;
        const pts = OBJECTIVES[id].ptsPerTick * ticksElapsed;
        scoredByFaction[obj.ownerFaction] += pts;
        state.scores[obj.ownerFaction] = (state.scores[obj.ownerFaction] || 0) + pts;
      }
      state.lastTickAt += ticksElapsed * tickIntervalMs;
      state.tickCount += ticksElapsed;

      emit('skirmish_tick', {
        skirmishId: state.skirmishId,
        ticksElapsed,
        scoredByFaction,
        scores: state.scores,
      });
    }

    if (currentNow >= state.endsAt) {
      const winner = getLeaderFaction(state.scores);
      completedSkirmish = {
        skirmishId: state.skirmishId,
        startedAt: state.startedAt,
        endsAt: state.endsAt,
        scores: deepClone(state.scores),
        winnerFaction: winner,
      };
      const prevHistory = Array.isArray(state.history) ? state.history.slice(-9) : [];
      prevHistory.push(completedSkirmish);

      state = createSkirmishState(currentNow, skirmishDurationMs);
      state.history = prevHistory;
      rolledOver = true;

      emit('skirmish_completed', completedSkirmish);
    }

    if (ticksElapsed > 0 || rolledOver) {
      persistState();
    }

    return {
      ok: true,
      skirmishId: state.skirmishId,
      ticksElapsed,
      scoredByFaction,
      scores: deepClone(state.scores),
      arrivedConvoys: convoyRes.arrived,
      rolledOver,
      completedSkirmish,
    };
  }

  /**
   * Full JSON snapshot for Unity WvW tab, HUD, and 3D Star Map.
   */
  function snapshot(pilotId) {
    const now = nowFn();
    const objectiveCounts = { solaris: 0, obsidian: 0 };
    const ptsPerTickByFaction = { solaris: 0, obsidian: 0 };

    const objectivesList = OBJECTIVE_IDS.map(id => {
      const def = OBJECTIVES[id];
      const obj = state.objectives[id];
      const owner = isValidFaction(obj.ownerFaction) ? obj.ownerFaction : null;
      if (owner) {
        objectiveCounts[owner] += 1;
        ptsPerTickByFaction[owner] += def.ptsPerTick;
      }
      return {
        id: def.id,
        name: def.name,
        type: def.type,
        typeLabel: def.typeLabel,
        ptsPerTick: def.ptsPerTick,
        coords: def.coords,
        ownerFaction: owner,
        ownerColor: owner ? FACTIONS[owner].color : '#8a9bb0',
        capturingFaction: obj.capturingFaction,
        captureProgress: obj.captureProgress,
        fortification: obj.fortification,
        maxFortification: def.maxFortification,
        defenseBonusPct: obj.fortification * 15,
        capturedAt: obj.capturedAt,
      };
    });

    const factionsList = FACTION_IDS.map(fid => ({
      id: FACTIONS[fid].id,
      name: FACTIONS[fid].name,
      shortName: FACTIONS[fid].shortName,
      color: FACTIONS[fid].color,
      score: state.scores[fid] || 0,
      objectivesHeld: objectiveCounts[fid],
      ptsPerTick: ptsPerTickByFaction[fid],
    })).sort((a, b) => b.score - a.score || b.ptsPerTick - a.ptsPerTick);

    factionsList.forEach((f, idx) => {
      f.rank = idx + 1;
    });

    const activeConvoys = Object.values(state.convoys)
      .filter(c => c.status === 'en_route')
      .map(c => deepClone(c));

    const pilotState = pilotId ? getPilotState(pilotId) : null;
    const claimedSet = pilotState ? new Set(pilotState.claimedTiers) : null;

    const rewardTrack = REWARD_TRACK.map(entry => ({
      tier: entry.tier,
      xpRequired: entry.xpRequired,
      label: entry.label,
      credits: entry.credits,
      novaTokens: entry.novaTokens,
      gearBox: entry.gearBox ? deepClone(entry.gearBox) : null,
      title: entry.title,
      unlocked: pilotState ? pilotState.warfrontXp >= entry.xpRequired : false,
      claimed: claimedSet ? claimedSet.has(entry.tier) : false,
    }));

    return {
      sector: SECTOR_META,
      assignmentMode: ASSIGNMENT_MODE,
      skirmish: {
        id: state.skirmishId,
        weekIndex: state.weekIndex,
        assignmentMode: ASSIGNMENT_MODE,
        startedAt: state.startedAt,
        endsAt: state.endsAt,
        remainingMs: Math.max(0, state.endsAt - now),
        tickCount: state.tickCount,
        tickIntervalMs,
        lastTickAt: state.lastTickAt,
        leaderFaction: getLeaderFaction(state.scores),
      },
      factions: factionsList,
      scores: deepClone(state.scores),
      objectives: objectivesList,
      convoys: activeConvoys,
      rewardTrack,
      pilot: pilotState,
    };
  }

  return {
    assignBalancedTeam,
    joinFaction,
    getPilotState,
    captureStep,
    spawnConvoy,
    advanceConvoys,
    interceptConvoy,
    recordPvpKill,
    claimTrackReward,
    tick,
    snapshot,
  };
}

module.exports = {
  SECTOR_ID,
  SECTOR_META,
  ASSIGNMENT_MODE,
  FACTIONS,
  TEAMS: FACTIONS,
  OBJECTIVES,
  REWARD_TRACK,
  DEFAULT_TICK_INTERVAL_MS,
  DEFAULT_SKIRMISH_DURATION_MS,
  createWvwEngine,
};
