'use strict';

/**
 * QUB3 Update 5 — Expanded Galaxy Graph & 3D Star Map
 * Pure CommonJS, zero external dependencies (Node.js v20+).
 *
 * Extends the core 4 sectors (hub, haven, drift, rim) with 3 frontier sectors:
 * - foundry (The Foundry): industrial ore belt, high Pyrite/Pyrene & Qubite yield
 * - abyss   (Velvet Abyss): synthwave nebula fishing sanctuary
 * - reach   (Shattered Reach): derelict capital graveyard, high-tier salvage/hacking, PvP
 */

const SECTORS = Object.freeze({
  hub: Object.freeze({
    id: 'hub',
    name: 'The Hub',
    subtitle: 'Central Station & Trade Concourse',
    description:
      'Every trip starts and ends at the station here. Unload into your vault, refine, craft, trade and choose a gate.',
    coords: Object.freeze({ x: 0, y: 0, z: 0 }),
    security: 1.0,
    securityBand: 'high',
    pvp: false,
    safe: true,
    threat: 'none',
    color: '#6ce5ff',
    tags: Object.freeze(['station', 'trade', 'crafting', 'social']),
    resources: Object.freeze([]),
    gates: Object.freeze(['haven', 'drift', 'rim']),
  }),

  haven: Object.freeze({
    id: 'haven',
    name: 'Haven',
    subtitle: 'Sheltered Belt & Beginner Ring',
    description: 'Calm asteroid ring with Ferrite and Lumen seams and peaceful fishing pockets. No hostile fire.',
    coords: Object.freeze({ x: -42, y: 12, z: -28 }),
    security: 0.9,
    securityBand: 'high',
    pvp: false,
    safe: true,
    threat: 'none',
    color: '#7ef29d',
    tags: Object.freeze(['mining', 'fishing', 'beginner']),
    resources: Object.freeze(['ferrite', 'lumen']),
    gates: Object.freeze(['hub', 'abyss']),
  }),

  drift: Object.freeze({
    id: 'drift',
    name: 'The Drift',
    subtitle: 'Contested Wreckage & Mid-Tier Belt',
    description: 'Scavenger corridor patrolled by raiders. Steady Pyrene veins, pirate salvage and data-hack nodes.',
    coords: Object.freeze({ x: 46, y: -8, z: -32 }),
    security: 0.5,
    securityBand: 'medium',
    pvp: false,
    safe: false,
    threat: 'medium',
    color: '#ffd166',
    tags: Object.freeze(['mining', 'salvage', 'hacking', 'pirates']),
    resources: Object.freeze(['ferrite', 'lumen', 'pyrene', 'scrap', 'circuitry']),
    gates: Object.freeze(['hub', 'foundry', 'abyss', 'reach']),
  }),

  rim: Object.freeze({
    id: 'rim',
    name: 'Black Rim',
    subtitle: 'PvE Endgame Qubite Expanse (Lv 50–60)',
    description:
      'Deep PvE endgame frontier (Lv 50–60) where elite Hunter patrols and the Black Crown guard Qubite and Prismatic seams.',
    coords: Object.freeze({ x: 18, y: -24, z: 58 }),
    security: 0.1,
    securityBand: 'pve-endgame',
    pvp: false,
    safe: false,
    threat: 'high',
    color: '#b48cff',
    tags: Object.freeze(['mining', 'combat', 'pve-endgame', 'hunters']),
    resources: Object.freeze(['pyrene', 'qubite', 'prism', 'core', 'hcore']),
    gates: Object.freeze(['hub', 'foundry', 'reach']),
  }),

  foundry: Object.freeze({
    id: 'foundry',
    name: 'The Foundry',
    subtitle: 'Dense Industrial Ore Belt',
    description:
      'Scorched industrial extraction zone rich in Pyrite/Pyrene and Qubite veins under medium pirate pressure.',
    coords: Object.freeze({ x: 74, y: 14, z: 24 }),
    security: 0.4,
    securityBand: 'low',
    pvp: false,
    safe: false,
    threat: 'medium',
    color: '#ff8a4c',
    tags: Object.freeze(['mining', 'industrial', 'pirates', 'frontier']),
    resources: Object.freeze(['ferrite', 'pyrene', 'qubite']),
    yieldMultiplier: Object.freeze({ ferrite: 1.25, pyrene: 1.6, qubite: 1.4 }),
    gates: Object.freeze(['drift', 'rim']),
  }),

  abyss: Object.freeze({
    id: 'abyss',
    name: 'Velvet Abyss',
    subtitle: 'Synthwave Nebula Fishing Sanctuary',
    description: 'Luminous violet-teal cloud sanctuary teeming with rare and legendary astral fish.',
    coords: Object.freeze({ x: -16, y: 38, z: -64 }),
    security: 0.8,
    securityBand: 'high',
    pvp: false,
    safe: true,
    threat: 'low',
    color: '#ff66d9',
    tags: Object.freeze(['fishing', 'sanctuary', 'nebula', 'frontier']),
    resources: Object.freeze(['lumen', 'aetherium', 'gas_velvet', 'drift_eel', 'drift_manta', 'drift_whale']),
    fishingRarityBonus: 1.75,
    gates: Object.freeze(['haven', 'drift']),
  }),

  reach: Object.freeze({
    id: 'reach',
    name: 'Shattered Reach',
    subtitle: 'Derelict Capital Graveyard',
    description: 'Broken dreadnought hulks packed with high-tier salvage and encrypted vaults. Open PvP.',
    coords: Object.freeze({ x: 68, y: -32, z: 72 }),
    security: 0.0,
    securityBand: 'null',
    pvp: true,
    safe: false,
    threat: 'extreme',
    color: '#ff4d6d',
    tags: Object.freeze(['salvage', 'hacking', 'pvp', 'derelict', 'frontier']),
    resources: Object.freeze(['scrap', 'circuitry', 'core', 'hcore']),
    salvageYieldMultiplier: 1.75,
    hackTierBonus: 2,
    gates: Object.freeze(['drift', 'rim']),
  }),
});

