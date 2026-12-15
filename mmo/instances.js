'use strict';

/**
 * QUB3 Phase 4 — Instanced PvE Strikes / Dungeons & Raids Engine
 * Pure CommonJS, zero external dependencies (Node.js v20+ compatible).
 *
 * Provides:
 * - INSTANCE_CATALOG: 3 Strikes/Dungeons (3-5 players) + 1 Flagship Raid (8-10 players, 3 wings)
 * - ROLES: Co-op role identifiers ('dps', 'logistics', 'recon', 'barge')
 * - createInstanceManager({ walDb, nowFn, onClear }): LFG Group Finder, ready check,
 *   player-scaled multi-phase boss encounters, DPS/contribution tracking, clear rewards,
 *   and ISO-weekly Raid wing lockouts persisted in walDb's `instance_lockouts` table.
 */

const crypto = require('node:crypto');

const LOCKOUT_TABLE = 'instance_lockouts';

const ROLES = Object.freeze(['dps', 'logistics', 'recon', 'barge']);
const ROLE_SET = new Set(ROLES);

const BOSS_HP_SCALE_PER_EXTRA_PLAYER = 0.45;
const PHASE_2_THRESHOLD = 0.66;
const PHASE_3_THRESHOLD = 0.33;

const INSTANCE_CATALOG = Object.freeze({
  strike_reactor: Object.freeze({
    id: 'strike_reactor',
    name: 'Reactor Breach',
    type: 'strike',
    description: 'Stabilize the failing orbital cooling ring before the Core Overlord triggers a meltdown.',
    minLevel: 25,
    minPlayers: 1,
    maxPlayers: 5,
    recommendedPlayers: '3-5',
    estimatedMinutes: 15,
    weeklyLockout: false,
    guaranteedLootTier: 'rare',
    rewards: Object.freeze({
      pilotXp: 1800,
      credits: 3200,
      novaTokens: 4,
    }),
    encounters: Object.freeze([
      Object.freeze({
        index: 0,
        id: 'cooling_core_defense',
        name: 'Cooling Core Defense',
        bossName: 'Cooling Core Sentinel',
        bossHull: 'furnace',
        escorts: 2,
        kind: 'defense',
        baseHp: 6000,
        phases: Object.freeze([1, 2, 3]),
      }),
      Object.freeze({
        index: 1,
        id: 'core_overlord',
        name: 'Core Overlord',
        bossName: 'Core Overlord',
        bossHull: 'dreadnought',
        escorts: 2,
        kind: 'boss',
        baseHp: 11000,
        phases: Object.freeze([1, 2, 3]),
      }),
    ]),
  }),

  strike_velvet_maw: Object.freeze({
    id: 'strike_velvet_maw',
    name: 'Velvet Maw',
    type: 'strike',
    description: 'Plunge into the bioluminescent nebula trench and hunt down the Void Kraken.',
    minLevel: 40,
    minPlayers: 1,
    maxPlayers: 5,
    recommendedPlayers: '3-5',
    estimatedMinutes: 18,
    weeklyLockout: false,
    guaranteedLootTier: 'exotic',
    rewards: Object.freeze({
      pilotXp: 3400,
      credits: 6500,
      novaTokens: 7,
    }),
    encounters: Object.freeze([
      Object.freeze({
        index: 0,
        id: 'biolume_ambush',
        name: 'Biolume Ambush',
        bossName: 'Biolume Broodmother',
        bossHull: 'oracle',
        escorts: 2,
        kind: 'gauntlet',
        baseHp: 12000,
        phases: Object.freeze([1, 2, 3]),
      }),
      Object.freeze({
        index: 1,
        id: 'void_kraken',
        name: 'Void Kraken',
        bossName: 'Void Kraken',
        bossHull: 'dreadnought',
        escorts: 3,
        kind: 'boss',
        baseHp: 22000,
        phases: Object.freeze([1, 2, 3]),
      }),
    ]),
  }),

  strike_sovereign_vault: Object.freeze({
    id: 'strike_sovereign_vault',
    name: 'Sovereign Vault',
    type: 'strike',
    description:
      'Breach the automated Sovereign treasury, survive the Laser Gauntlet, and dismantle the Warden Construct.',
    minLevel: 50,
    minPlayers: 1,
    maxPlayers: 5,
    recommendedPlayers: '3-5',
    estimatedMinutes: 20,
    weeklyLockout: false,
    guaranteedLootTier: 'exotic',
    rewards: Object.freeze({
      pilotXp: 5200,
      credits: 10500,
      novaTokens: 12,
    }),
    encounters: Object.freeze([
      Object.freeze({
        index: 0,
        id: 'vault_security',
        name: 'Vault Security',
        bossName: 'Vault Aegis Drone',
        bossHull: 'frigate',
        escorts: 2,
        kind: 'defense',
        baseHp: 18000,
        phases: Object.freeze([1, 2, 3]),
      }),
      Object.freeze({
        index: 1,
        id: 'laser_gauntlet',
        name: 'Laser Gauntlet',
        bossName: 'Solaris Beam Array',
        bossHull: 'oracle',
        escorts: 2,
        kind: 'gauntlet',
        baseHp: 24000,
        phases: Object.freeze([1, 2, 3]),
      }),
      Object.freeze({
        index: 2,
        id: 'warden_construct',
        name: 'Warden Construct',
        bossName: 'Warden Construct',
        bossHull: 'dreadnought',
        escorts: 3,
        kind: 'boss',
        baseHp: 36000,
        phases: Object.freeze([1, 2, 3]),
      }),
    ]),
  }),

  raid_sovereign_eclipse: Object.freeze({
    id: 'raid_sovereign_eclipse',
    name: 'Eclipse of the Sovereign',
    type: 'raid',
    description:
      'Assemble an 8-10 pilot fleet to shatter the Sovereign armada across three weekly-locked wings for guaranteed Ascended gear.',
    minLevel: 55,
    minPlayers: 1,
    maxPlayers: 10,
    recommendedPlayers: '8-10',
    estimatedMinutes: 45,
    weeklyLockout: true,
    guaranteedLootTier: 'ascended',
    rewards: Object.freeze({
      pilotXp: 12000,
      credits: 25000,
      novaTokens: 25,
    }),
    encounters: Object.freeze([
      Object.freeze({
        index: 0,
        wingIndex: 0,
        id: 'wing_1_outer_armada',
        name: 'Wing 1: Outer Armada',
        bossName: 'Armada Vanguard Carrier',
        bossHull: 'dreadnought',
        escorts: 4,
        kind: 'raid_wing',
        baseHp: 45000,
        guaranteedLootTier: 'ascended',
        rewards: Object.freeze({
          pilotXp: 3500,
          credits: 7500,
          novaTokens: 8,
        }),
        phases: Object.freeze([1, 2, 3]),
      }),
      Object.freeze({
        index: 1,
        wingIndex: 1,
        id: 'wing_2_dreadnought_core',
        name: 'Wing 2: Dreadnought Core',
        bossName: 'Sovereign Dreadnought Core',
        bossHull: 'dreadnought',
        escorts: 4,
        kind: 'raid_wing',
        baseHp: 60000,
        guaranteedLootTier: 'ascended',
        rewards: Object.freeze({
          pilotXp: 4000,
          credits: 8500,
          novaTokens: 8,
        }),
        phases: Object.freeze([1, 2, 3]),
      }),
      Object.freeze({
        index: 2,
        wingIndex: 2,
        id: 'wing_3_emperor_sovereign',
        name: 'Wing 3: Emperor Sovereign',
        bossName: 'Emperor Sovereign Flagship',
        bossHull: 'dreadnought',
        escorts: 5,
        kind: 'raid_wing',
        baseHp: 85000,
        guaranteedLootTier: 'ascended',
        rewards: Object.freeze({
          pilotXp: 5500,
          credits: 12000,
          novaTokens: 12,
        }),
        phases: Object.freeze([1, 2, 3]),
      }),
    ]),
  }),
});

