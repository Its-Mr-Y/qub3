// Opt-in additive native Hub protocol. Accounts, simulation and persistence stay in server.js.
'use strict';
const { gasForCloud } = require('./mmo/bio.js');
const NAME = 'qub3-native',
  MAJOR = 1,
  MINOR = 13;
const catalogHash = require('node:crypto')
  .createHash('sha256')
  .update(require('node:fs').readFileSync(require('node:path').join(__dirname, 'shared.js')))
  .digest('hex');
const serviceOperations = new Set([
  'starter',
  'buy',
  'upgrade',
  'lo',
  'mount',
  'craft',
  'fit',
  'sell',
  'refine',
  'postBook',
  'postOrder',
  'workshopItem',
  'equipLivery',
  'project',
  'license',
]);
// Not baseline 1.2 services: each group requires its own opt-in and correlation.
const marketOperations = new Set(['dockQuote', 'dockTrade']);
const pilotOperations = new Set(['setPilot', 'equipDashboard']);
const fishingOperations = new Set(['fishx', 'fishTag', 'fishKeep', 'fishMark']);
// Real mining7, social8, matches9, salvage10 and races11 inherit prior features.
const socialOperations = new Set(['chat', 'pcreate', 'pjoin', 'pleave', 'pinvite']);
const tutorialOperations = new Set(['tutorial', 'tutoffer', 'tutdone']);
function tutorial(protocol) {
  return race(protocol) && protocol.minor >= 12 && protocol.features.includes('tutorial-intent');
}
function race(protocol) {
  return salvage(protocol) && protocol.minor >= 11 && protocol.features.includes('race-intent');
}
const salvageOperations = new Set(['hack', 'hackdone', 'hackx']);
const competitiveOperations = new Set(['queue', 'cancel', 'practice', 'duelchallenge', 'duelaccept', 'duelcancel']);
function salvage(protocol) {
  return (
    competitive(protocol) &&
    protocol.minor >= 10 &&
    protocol.minor <= MINOR &&
    protocol.features.includes('salvage-intent')
  );
}
function fishing(protocol) {
  return !!protocol && protocol.minor >= 6 && protocol.features.includes('fishing-intent');
}
function mining(protocol) {
  return fishing(protocol) && protocol.minor >= 7 && protocol.features.includes('mining-intent');
}
function social(protocol) {
  return (
    !!protocol &&
    protocol.minor >= 8 &&
    protocol.minor <= MINOR &&
    Array.isArray(protocol.features) &&
    mining(protocol) &&
    [
      'hub-flight',
      'account-cookie',
      'world-chunks',
      'ack-replay',
      'hub-docking',
      'hub-services',
      'sector-travel',
      'combat-fire',
      'skill-requests',
      'sector-social',
    ].every(feature => protocol.features.includes(feature))
  );
}
function competitive(protocol) {
  return (
    social(protocol) &&
    protocol.minor >= 9 &&
    protocol.minor <= MINOR &&
    protocol.features.includes('competitive-match')
  );
}
// Version 1.13 adds only the original catalog ship-trial request; the server
// retains authority over the private practice match and its loadout/rewards.
function trial(protocol) {
  return tutorial(protocol) && protocol.minor >= 13 && protocol.features.includes('ship-trial');
}
function trialAction(protocol, message) {
  return (
    trial(protocol) &&
    message &&
    !Array.isArray(message) &&
    message.t === 'trial' &&
    typeof message.hull === 'string' &&
    ['fighter', 'interceptor', 'frigate'].includes(message.hull)
  );
}
// Opt-in station command correlation. Not tied to a minor: the client lists
// 'station-correlation' in request.capabilities and the server echoes it in features.
const { CAPABILITY: GATE_ORBIT } = require('./greenhouse-orbit.cjs');
const CORRELATION = 'station-correlation';
function correlation(protocol) {
  return (
    !!protocol &&
    protocol.minor >= 2 &&
    Array.isArray(protocol.features) &&
    protocol.features.includes('hub-services') &&
    protocol.features.includes(CORRELATION)
  );
}
// Valid client command id: string 1-32 chars of [A-Za-z0-9_.:-], or integer 0..2^31-1. Else undefined.
function commandId(value) {
  if (typeof value === 'string') return /^[A-Za-z0-9_.:-]{1,32}$/.test(value) ? value : undefined;
  return Number.isSafeInteger(value) && value >= 0 && value <= 2147483647 ? value : undefined;
}
function allows(protocol, operation) {
  if (!protocol || !Array.isArray(protocol.features)) return ['ping', 'sector', 'in', 'leave'].includes(operation);
  if (pilotOperations.has(operation))
    return (
      protocol.minor >= 12 &&
      protocol.minor <= MINOR &&
      correlation(protocol) &&
      protocol.features.includes('account-cookie') &&
      protocol.features.includes('account-naming') &&
      protocol.features.includes('pilot-style')
    );
  if (marketOperations.has(operation)) return correlation(protocol) && protocol.features.includes('hub-market');
  return (
    ['ping', 'sector', 'in', 'leave', 'bio'].includes(operation) ||
    (operation === 'pname' &&
      protocol.minor >= 2 &&
      protocol.features.includes('account-cookie') &&
      protocol.features.includes('account-naming')) ||
    (protocol.minor >= 2 && protocol.features.includes('hub-services') && serviceOperations.has(operation)) ||
    (protocol.minor >= 3 && protocol.features.includes('sector-travel') && ['rimok', 'unstuck'].includes(operation)) ||
    (fishing(protocol) && fishingOperations.has(operation)) ||
    (social(protocol) && socialOperations.has(operation)) ||
    (competitive(protocol) && competitiveOperations.has(operation)) ||
    (salvage(protocol) && salvageOperations.has(operation)) ||
    (trial(protocol) && operation === 'trial') ||
    (tutorial(protocol) && tutorialOperations.has(operation))
  );
}
function negotiate(request, enabled) {
  if (request === undefined) return { legacy: true };
  if (!enabled) return { error: 'Native preview is disabled on this server.' };
  if (
    !request ||
    request.name !== NAME ||
    request.major !== MAJOR ||
    !Number.isSafeInteger(request.minor) ||
    request.minor < 0
  )
    return { error: 'Unsupported client protocol. Expected qub3-native 1.x.' };
  return {
    protocol: {
      name: NAME,
      major: MAJOR,
      minor: Math.min(request.minor, MINOR),
      ...(request.minor >= 2 ? { catalogHash } : {}),
      features: [
        'hub-flight',
        'account-cookie',
        'world-chunks',
        'ack-replay',
        ...(request.minor >= 1 ? ['hub-docking'] : []),
        ...(request.minor >= 2 ? ['hub-services', 'account-naming'] : []),
        ...(request.minor >= 3 ? ['sector-travel'] : []),
        ...(request.minor >= 3 && Array.isArray(request.capabilities) && request.capabilities.includes('greenhouse')
          ? ['greenhouse']
          : []),
        ...(request.minor >= 3 &&
        Array.isArray(request.capabilities) &&
        request.capabilities.includes('greenhouse') &&
        request.capabilities.includes(GATE_ORBIT)
          ? [GATE_ORBIT]
          : []),
        ...(request.minor >= 4 ? ['combat-fire'] : []),
        ...(request.minor >= 5 ? ['skill-requests'] : []),
        ...(request.minor >= 6 ? ['fishing-intent'] : []),
        ...(request.minor >= 7 ? ['mining-intent'] : []),
        ...(request.minor >= 8 ? ['sector-social'] : []),
        ...(request.minor >= 9 ? ['competitive-match'] : []),
        ...(request.minor >= 10 ? ['salvage-intent'] : []),
        ...(request.minor >= 11 ? ['race-intent'] : []),
        ...(request.minor >= 12 ? ['tutorial-intent'] : []),
        ...(request.minor >= 13 ? ['ship-trial'] : []),
        ...(request.minor >= 2 && Array.isArray(request.capabilities) && request.capabilities.includes(CORRELATION)
          ? [
              ...(request.minor >= 12 && request.capabilities.includes('pilot-style') ? ['pilot-style'] : []),
              ...(request.capabilities.includes('hub-market') ? ['hub-market'] : []),
              CORRELATION,
            ]
          : []),
      ],
    },
  };
}
// Retained v32.4 menus accept an absent buff, but index JSON null as an object.
// Adapt only native wire snapshots: active ration data and browser frames stay exact.
function bioPublication(protocol, frame) {
  if (!protocol || frame.t !== 'bio_state' || frame.buff !== null) return frame;
  const { buff, ...snapshot } = frame;
  return snapshot;
}
function racePublication(protocol, match, ship, frame) {
  if (
    !protocol ||
    protocol.minor < 11 ||
    !salvage(protocol) ||
    !protocol.features.includes('race-intent') ||
    !match ||
    !ship ||
    !['race', 'rboard'].includes(frame.t)
  )
    return frame;
  // Add scope only at serialization, after original raceTick/raceBoard produced the result.
  return { ...frame, mid: match.id, sp: ship.spawnN, sector: match.sector };
}
function flight(S, s, protocol) {
  const handling = s.mount ? S.mountHandling(s.lo.hull, s.mount, s.cargoUnits) : { brake: 1, turn: 1 };
  return {
    gravity: s.gravity ? s.gravity.toArray() : [0, 0, 0],
    ...(s.gravityCarry ? { gravityCarry: true } : {}),
    speed: s.st.spd,
    turn: s.st.turn,
    radius: s.r,
    handling,
    hub: !!s.hub,
    ...(protocol?.minor >= 3 && protocol.features.includes('sector-travel') ? { free: s.free || 0 } : {}),
    boosting: !!s.boosting,
    landingHeight: S.landingHeight(s.lo),
  };
}
// Keep <=1.5 masks exact. 1.5 admits only three source skill slots; 1.6 adds tool32.
function inputMask(protocol) {
  return (
    64 |
    128 |
    512 |
    (protocol.minor >= 1 && protocol.features.includes('hub-docking') ? 256 : 0) |
    (protocol.minor >= 4 && protocol.features.includes('combat-fire') ? 1 | 2 : 0) |
    (protocol.minor >= 5 && protocol.features.includes('skill-requests') ? 4 | 8 | 16 : 0) |
    (fishing(protocol) ? 32 : 0)
  );
}
// Only a primary press with the original fitted rig and a sector may reach fishIn.
// A malformed tool combination must not fall through into mining or weapon fire.
// The browser command path never calls this helper.
function fishingFlags(protocol, flags, rig, sector) {
  if (!fishing(protocol) || !(flags & 32)) return flags;
  return rig && sector && (flags & 3) === 1 ? flags : flags & ~(32 | 1 | 2);
}
// 1.7 only. Original non-rig tool32|1 and 32|2 both mine; never fall through
// to weapon fire when fit/context is missing or invalid. 1.6's rig-only sanitizer
// remains byte-for-byte the path for earlier clients. Source CRAFT is server-owned.
function miningFlags(protocol, flags, rig, sector, fit, catalog) {
  if (!mining(protocol)) return fishingFlags(protocol, flags, rig, sector);
  if (!(flags & 32)) return flags;
  if (!sector || !(flags & 3)) return flags & ~(32 | 1 | 2);
  if (rig) return catalog?.[fit?.tool]?.fam === 'rig' && (flags & 3) === 1 ? flags : flags & ~(32 | 1 | 2);
  if (!fit || typeof fit !== 'object' || Array.isArray(fit) || !Object.hasOwn(fit, 'tool'))
    return flags & ~(32 | 1 | 2);
  const tool = fit.tool;
  if (
    tool != null &&
    tool !== '' &&
    !(typeof tool === 'string' && catalog?.[tool]?.slot === 'tool' && catalog[tool].fam === 'mlaser')
  )
    return flags & ~(32 | 1 | 2);
  return flags;
}
function fishingAction(protocol, message, match, ship) {
  return (
    !protocol ||
    (fishing(protocol) &&
      Number.isSafeInteger(message.mid) &&
      Number.isSafeInteger(message.sp) &&
      message.mid === match.id &&
      message.sp === ship.spawnN)
  );
}
function salvageAction(protocol, message, match, ship) {
  if (!protocol) return true;
  if (
    !salvage(protocol) ||
    !Number.isSafeInteger(message.mid) ||
    !Number.isSafeInteger(message.sp) ||
    message.mid !== match?.id ||
    message.sp !== ship?.spawnN ||
    !match?.sector ||
    !ship?.alive
  )
    return false;
  if (message.t === 'hack') return Number.isSafeInteger(message.id) && message.id >= 0;
  if (message.t === 'hackx') return !!ship.hack;
  if (message.t !== 'hackdone' || !ship.hack) return false;
  const n = ship.hack.pz.w * ship.hack.pz.h;
  return (
    Array.isArray(message.clicks) &&
    message.clicks.length === n &&
    message.clicks.every(x => Number.isInteger(x) && x >= 0 && x < 4)
  );
}
function salvageReceipt(protocol, match, ship, message) {
  return salvage(protocol) ? { ...message, mid: match.id, sp: ship.spawnN } : message;
}
function* world(S, M, protocol, gateOrbit) {
  const travel = protocol?.minor >= 3 && protocol.features.includes('sector-travel');
  const arena = competitive(protocol) && !M.sector && ['tdm', 'dom', 'solo', 'duel'].includes(M.mode);
  const lesson = tutorial(protocol) && M.tut === true && M.mode === 'tut' && !M.sector;
  if (
    travel &&
    ![
      'hub',
      'haven',
      'quarry',
      'abyss',
      'drift',
      'foundry',
      'reach',
      'rim',
      'crucible',
      'strike',
      'gravlab',
      'greenhouse',
    ].includes(M.sector) &&
    !arena &&
    !lesson
  )
    throw new Error('Unknown native sector');
  yield {
    t: 'nw',
    begin: true,
    mid: M.id,
    mode: M.mode,
    ...(lesson ? { tutorial: true, bodyCount: 0, voxelIntegers: 0, clouds: [] } : {}),
    ...((M.sector || arena) && travel
      ? {
          sector: M.sector || (arena ? M.mode : undefined),
          bodyCount: M.rocks.length,
          voxelIntegers: M.rocks.reduce((sum, a) => sum + (a.vox?.length || 0), 0),
          clouds: arena
            ? []
            : M.clouds.map(c => {
                const gas = gasForCloud(M.sector, c.id);
                return {
                  id: c.id,
                  p: c.c.toArray(),
                  r: c.r,
                  kind: c.kind,
                  ...(gas ? { gasId: gas.id, gasName: gas.name } : {}),
                };
              }),
        }
      : {}),
    bound: arena || lesson ? S.ARENA : M.bound,
    voxelSize: S.AST_V,
    gravity: !!M.cfg?.gravity,
    gravityScale: M.cfg?.gravity ? (M.cfg.gravityScale ?? 1) : 0,
    torus: S.RING,
    ...(M.sector === 'hub' && protocol?.features.includes(GATE_ORBIT) && gateOrbit ? { gateOrbit } : {}),
    gates:
      arena || lesson
        ? []
        : M.gates
            .filter(g => g.to !== 'greenhouse' || protocol?.features.includes('greenhouse'))
            .map(g => ({ p: g.p.toArray(), to: g.to })),
    // The original track is cleared against rocks in Match; never synthesize rings here.
    ...(race(protocol) && M.track && M.sector
      ? {
          raceCourse: {
            name: S.RACES[M.mode].name,
            tag: S.RACES[M.mode].tag,
            par: S.RACES[M.mode].par,
            gates: M.track.gates.map(g => ({ c: g.c, n: g.n, r: g.r })),
          },
        }
      : {}),
  };
  for (let id = 0; id < M.rocks.length; id++) {
    const a = M.rocks[id],
      kind = a.hubShape || (a.hubHalo ? 'halo' : a.hubBox ? 'box' : a.idx ? 'voxels' : 'sphere');
    yield {
      t: 'nw',
      mid: M.id,
      body: {
        id,
        kind,
        p: a.c.toArray(),
        r: a.r,
        half: a.half?.toArray(),
        ...(travel && a.vox
          ? {
              sourceKind: a.hulk ? 'hulk' : 'asteroid',
              sourceId: a.id,
              voxelIntegers: a.vox.length,
              ...(a.hulk ? {} : { tint: a.tint }),
            }
          : {}),
      },
    };
    // Keep each frame bounded; typed arrays are expanded deliberately, not serialized as objects.
    if (a.vox)
      for (let offset = 0; offset < a.vox.length; offset += 4096)
        yield { t: 'nw', mid: M.id, id, offset, vox: Array.from(a.vox.slice(offset, offset + 4096)) };
  }
  yield { t: 'nw', mid: M.id, end: true };
}
// Optional presentation-only tail on native 1.3 snapshot rows. Never mutate the
// shared snapshot: legacy browser/native <=1.2 must retain byte-identical JSON.
// Browser addShip reconstructs stats/worldStats, then overlays info.st for
// mounted ships and range drones. Ordinary pirate HP keeps its original scale.
// Use pure existing shared rules, never newShip (which would consume game RNG).
function actorDamageMaximum(S, s) {
  if (s.mount || s.rangeHome) return s.st.hp;
  const lo = S.cleanLo(s.lo);
  const actor = {
    npcKind: s.npcKind,
    st: S.stats(lo, s.up || {}, !!(s.decoy && s.owner ? s.owner.human : s.human)),
    def: S.HULLS[lo.hull],
  };
  S.worldStats(actor);
  return actor.st.hp;
}
function actorSnapshot(snapshot, ships, protocol, S) {
  if (snapshot.t !== 's' || !(protocol?.minor >= 3 && protocol.features.includes('sector-travel'))) return snapshot;
  const byId = new Map(ships.map(s => [s.id, s]));
  return {
    ...snapshot,
    s: snapshot.s.map(row => {
      const s = byId.get(row[0]);
      return [...row, { hp: s.st.hp, sh: s.st.sh, visualHp: actorDamageMaximum(S, s) }];
    }),
  };
}
// Bounded, reviewed Windows/Mac overlap, not a minimum-version bypass.
// The retained build uses the same 1.13 wire/physics contract. Client platform
// is not an authority signal; a compatible v32.4 Windows client is safe too.
function clientVersionAllowed(clientVersion, requiredVersion, retainedMacVersion = '') {
  if (!requiredVersion) return true; // Disposable/local servers without a feed.
  return (
    clientVersion === requiredVersion ||
    (requiredVersion === 'v32.5' && retainedMacVersion === 'v32.4' && clientVersion === 'v32.4') ||
    (requiredVersion.startsWith('v33.') &&
      retainedMacVersion.startsWith('v33.') &&
      clientVersion === retainedMacVersion)
  );
}
module.exports = {
  clientVersionAllowed,
  actorSnapshot,
  NAME,
  MAJOR,
  MINOR,
  negotiate,
  flight,
  inputMask,
  fishing,
  competitive,
  salvage,
  race,
  tutorial,
  trial,
  trialAction,
  correlation,
  commandId,
  CORRELATION,
  tutorialOperations,
  salvageAction,
  salvageReceipt,
  racePublication,
  bioPublication,
  fishingFlags,
  miningFlags,
  fishingAction,
  world,
  allows,
  serviceOperations,
  marketOperations,
  pilotOperations,
};
