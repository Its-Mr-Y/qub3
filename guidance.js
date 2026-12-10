// Advisory landing guidance; never changes flight or authoritative docking rules.
(function (root, factory) {
  const api = factory();
  if (typeof module === 'object' && module.exports) module.exports = api;
  else root.QUB3_GUIDANCE = api;
})(globalThis, function () {
  function docking(S, { pos, velocity, lo, gear, engineOff, park, cargo, requested, padIndex, occupied = [] }) {
    const distance = b => Math.hypot(pos.x - b.x, pos.z - b.z),
      available = S.HUB_PADS.map((p, i) => ({ p, i })).filter(x => !occupied.includes(x.i));
    const candidates = available.length ? available : S.HUB_PADS.map((p, i) => ({ p, i }));
    let pick = candidates.find(x => x.i === padIndex);
    if (pick && distance(pick.p) > 1000) pick = null;
    if (!pick) pick = candidates.reduce((a, b) => (distance(a.p) < distance(b.p) ? a : b));
    const b = pick.p,
      horizontal = distance(b),
      altitude = pos.y - b.y,
      speed = Math.hypot(velocity.x, velocity.y, velocity.z),
      near = horizontal < 110 && altitude > -5 && altitude < 130;
    if (!cargo && !requested && !park && !near) return null;
    const number = pick.i + 1,
      p = [b.x, 20, b.z];
    let phase = 'align',
      action = 'Align above the pad';
    if (!available.length && !park) {
      phase = 'occupied';
      p[0] = (b.x * 720) / 540;
      p[1] = 120;
      p[2] = (b.z * 720) / 540;
      action = 'All berths occupied · hold outside the ring';
    } else if (park) {
      phase = 'parked';
      action = 'Secured · restart engines to lift off';
    } else if (horizontal > 190) {
      phase = 'approach';
      p[0] = (b.x * 720) / 540;
      p[1] = 120;
      p[2] = (b.z * 720) / 540;
      action = 'Follow the outer approach';
    } else if (engineOff && (horizontal > 22 || altitude > 35 || speed >= 10)) {
      phase = 'restart';
      action = 'Restart engines to steer and brake';
      p[1] = 55;
    } else if (horizontal > 22) {
      p[1] = 55;
      action = 'Align over the numbered pad';
    } else if (speed >= 10) {
      phase = 'brake';
      action = 'Brake below 10 m/s before shutdown';
    } else if (altitude < 0) {
      phase = 'climb';
      action = 'Climb above the landing deck';
      p[1] = 55;
    } else if (!gear) {
      phase = 'gear';
      action = 'Lower landing gear';
    } else if (altitude > 35) {
      phase = 'descend';
      action = 'Descend above the pad';
      p[1] = 20;
    } else if (!engineOff) {
      phase = 'shutdown';
      action = 'Switch engines off to settle';
    } else {
      phase = 'settling';
      action = 'Settling onto the pad';
    }
    return {
      pad: pick.i,
      number,
      phase,
      p,
      action,
      speed: Math.round(speed),
      altitude: Math.round(altitude),
      distance: Math.round(Math.hypot(pos.x - p[0], pos.y - p[1], pos.z - p[2])),
      cargo,
      unloadZone: S.inHubDock(pos),
    };
  }
  return { docking };
});
