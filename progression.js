'use strict';
// Only server-validated game events call this module; clients cannot submit progress.
module.exports = S => {
  const caps = { fish: 3, crafted: 1, fitted: 1, hacks: 2, salvage: 8, arena: 2 };
  const integer = (x, max) => (Number.isSafeInteger(x) && x > 0 ? Math.min(x, max) : 0);
  function normalize(p) {
    const old = p.project || {},
      count = {};
    for (const k in caps) count[k] = integer(old.count && old.count[k], caps[k]);
    p.project = {
      v: 1,
      selected: Object.hasOwn(S.PROJECTS, old.selected) ? old.selected : null,
      count,
      claim: ['interceptor', 'frigate'].includes(old.claim) ? old.claim : null,
    };
    const solo = p.solo || {};
    p.solo = { rating: Number.isFinite(solo.rating) ? Math.max(100, Math.round(solo.rating)) : 1000 };
    for (const k of ['w', 'l', 'd', 'matches', 'kills', 'deaths']) p.solo[k] = integer(solo[k], 1e9);
  }
  function event(p, key, n = 1) {
    if (!Object.hasOwn(caps, key) || !Number.isFinite(n) || n <= 0) return;
    p.project.count[key] = Math.min(caps[key], p.project.count[key] + Math.floor(n));
  }
  function complete(p, key) {
    const def = S.PROJECTS[key];
    return !!def && Object.entries(def.needs).every(([k, n]) => p.project.count[k] >= n);
  }
  function status(p) {
    return {
      ...p.project,
      complete: Object.keys(S.PROJECTS).filter(k => complete(p, k)),
      done: !!p.project.claim || ['interceptor', 'frigate'].every(h => p.owned.hull.includes(h)),
    };
  }
  function claim(p, hull, persist) {
    if (
      !['interceptor', 'frigate'].includes(hull) ||
      status(p).done ||
      p.owned.hull.includes(hull) ||
      !Object.keys(S.PROJECTS).some(k => complete(p, k))
    )
      return false;
    const old = p.owned.hull.slice();
    p.owned.hull.push(hull);
    p.project.claim = hull;
    try {
      persist();
    } catch (e) {
      p.owned.hull = old;
      p.project.claim = null;
      throw e;
    }
    return true;
  }
  return { normalize, event, complete, status, claim };
};
