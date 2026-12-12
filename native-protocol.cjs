// Opt-in additive native Hub protocol. Accounts, simulation and persistence stay in server.js.
'use strict';
const NAME = 'qub3-native',
  MAJOR = 1,
  MINOR = 2;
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
function allows(protocol, operation) {
  return (
    ['ping', 'sector', 'in', 'leave'].includes(operation) ||
    (protocol.minor >= 2 && protocol.features.includes('hub-services') && serviceOperations.has(operation))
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
        ...(request.minor >= 2 ? ['hub-services'] : []),
      ],
    },
  };
}
function flight(S, s) {
  const handling = s.mount ? S.mountHandling(s.lo.hull, s.mount, s.cargoUnits) : { brake: 1, turn: 1 };
  return {
    speed: s.st.spd,
    turn: s.st.turn,
    radius: s.r,
    handling,
    hub: !!s.hub,
    boosting: !!s.boosting,
    landingHeight: S.landingHeight(s.lo),
  };
}
// Keep v1.0 gear-up behavior and never enable weapons/skills through native flags.
function inputMask(protocol) {
  return 64 | 128 | 512 | (protocol.minor >= 1 && protocol.features.includes('hub-docking') ? 256 : 0);
}
function* world(S, M) {
  yield {
    t: 'nw',
    begin: true,
    mid: M.id,
    mode: M.mode,
    bound: M.bound,
    voxelSize: S.AST_V,
    torus: S.RING,
    gates: M.gates.map(g => ({ p: g.p.toArray(), to: g.to })),
  };
  for (let id = 0; id < M.rocks.length; id++) {
    const a = M.rocks[id],
      kind = a.hubShape || (a.hubHalo ? 'halo' : a.hubBox ? 'box' : a.idx ? 'voxels' : 'sphere');
    yield { t: 'nw', mid: M.id, body: { id, kind, p: a.c.toArray(), r: a.r, half: a.half?.toArray() } };
    // Keep each frame bounded; typed arrays are expanded deliberately, not serialized as objects.
    if (a.vox)
      for (let offset = 0; offset < a.vox.length; offset += 4096)
        yield { t: 'nw', mid: M.id, id, offset, vox: Array.from(a.vox.slice(offset, offset + 4096)) };
  }
  yield { t: 'nw', mid: M.id, end: true };
}
module.exports = { NAME, MAJOR, MINOR, negotiate, flight, inputMask, world, allows, serviceOperations };
