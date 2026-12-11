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
  const skillNames = {
    mining: 'Fault Line',
    fishing: 'Cloud Skimmer',
    salvage: 'Deadlift',
    engineering: 'Press Fit',
    hacking: 'Live Trace',
    hauling: 'Waybill',
    piloting: 'Lead Pursuit',
  };
  const level = (p, skill, n) => p.skills?.[skill] >= S.XP_AT[n];
  const hasSpecies = (p, n) => S.FISH_KEYS.filter(k => p.flog?.[k] > 0).length >= n;
  const hasHulls = (p, n) => new Set(p.owned?.hull?.filter(k => Object.hasOwn(S.HULLS, k))).size >= n;
  const count = (key, n) => p => p.cosmeticProgress?.[key] >= n;
  const catalog = [
    ...Object.keys(skillNames).map(skill => [
      'ACH_SKILL_' + skill.toUpperCase() + '_60',
      'livery',
      'skill-' + skill,
      p => level(p, skill, 60),
    ]),
    ['ACH_MINING_10', 'trail', 'slagShower', p => level(p, 'mining', 10)],
    ['ACH_SPECIES_8', 'trail', 'lanternShoal', p => hasSpecies(p, 8)],
    ['ACH_HACKING_15', 'trail', 'bitstream', p => level(p, 'hacking', 15)],
    ['ACH_PILOTING_25', 'trail', 'slipRings', p => level(p, 'piloting', 25)],
    ['ACH_MATCH_WINS_25', 'trail', 'victoryStitch', p => (p.w || 0) + (p.solo?.w || 0) >= 25],
    ['ACH_SPECIES_36', 'trail', 'rimAurora', p => hasSpecies(p, 36)],
    ['ACH_FLIGHT_100KM', 'paint', 'tinBlue', count('flightMetres', 100000)],
    ['ACH_CREATURES_25', 'canister', 'pearlCase', p => S.FISH_KEYS.reduce((n, k) => n + (p.flog?.[k] || 0), 0) >= 25],
    ['ACH_CUBES_1000', 'canister', 'mineralCase', count('cubes', 1000)],
    [
      'ACH_FOUR_ORES_100_EACH',
      'paint',
      'oxidizedTurquoise',
      p => S.ORES.every(k => p.cosmeticProgress?.ore?.[k] >= 100),
    ],
    ['ACH_FIRST_CRAFT', 'paint', 'weldBlue', count('tier1Craft', 1)],
    ['ACH_CRAFT_TIER_IV', 'paint', 'kilnVermilion', count('tier4Craft', 1)],
    ['ACH_HACKS_25', 'canister', 'salvageCase', count('hacks', 25)],
    ['ACH_SALVAGE_DELIVERY_250', 'paint', 'petrolSteel', count('salvageDelivered', 250)],
    [
      'ACH_TWO_SECTOR_DELIVERY',
      'paint',
      'stormSlate',
      p => p.cosmeticProgress?.havenDelivered >= 10 && p.cosmeticProgress?.driftDelivered >= 10,
    ],
    ['ACH_UNLOAD_QUBITE_250', 'paint', 'mineralCase4', count('qubiteDelivered', 250)],
    [
      'ACH_THREE_BRONZES',
      'paint',
      'saffronDust',
      p => ['haven', 'drift', 'rim'].every(k => [0, 1, 2].includes(p.race?.[k]?.medal)),
    ],
    ['ACH_CAPTURES_10', 'paint', 'salvageCase3', count('captures', 10)],
    ['ACH_ASSISTS_25', 'paint', 'signalOchre', count('assists', 25)],
    ['ACH_OWN_4_HULLS', 'paint', 'brassShaving', p => hasHulls(p, 4)],
    ['ACH_OWN_8_HULLS', 'paint', 'blueTitanium', p => hasHulls(p, 8)],
  ];
  const ids = new Set();
  for (const row of catalog) {
    const [id, kind, item, eligible] = row;
    const valid =
      kind === 'livery'
        ? item.startsWith('skill-') && Object.hasOwn(skillNames, item.slice(6))
        : kind === 'trail'
          ? !!S.TRAILS[item]?.shape
          : kind === 'paint'
            ? Object.hasOwn(S.FINISHES, item)
            : kind === 'canister' && Object.hasOwn(S.PAINT_CASES, item);
    if (row.length !== 4 || ids.has(id) || typeof eligible !== 'function' || !valid)
      throw Error('Invalid cosmetic assignment for ' + id);
    ids.add(id);
  }
  // The inventory mutation and its receipt travel together in the pilot's saved record.
  function awardCosmetics(p) {
    const grants = [];
    for (const [id, kind, item, eligible] of catalog) {
      if (p.cosmeticReceipts?.[id] || !eligible(p)) continue;
      let delivery = 'collection';
      if (kind === 'canister' || (kind === 'paint' && p.finishes?.includes(item))) {
        p.vault ??= {};
        p.vault[item] = (p.vault[item] || 0) + 1;
        delivery = 'vault';
      } else {
        const collection =
          kind === 'paint'
            ? (p.finishes ??= [])
            : kind === 'livery'
              ? (p.skillLiveries ??= [])
              : (p.owned.trails ??= []);
        if (!collection.includes(item)) collection.push(item);
      }
      const receipt = { id, kind, item, delivery };
      (p.cosmeticReceipts ??= {})[id] = receipt;
      grants.push(receipt);
    }
    return grants;
  }
  function rewardName({ kind, item }) {
    return kind === 'livery' ? skillNames[item.slice(6)] : kind === 'trail' ? S.TRAILS[item].name : S.NAMES2[item];
  }
  return { normalize, event, complete, status, claim, awardCosmetics, rewardName };
};