/**
 * Computes the UTC ISO-8601 week key ("YYYY-Www") for a timestamp or Date.
 */
function getIsoWeekKey(now = Date.now()) {
  const ms = now instanceof Date ? now.getTime() : Number(now);
  const date = new Date(Number.isFinite(ms) ? ms : Date.now());
  const utc = new Date(Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate()));
  // ISO week date: Thursday in current week decides the year.
  const dayNum = utc.getUTCDay() || 7;
  utc.setUTCDate(utc.getUTCDate() + 4 - dayNum);
  const isoYear = utc.getUTCFullYear();
  const yearStart = new Date(Date.UTC(isoYear, 0, 1));
  const weekNo = Math.ceil(((utc - yearStart) / 86400000 + 1) / 7);
  return `${isoYear}-W${String(weekNo).padStart(2, '0')}`;
}

/**
 * Scales encounter boss HP based on active party size.
 * 1 player = 1.0x, each additional player adds +45% HP.
 */
function scaleBossHp(baseHp, playerCount) {
  const count = Math.max(1, Math.floor(Number(playerCount) || 1));
  return Math.round(baseHp * (1 + (count - 1) * BOSS_HP_SCALE_PER_EXTRA_PLAYER));
}

function computeBossPhase(hp, maxHp) {
  if (maxHp <= 0) return 3;
  const ratio = hp / maxHp;
  if (ratio <= PHASE_3_THRESHOLD) return 3;
  if (ratio <= PHASE_2_THRESHOLD) return 2;
  return 1;
}