const SECTOR_IDS = Object.freeze(Object.keys(SECTORS));

const WARFRONT_SECTOR = Object.freeze({
  id: 'crucible',
  name: 'The Crucible',
  subtitle: 'Persistent 2-Team Auto-Balanced PvPvE Warfront',
  description:
    'Contested crimson-cyan synthwave warfront where Solaris Vanguard and Obsidian Syndicate clash over Keeps, Supply Depots, and the Central Spire.',
  coords: Object.freeze({ x: 0, y: 36, z: 92 }),
  security: 0.0,
  securityBand: 'warfront',
  pvp: true,
  teamWarfront: true,
  safe: false,
  threat: 'extreme',
  color: '#ff4db8',
  tags: Object.freeze(['warfront', 'pvpve', 'team-pvp', 'objectives']),
  resources: Object.freeze(['pyrene', 'qubite', 'scrap', 'circuitry']),
  gates: Object.freeze(['hub']),
  warfrontObjectives: Object.freeze({
    central_spire: Object.freeze({
      id: 'central_spire',
      name: 'Central Spire',
      type: 'grand_keep',
      pos: Object.freeze([0, 40, 0]),
      radius: 170,
    }),
    north_bastion: Object.freeze({
      id: 'north_bastion',
      name: 'North Bastion',
      type: 'keep',
      pos: Object.freeze([0, 20, -680]),
      radius: 140,
    }),
    south_citadel: Object.freeze({
      id: 'south_citadel',
      name: 'South Citadel',
      type: 'keep',
      pos: Object.freeze([0, 20, 680]),
      radius: 140,
    }),
    alpha_refinery: Object.freeze({
      id: 'alpha_refinery',
      name: 'Alpha Refinery',
      type: 'supply_depot',
      pos: Object.freeze([-620, -10, 0]),
      radius: 110,
    }),
    beta_relay: Object.freeze({
      id: 'beta_relay',
      name: 'Beta Relay',
      type: 'supply_depot',
      pos: Object.freeze([620, -10, 0]),
      radius: 110,
    }),
  }),
});

function getWarfrontSector() {
  return WARFRONT_SECTOR;
}

function getSectorOrWarfront(sectorId) {
  if (sectorId === 'crucible') return WARFRONT_SECTOR;
  return getSector(sectorId);
}

function getSector(sectorId) {
  if (typeof sectorId !== 'string') return null;
  return SECTORS[sectorId] || null;
}

function listSectors() {
  return SECTOR_IDS.map(id => SECTORS[id]);
}

function getAdjacent(sectorId) {
  const sector = getSector(sectorId);
  return sector ? sector.gates.slice() : [];
}

function areLinked(fromId, toId) {
  const from = getSector(fromId);
  if (!from || !getSector(toId)) return false;
  return from.gates.includes(toId);
}

function distance3D(fromId, toId) {
  const a = getSector(fromId);
  const b = getSector(toId);
  if (!a || !b) return NaN;
  const dx = b.coords.x - a.coords.x;
  const dy = b.coords.y - a.coords.y;
  const dz = b.coords.z - a.coords.z;
  return Math.round(Math.hypot(dx, dy, dz) * 100) / 100;
}

/**
 * BFS shortest-path route planner between two sectors.
 * Optional constraints:
 *   - avoidPvp: boolean (skip intermediate/target PvP sectors)
 *   - minSecurity: number (minimum security rating along the path)
 */
