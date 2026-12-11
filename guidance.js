// Advisory landing guidance; never changes flight or authoritative docking rules.
(function (root, factory) {
  const api = factory();
  if (typeof module === 'object' && module.exports) module.exports = api;
  else root.QUB3_GUIDANCE = api;
})(globalThis, function () {
  function docking(S, { pos, velocity, orientation, gear, park, cargo, requested, engineOff }) {
    const { inner, outer, ceiling, speed: limit } = S.HUB_DOCK;
    const radius = Math.hypot(pos.x, pos.z);
    const gap = Math.max(inner - radius, 0, radius - outer);
    if (!cargo && !requested && !park && (gap >= 110 || pos.y <= -5 || pos.y >= 130)) return null;
    const speed = Math.hypot(velocity.x, velocity.y, velocity.z);
    const targetRadius = gap ? (inner + outer) / 2 : radius;
    const p = [
      radius ? (pos.x / radius) * targetRadius : 0,
      20,
      radius ? (pos.z / radius) * targetRadius : targetRadius,
    ];
    let phase = 'settling',
      action = 'Settling on the ring';
    if (park) {
      p[1] = pos.y;
      phase = 'parked';
      action = 'Docked · raise gear to release';
    } else if (gap) {
      phase = 'approach';
      action = 'Approach any part of the ring';
      p[1] = 55;
    } else if (pos.y < 0) {
      phase = 'climb';
      action = 'Approach from above the ring';
    } else if (speed >= limit) {
      phase = 'brake';
      action = engineOff ? 'Start engines to brake' : 'Brake below ' + limit + ' m/s';
    } else if (!gear) {
      phase = 'gear';
      action = 'Lower landing gear';
    } else if (pos.y >= ceiling) {
      phase = 'descend';
      action = 'Descend toward the ring';
    } else if (!S.dockAligned(orientation)) {
      phase = 'align';
      action = engineOff ? 'Start engines to level the ship' : 'Level the ship with the deck';
    }
    return {
      phase,
      p,
      action,
      speed: Math.round(speed),
      altitude: Math.round(pos.y),
      distance: Math.round(Math.hypot(pos.x - p[0], pos.y - p[1], pos.z - p[2])),
      cargo,
      unloadZone: !!park,
    };
  }
  return { docking };
});