function makeLockoutKey(pilotId, catalogId, wingIndex, weekKey) {
  return `${String(pilotId)}:${String(catalogId)}:w${Number(wingIndex)}:${String(weekKey)}`;
}

function ensureWalTable(walDb, tableName) {
  if (!walDb || typeof walDb !== 'object') return;
  if (walDb.tables && typeof walDb.tables === 'object') {
    if (!Object.prototype.hasOwnProperty.call(walDb.tables, tableName)) {
      walDb.tables[tableName] = Object.create(null);
      if (Array.isArray(walDb.tableNames) && !walDb.tableNames.includes(tableName)) {
        walDb.tableNames.push(tableName);
      }
    }
  }
}

function createInstanceManager(options = {}) {
  const walDb = options.walDb || null;
  const nowFn = typeof options.nowFn === 'function' ? options.nowFn : () => Date.now();
  const onClear = typeof options.onClear === 'function' ? options.onClear : null;

  ensureWalTable(walDb, LOCKOUT_TABLE);

  const memoryLockouts = new Map();
  const instances = new Map();
  const pilotToInstance = new Map();
  let seq = 1;

  function readLockoutRecord(key) {
    if (walDb && typeof walDb.get === 'function') {
      return walDb.get(LOCKOUT_TABLE, key);
    }
    const rec = memoryLockouts.get(key);
    return rec ? Object.assign({}, rec) : null;
  }

  function writeLockoutRecord(key, record) {
    const copy = Object.assign({}, record);
    if (walDb && typeof walDb.set === 'function') {
      walDb.set(LOCKOUT_TABLE, key, copy);
    } else {
      memoryLockouts.set(key, copy);
    }
    return copy;
  }

  function checkLockout(pilotId, catalogId, wingIndex = 0, now) {
    const pid = String(pilotId || '').trim();
    const cid = String(catalogId || '').trim();
    const wing = Math.max(0, Math.floor(Number(wingIndex) || 0));
    const ts = now !== undefined ? now : nowFn();
    const weekKey = getIsoWeekKey(ts);

    if (!pid || !cid) {
      return {
        locked: false,
        weekKey,
        catalogId: cid,
        wingIndex: wing,
        clearedAt: null,
        lockout: null,
      };
    }

    const key = makeLockoutKey(pid, cid, wing, weekKey);
    const record = readLockoutRecord(key);
    return {
      locked: Boolean(record),
      weekKey,
      catalogId: cid,
      wingIndex: wing,
      clearedAt: record ? record.clearedAt : null,
      lockout: record || null,
    };
  }

  function buildContributions(encounter, now) {
    const elapsedSec = Math.max(1, (now - encounter.startedAt) / 1000);
    const totalDamage = encounter.totalDamage || 0;
    const rows = [];
    for (const [pilotId, dmg] of Object.entries(encounter.damageByPilot)) {
      const hits = encounter.hitsByPilot[pilotId] || 0;
      rows.push({
        pilotId,
        damage: dmg,
        hits,
        dps: Math.round((dmg / elapsedSec) * 100) / 100,
        contributionPct: totalDamage > 0 ? Math.round((dmg / totalDamage) * 10000) / 100 : 0,
      });
    }
    rows.sort((a, b) => b.damage - a.damage || a.pilotId.localeCompare(b.pilotId));
    return rows;
  }

  function spawnEncounter(catalog, encounterIndex, playerCount, now) {
    const def = catalog.encounters[encounterIndex];
    const maxHp = scaleBossHp(def.baseHp, playerCount);
    return {
      index: encounterIndex,
      wingIndex: typeof def.wingIndex === 'number' ? def.wingIndex : null,
      id: def.id,
      name: def.name,
      bossName: def.bossName || def.name,
      bossHull: def.bossHull || (def.kind === 'raid_wing' || def.kind === 'boss' ? 'dreadnought' : 'frigate'),
      escorts: typeof def.escorts === 'number' ? def.escorts : 2,
      kind: def.kind,
      baseHp: def.baseHp,
      maxHp,
      hp: maxHp,
      phase: 1,
      phaseTransitions: [],
      startedAt: now,
      defeatedAt: null,
      totalDamage: 0,
      damageByPilot: Object.create(null),
      hitsByPilot: Object.create(null),
    };
  }

  function snapshotEncounter(enc, now) {
    if (!enc) return null;
    return {
      index: enc.index,
      wingIndex: enc.wingIndex,
      id: enc.id,
      name: enc.name,
      bossName: enc.bossName || enc.name,
      bossHull: enc.bossHull || 'frigate',
      escorts: typeof enc.escorts === 'number' ? enc.escorts : 2,
      kind: enc.kind,
      baseHp: enc.baseHp,
      maxHp: enc.maxHp,
      hp: enc.hp,
      bossHp: enc.hp,
      hpPct: enc.maxHp > 0 ? Math.round((enc.hp / enc.maxHp) * 10000) / 100 : 0,
      phase: enc.phase,
      phaseTransitions: enc.phaseTransitions.map(t => Object.assign({}, t)),
      startedAt: enc.startedAt,
      defeatedAt: enc.defeatedAt,
      totalDamage: enc.totalDamage,
      contributions: buildContributions(enc, enc.defeatedAt || now),
    };
  }

  function snapshotInstance(inst, now) {
    if (!inst) return null;
    const catalog = INSTANCE_CATALOG[inst.catalogId];
    return {
      id: inst.id,
      catalogId: inst.catalogId,
      catalogName: catalog.name,
      type: catalog.type,
      title: inst.title,
      leaderId: inst.leaderId,
      status: inst.status,
      minLevel: catalog.minLevel,
      minPlayers: catalog.minPlayers,
      maxPlayers: catalog.maxPlayers,
      memberCount: inst.members.length,
      members: inst.members.map(m => Object.assign({}, m)),
      allReady: inst.members.length > 0 && inst.members.every(m => m.ready),
      encounterIndex: inst.encounterIndex,
      totalEncounters: catalog.encounters.length,
      encounter: snapshotEncounter(inst.encounter, now),
      encountersCleared: inst.encountersCleared.map(c => Object.assign({}, c)),
      totalDamageByPilot: Object.assign({}, inst.totalDamageByPilot),
      createdAt: inst.createdAt,
      startedAt: inst.startedAt,
      completedAt: inst.completedAt,
      closedAt: inst.closedAt,
    };
  }

  function normalizeRole(role) {
    if (role === undefined || role === null || role === '') return 'dps';
    const r = String(role).trim().toLowerCase();
    return ROLE_SET.has(r) ? r : null;
  }

  function createListing({ catalogId, leaderId, leaderName, leaderLevel, role, title } = {}) {
    const catalog = INSTANCE_CATALOG[catalogId];
    if (!catalog) {
      return { ok: false, error: 'unknown_catalog', message: `Unknown instance catalogId: ${String(catalogId)}` };
    }
    const pid = typeof leaderId === 'string' ? leaderId.trim() : '';
    if (!pid) {
      return { ok: false, error: 'invalid_leader', message: 'leaderId is required' };
    }
    const level = Number(leaderLevel);
    if (!Number.isFinite(level) || level < catalog.minLevel) {
      return {
        ok: false,
        error: 'level_too_low',
        message: `Requires Pilot Level ${catalog.minLevel}+ (got ${String(leaderLevel)})`,
      };
    }
    const normalizedRole = normalizeRole(role);
    if (!normalizedRole) {
      return {
        ok: false,
        error: 'invalid_role',
        message: `Role must be one of: ${ROLES.join(', ')}`,
      };
    }
    if (pilotToInstance.has(pid)) {
      return {
        ok: false,
        error: 'already_in_instance',
        message: 'Pilot is already in a forming or active instance',
      };
    }

    const now = nowFn();
    const id = `inst_${seq++}_${crypto.randomBytes(3).toString('hex')}`;
    const listingTitle =
      typeof title === 'string' && title.trim().length > 0
        ? title.trim().slice(0, 80)
        : `${catalog.name} — ${String(leaderName || pid)}'s Group`;

    const inst = {
      id,
      catalogId: catalog.id,
      title: listingTitle,
      leaderId: pid,
      status: 'forming',
      members: [
        {
          pilotId: pid,
          pilotName: String(leaderName || pid),
          pilotLevel: Math.floor(level),
          role: normalizedRole,
          ready: true,
          joinedAt: now,
        },
      ],
      encounterIndex: -1,
      encounter: null,
      encountersCleared: [],
      totalDamageByPilot: Object.create(null),
      createdAt: now,
      startedAt: null,
      completedAt: null,
      closedAt: null,
    };

    instances.set(id, inst);
    pilotToInstance.set(pid, id);
    return { ok: true, instance: snapshotInstance(inst, now) };
  }

  function joinListing(instanceId, { pilotId, pilotName, pilotLevel, role } = {}) {
    const inst = instances.get(instanceId);
    if (!inst) {
      return { ok: false, error: 'instance_not_found', message: 'Instance listing not found' };
    }
    if (inst.status !== 'forming') {
      return { ok: false, error: 'instance_not_forming', message: `Instance is ${inst.status}, cannot join` };
    }
    const pid = typeof pilotId === 'string' ? pilotId.trim() : '';
    if (!pid) {
      return { ok: false, error: 'invalid_pilot', message: 'pilotId is required' };
    }
    if (inst.members.some(m => m.pilotId === pid)) {
      return { ok: false, error: 'duplicate_member', message: 'Pilot is already in this listing' };
    }
    if (pilotToInstance.has(pid)) {
      return { ok: false, error: 'already_in_instance', message: 'Pilot is already in another instance' };
    }

    const catalog = INSTANCE_CATALOG[inst.catalogId];
    if (inst.members.length >= catalog.maxPlayers) {
      return {
        ok: false,
        error: 'instance_full',
        message: `Instance is full (${catalog.maxPlayers}/${catalog.maxPlayers})`,
      };
    }

    const level = Number(pilotLevel);
    if (!Number.isFinite(level) || level < catalog.minLevel) {
      return {
        ok: false,
        error: 'level_too_low',
        message: `Requires Pilot Level ${catalog.minLevel}+ (got ${String(pilotLevel)})`,
      };
    }

    const normalizedRole = normalizeRole(role);
    if (!normalizedRole) {
      return {
        ok: false,
        error: 'invalid_role',
        message: `Role must be one of: ${ROLES.join(', ')}`,
      };
    }

    const now = nowFn();
    inst.members.push({
      pilotId: pid,
      pilotName: String(pilotName || pid),
      pilotLevel: Math.floor(level),
      role: normalizedRole,
      ready: false,
      joinedAt: now,
    });
    pilotToInstance.set(pid, inst.id);

    return { ok: true, instance: snapshotInstance(inst, now) };
  }

  function leaveListing(instanceId, pilotId) {
    const inst = instances.get(instanceId);
    if (!inst) {
      return { ok: false, error: 'instance_not_found', message: 'Instance not found' };
    }
    const pid = typeof pilotId === 'string' ? pilotId.trim() : '';
    const idx = inst.members.findIndex(m => m.pilotId === pid);
    if (idx === -1) {
      return { ok: false, error: 'not_a_member', message: 'Pilot is not in this instance' };
    }

    const now = nowFn();
    inst.members.splice(idx, 1);
    if (pilotToInstance.get(pid) === inst.id) {
      pilotToInstance.delete(pid);
    }

    if (inst.members.length === 0) {
      inst.status = inst.status === 'active' ? 'abandoned' : 'closed';
      inst.closedAt = now;
      return {
        ok: true,
        closed: true,
        newLeaderId: null,
        instance: snapshotInstance(inst, now),
      };
    }

    let newLeaderId = inst.leaderId;
    if (inst.leaderId === pid) {
      newLeaderId = inst.members[0].pilotId;
      inst.leaderId = newLeaderId;
    }

    return {
      ok: true,
      closed: false,
      newLeaderId,
      instance: snapshotInstance(inst, now),
    };
  }

  function setReady(instanceId, pilotId, ready) {
    const inst = instances.get(instanceId);
    if (!inst) {
      return { ok: false, error: 'instance_not_found', message: 'Instance not found' };
    }
    if (inst.status !== 'forming') {
      return { ok: false, error: 'instance_not_forming', message: 'Ready state can only be changed while forming' };
    }
    const pid = typeof pilotId === 'string' ? pilotId.trim() : '';
    const member = inst.members.find(m => m.pilotId === pid);
    if (!member) {
      return { ok: false, error: 'not_a_member', message: 'Pilot is not in this instance' };
    }

    member.ready = Boolean(ready);
    const now = nowFn();
    const allReady = inst.members.every(m => m.ready);
    return {
      ok: true,
      ready: member.ready,
      allReady,
      instance: snapshotInstance(inst, now),
    };
  }

  function startInstance(instanceId, leaderId) {
    const inst = instances.get(instanceId);
    if (!inst) {
      return { ok: false, error: 'instance_not_found', message: 'Instance not found' };
    }
    if (inst.status !== 'forming') {
      return { ok: false, error: 'instance_not_forming', message: `Cannot start instance in state: ${inst.status}` };
    }
    if (inst.leaderId !== String(leaderId || '').trim()) {
      return { ok: false, error: 'not_leader', message: 'Only the group leader can start the instance' };
    }

    const catalog = INSTANCE_CATALOG[inst.catalogId];
    if (inst.members.length < catalog.minPlayers) {
      return {
        ok: false,
        error: 'not_enough_players',
        message: `Requires at least ${catalog.minPlayers} player(s)`,
      };
    }

    const unready = inst.members.filter(m => !m.ready);
    if (unready.length > 0) {
      return {
        ok: false,
        error: 'members_not_ready',
        message: `Waiting for ${unready.length} member(s) to ready up`,
        unreadyPilots: unready.map(m => m.pilotId),
      };
    }

    const now = nowFn();
    inst.status = 'active';
    inst.startedAt = now;
    inst.encounterIndex = 0;
    inst.encounter = spawnEncounter(catalog, 0, inst.members.length, now);

    return {
      ok: true,
      instance: snapshotInstance(inst, now),
      encounter: snapshotEncounter(inst.encounter, now),
    };
  }

  function damageEncounter(instanceId, pilotId, damage) {
    const inst = instances.get(instanceId);
    if (!inst) {
      return { ok: false, error: 'instance_not_found', message: 'Instance not found' };
    }
    if (inst.status !== 'active' || !inst.encounter) {
      return { ok: false, error: 'instance_not_active', message: 'Instance has no active encounter' };
    }
    const pid = typeof pilotId === 'string' ? pilotId.trim() : '';
    const member = inst.members.find(m => m.pilotId === pid);
    if (!member) {
      return { ok: false, error: 'not_a_member', message: 'Pilot is not in this instance' };
    }
    const dmg = Number(damage);
    if (!Number.isFinite(dmg) || dmg <= 0) {
      return { ok: false, error: 'invalid_damage', message: 'Damage must be a positive number' };
    }

    const now = nowFn();
    const enc = inst.encounter;
    const catalog = INSTANCE_CATALOG[inst.catalogId];
    const appliedDamage = Math.min(enc.hp, dmg);

    enc.hp = Math.max(0, enc.hp - appliedDamage);
    enc.totalDamage += appliedDamage;
    enc.damageByPilot[pid] = (enc.damageByPilot[pid] || 0) + appliedDamage;
    enc.hitsByPilot[pid] = (enc.hitsByPilot[pid] || 0) + 1;
    inst.totalDamageByPilot[pid] = (inst.totalDamageByPilot[pid] || 0) + appliedDamage;

    const prevPhase = enc.phase;
    const nextPhase = computeBossPhase(enc.hp, enc.maxHp);
    const newPhaseTransitions = [];
    if (nextPhase > prevPhase) {
      for (let p = prevPhase + 1; p <= nextPhase; p += 1) {
        const transition = { from: p - 1, to: p, hp: enc.hp, maxHp: enc.maxHp, at: now };
        enc.phaseTransitions.push(transition);
        newPhaseTransitions.push(transition);
      }
      enc.phase = nextPhase;
    }

    let encounterCleared = false;
    let instanceCompleted = false;
    let clearResult = null;

    if (enc.hp <= 0) {
      encounterCleared = true;
      enc.defeatedAt = now;
      const contributions = buildContributions(enc, now);
      const isLastEncounter = inst.encounterIndex >= catalog.encounters.length - 1;
      const encDef = catalog.encounters[inst.encounterIndex];

      inst.encountersCleared.push({
        index: enc.index,
        wingIndex: enc.wingIndex,
        id: enc.id,
        name: enc.name,
        maxHp: enc.maxHp,
        clearedAt: now,
        contributions,
      });

      if (catalog.weeklyLockout) {
        // Raid wing clear: persist weekly lockout per pilot & wing, award guaranteed Ascended drop if not locked.
        const wingIndex = typeof encDef.wingIndex === 'number' ? encDef.wingIndex : enc.index;
        const weekKey = getIsoWeekKey(now);
        const wingRewards = encDef.rewards || catalog.rewards;
        const guaranteedLootTier = encDef.guaranteedLootTier || catalog.guaranteedLootTier;
        const perPilotRewards = {};

        for (const m of inst.members) {
          const existing = checkLockout(m.pilotId, catalog.id, wingIndex, now);
          if (existing.locked) {
            perPilotRewards[m.pilotId] = {
              pilotId: m.pilotId,
              lockedOut: true,
              lootEligible: false,
              guaranteedLootTier: null,
              pilotXp: 0,
              credits: 0,
              novaTokens: 0,
              weekKey,
              wingIndex,
            };
          } else {
            const lockoutKey = makeLockoutKey(m.pilotId, catalog.id, wingIndex, weekKey);
            writeLockoutRecord(lockoutKey, {
              pilotId: m.pilotId,
              catalogId: catalog.id,
              wingIndex,
              wingName: encDef.name,
              weekKey,
              clearedAt: now,
              instanceId: inst.id,
            });
            perPilotRewards[m.pilotId] = {
              pilotId: m.pilotId,
              lockedOut: false,
              lootEligible: true,
              guaranteedLootTier,
              pilotXp: wingRewards.pilotXp,
              credits: wingRewards.credits,
              novaTokens: wingRewards.novaTokens,
              weekKey,
              wingIndex,
            };
          }
        }

        clearResult = {
          instanceId: inst.id,
          catalogId: catalog.id,
          catalogName: catalog.name,
          type: catalog.type,
          wingIndex,
          wingName: encDef.name,
          weekKey,
          isFinalClear: isLastEncounter,
          guaranteedLootTier,
          rewards: Object.assign({}, wingRewards),
          perPilotRewards,
          contributions,
          clearedAt: now,
        };

        if (onClear) {
          onClear(clearResult);
        }
      } else if (isLastEncounter) {
        // Strike final clear: award guaranteed loot tier + Pilot XP + Credits + Nova Tokens.
        const perPilotRewards = {};
        for (const m of inst.members) {
          perPilotRewards[m.pilotId] = {
            pilotId: m.pilotId,
            lockedOut: false,
            lootEligible: true,
            guaranteedLootTier: catalog.guaranteedLootTier,
            pilotXp: catalog.rewards.pilotXp,
            credits: catalog.rewards.credits,
            novaTokens: catalog.rewards.novaTokens,
          };
        }

        clearResult = {
          instanceId: inst.id,
          catalogId: catalog.id,
          catalogName: catalog.name,
          type: catalog.type,
          wingIndex: null,
          wingName: null,
          weekKey: getIsoWeekKey(now),
          isFinalClear: true,
          guaranteedLootTier: catalog.guaranteedLootTier,
          rewards: Object.assign({}, catalog.rewards),
          perPilotRewards,
          contributions,
          clearedAt: now,
        };

        if (onClear) {
          onClear(clearResult);
        }
      }

      if (isLastEncounter) {
        instanceCompleted = true;
        inst.status = 'completed';
        inst.completedAt = now;
        for (const m of inst.members) {
          if (pilotToInstance.get(m.pilotId) === inst.id) {
            pilotToInstance.delete(m.pilotId);
          }
        }
      } else {
        inst.encounterIndex += 1;
        inst.encounter = spawnEncounter(catalog, inst.encounterIndex, inst.members.length, now);
      }
    }

    return {
      ok: true,
      appliedDamage,
      bossHp: encounterCleared ? 0 : enc.hp,
      bossMaxHp: enc.maxHp,
      phase: enc.phase,
      phaseTransitions: newPhaseTransitions,
      encounterCleared,
      instanceCompleted,
      clearResult,
      instance: snapshotInstance(inst, now),
    };
  }

  function listPublic(pilotId) {
    const now = nowFn();
    const weekKey = getIsoWeekKey(now);
    const pid = typeof pilotId === 'string' ? pilotId.trim() : '';

    const catalog = Object.values(INSTANCE_CATALOG).map(c => ({
      id: c.id,
      name: c.name,
      type: c.type,
      description: c.description,
      minLevel: c.minLevel,
      minPlayers: c.minPlayers,
      maxPlayers: c.maxPlayers,
      recommendedPlayers: c.recommendedPlayers,
      estimatedMinutes: c.estimatedMinutes,
      weeklyLockout: c.weeklyLockout,
      guaranteedLootTier: c.guaranteedLootTier,
      rewards: Object.assign({}, c.rewards),
      encounters: c.encounters.map(e => ({
        index: e.index,
        wingIndex: typeof e.wingIndex === 'number' ? e.wingIndex : null,
        id: e.id,
        name: e.name,
        bossName: e.bossName || e.name,
        bossHull: e.bossHull || 'frigate',
        escorts: typeof e.escorts === 'number' ? e.escorts : 2,
        kind: e.kind,
        baseHp: e.baseHp,
      })),
    }));

    const listings = [];
    for (const inst of instances.values()) {
      if (inst.status === 'forming') {
        listings.push(snapshotInstance(inst, now));
      }
    }
    listings.sort((a, b) => b.createdAt - a.createdAt);

    let activeInstance = null;
    if (pid && pilotToInstance.has(pid)) {
      const activeId = pilotToInstance.get(pid);
      const inst = instances.get(activeId);
      if (inst && (inst.status === 'forming' || inst.status === 'active')) {
        activeInstance = snapshotInstance(inst, now);
      }
    }

    const lockouts = [];
    if (pid) {
      for (const c of Object.values(INSTANCE_CATALOG)) {
        if (!c.weeklyLockout) continue;
        for (const enc of c.encounters) {
          const wingIndex = typeof enc.wingIndex === 'number' ? enc.wingIndex : enc.index;
          const status = checkLockout(pid, c.id, wingIndex, now);
          lockouts.push({
            catalogId: c.id,
            catalogName: c.name,
            wingIndex,
            wingName: enc.name,
            weekKey: status.weekKey,
            locked: status.locked,
            clearedAt: status.clearedAt,
          });
        }
      }
    }

    return {
      weekKey,
      roles: ROLES,
      catalog,
      listings,
      activeInstance,
      lockouts,
    };
  }

  function getInstance(instanceId) {
    const inst = instances.get(instanceId);
    return inst ? snapshotInstance(inst, nowFn()) : null;
  }

  function getActiveInstanceForPilot(pilotId) {
    const pid = typeof pilotId === 'string' ? pilotId.trim() : '';
    if (!pid || !pilotToInstance.has(pid)) return null;
    const inst = instances.get(pilotToInstance.get(pid));
    if (!inst || (inst.status !== 'forming' && inst.status !== 'active')) return null;
    return snapshotInstance(inst, nowFn());
  }

  return {
    createListing,
    joinListing,
    leaveListing,
    setReady,
    startInstance,
    damageEncounter,
    damageBoss: damageEncounter,
    checkLockout,
    listPublic,
    getInstance,
    getActiveInstanceForPilot,
  };
}

module.exports = {
  INSTANCE_CATALOG,
  ROLES,
  LOCKOUT_TABLE,
  getIsoWeekKey,
  scaleBossHp,
  createInstanceManager,
};