function findRoute(fromId, toId, options = {}) {
  const start = getSector(fromId);
  const goal = getSector(toId);
  if (!start) {
    return { ok: false, error: 'unknown_origin', from: fromId, to: toId, path: [] };
  }
  if (!goal) {
    return { ok: false, error: 'unknown_destination', from: fromId, to: toId, path: [] };
  }

  const avoidPvp = Boolean(options.avoidPvp);
  const minSecurity = typeof options.minSecurity === 'number' ? options.minSecurity : -1;

  const isAllowed = (sector, isStart) => {
    if (isStart) return true;
    if (avoidPvp && sector.pvp) return false;
    if (sector.security < minSecurity) return false;
    return true;
  };

  if (fromId === toId) {
    return {
      ok: true,
      from: fromId,
      to: toId,
      path: [fromId],
      hops: 0,
      totalDistance: 0,
      crossesPvp: Boolean(start.pvp),
      minSecurity: start.security,
    };
  }

  if (!isAllowed(goal, false)) {
    return { ok: false, error: 'no_safe_route', from: fromId, to: toId, path: [] };
  }

  const queue = [[fromId]];
  const visited = new Set([fromId]);

  while (queue.length > 0) {
    const path = queue.shift();
    const currentId = path[path.length - 1];
    const current = SECTORS[currentId];

    for (const nextId of current.gates) {
      if (visited.has(nextId)) continue;
      const nextSector = SECTORS[nextId];
      if (!nextSector || !isAllowed(nextSector, false)) continue;

      const nextPath = path.concat(nextId);
      if (nextId === toId) {
        let totalDistance = 0;
        let crossesPvp = false;
        let lowestSec = Infinity;
        for (let i = 0; i < nextPath.length; i++) {
          const s = SECTORS[nextPath[i]];
          if (s.pvp) crossesPvp = true;
          if (s.security < lowestSec) lowestSec = s.security;
          if (i > 0) totalDistance += distance3D(nextPath[i - 1], nextPath[i]);
        }
        return {
          ok: true,
          from: fromId,
          to: toId,
          path: nextPath,
          hops: nextPath.length - 1,
          totalDistance: Math.round(totalDistance * 100) / 100,
          crossesPvp,
          minSecurity: lowestSec,
        };
      }

      visited.add(nextId);
      queue.push(nextPath);
    }
  }

  return { ok: false, error: 'no_route', from: fromId, to: toId, path: [] };
}

/**
 * Builds the 3D Star Map snapshot payload for the Unity M-key Star Map.
 * @param {Record<string, number>} sectorCounts Map of sectorId -> active pilot count
 * @param {Array<{id?: string, sector: string, type?: string, title?: string, endsAt?: number}>} activeEvents
 */
function starMapSnapshot(sectorCounts = {}, activeEvents = []) {
  const counts = sectorCounts && typeof sectorCounts === 'object' ? sectorCounts : {};
  const events = Array.isArray(activeEvents) ? activeEvents : [];

  const eventsBySector = {};
  for (const ev of events) {
    if (!ev || typeof ev.sector !== 'string' || !SECTORS[ev.sector]) continue;
    if (!eventsBySector[ev.sector]) eventsBySector[ev.sector] = [];
    eventsBySector[ev.sector].push({
      id: ev.id || `${ev.sector}:${ev.type || 'event'}`,
      sector: ev.sector,
      type: ev.type || 'anomaly',
      title: ev.title || 'Sector Event',
      endsAt: typeof ev.endsAt === 'number' ? ev.endsAt : null,
    });
  }

  let totalPilots = 0;
  const nodes = SECTOR_IDS.map(id => {
    const s = SECTORS[id];
    const pilots = Math.max(0, Math.floor(Number(counts[id]) || 0));
    totalPilots += pilots;
    return {
      id: s.id,
      name: s.name,
      subtitle: s.subtitle,
      description: s.description,
      coords: { x: s.coords.x, y: s.coords.y, z: s.coords.z },
      security: s.security,
      securityBand: s.securityBand,
      pvp: s.pvp,
      safe: s.safe,
      threat: s.threat,
      color: s.color,
      tags: s.tags.slice(),
      resources: s.resources.slice(),
      gates: s.gates.slice(),
      pilots,
      events: eventsBySector[id] ? eventsBySector[id].slice() : [],
    };
  });

  const seenEdges = new Set();
  const edges = [];
  for (const fromId of SECTOR_IDS) {
    const from = SECTORS[fromId];
    for (const toId of from.gates) {
      const key = fromId < toId ? `${fromId}::${toId}` : `${toId}::${fromId}`;
      if (seenEdges.has(key)) continue;
      seenEdges.add(key);
      const to = SECTORS[toId];
      edges.push({
        from: fromId,
        to: toId,
        distance: distance3D(fromId, toId),
        crossesPvp: Boolean(from.pvp || to.pvp),
      });
    }
  }

  return {
    generatedAt: Date.now(),
    nodes,
    edges,
    totals: {
      sectors: nodes.length,
      totalPilots,
      activeEventCount: Object.values(eventsBySector).reduce((n, list) => n + list.length, 0),
    },
  };
}

module.exports = {
  SECTORS,
  SECTOR_IDS,
  WARFRONT_SECTOR,
  getSector,
  getWarfrontSector,
  getSectorOrWarfront,
  listSectors,
  getAdjacent,
  areLinked,
  distance3D,
  findRoute,
  starMapSnapshot,
};
