// Advisory landing guidance; never changes flight or authoritative docking rules.
(function (root, factory) {
  const api = factory();
  if (typeof module === 'object' && module.exports) module.exports = api;
  else root.QUB3_GUIDANCE = api;
})(globalThis, function () {
  function docking(S, { pos, velocity, orientation, gear, park, cargo, requested, engineOff, hubSeconds }) {
    const { outer, ceiling, speed: limit } = S.HUB_DOCK;
    // Advise relative to the same moving decks used by authoritative flight.
    const t = Number.isFinite(hubSeconds) ? hubSeconds : S.hubClockSeconds();
    const decks = S.HUB_DISCS.map((_, index) => ({ index, ...S.hubDiscPos(index, t) }));
    const deck = decks.reduce((a, b) =>
      Math.hypot(pos.x - a.x, pos.y - a.y, pos.z - a.z) < Math.hypot(pos.x - b.x, pos.y - b.y, pos.z - b.z) ? a : b,
    );
    const dx = pos.x - deck.x,
      dz = pos.z - deck.z,
      altitude = pos.y - deck.y;
    const radius = Math.hypot(dx, dz);
    const gap = Math.max(60 - radius, 0, radius - outer); // Keep the approach clear of the central spire.
    if (!cargo && !requested && !park && (gap >= 110 || altitude <= -5 || altitude >= 130)) return null;
    const drift = S.hubDiscVel(deck.index, t);
    const speed = Math.hypot(velocity.x - drift.x, velocity.y - drift.y, velocity.z - drift.z);
    const targetRadius = gap ? 100 : radius;
    const p = [
      deck.x + (radius ? (dx / radius) * targetRadius : 0),
      deck.y + 20,
      deck.z + (radius ? (dz / radius) * targetRadius : targetRadius),
    ];
    let phase = 'settling',
      action = 'Settling on the disc';
    if (park) {
      p[1] = pos.y;
      phase = 'parked';
      action = 'Docked · raise gear to release';
    } else if (gap) {
      phase = 'approach';
      action = 'Approach the docking disc';
      p[1] = deck.y + 55;
    } else if (altitude < 0) {
      phase = 'climb';
      action = 'Approach from above the disc';
    } else if (speed >= limit) {
      phase = 'brake';
      action = engineOff ? 'Start engines to brake' : 'Brake below ' + limit + ' m/s';
    } else if (!gear) {
      phase = 'gear';
      action = 'Lower landing gear';
    } else if (altitude >= ceiling) {
      phase = 'descend';
      action = 'Descend toward the disc';
    } else if (!S.dockAligned(orientation)) {
      phase = 'align';
      action = engineOff ? 'Start engines to level the ship' : 'Level the ship with the deck';
    }
    return {
      phase,
      p,
      action,
      speed: Math.round(speed),
      altitude: Math.round(altitude),
      distance: Math.round(Math.hypot(pos.x - p[0], pos.y - p[1], pos.z - p[2])),
      cargo,
      unloadZone: !!park,
    };
  }
  return { docking };
});
