const test = require('node:test'),
  assert = require('node:assert/strict'),
  S = require('./shared.js')(require('three')),
  P = require('./progression.js')(S);
function player() {
  const p = { owned: { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] } };
  P.normalize(p);
  return p;
}
test('legacy pilots get independent solo stats and bounded project state', () => {
  const p = player();
  assert.equal(p.solo.rating, 1000);
  assert.equal(P.status(p).done, false);
  p.project.count.fish = Infinity;
  p.project.selected = 'constructor';
  P.normalize(p);
  assert.equal(p.project.count.fish, 0);
  assert.equal(p.project.selected, null);
});
test('all routes complete independently; selection does not discard progress', () => {
  for (const [key, d] of Object.entries(S.PROJECTS)) {
    const p = player();
    for (const [k, n] of Object.entries(d.needs)) P.event(p, k, n);
    assert.equal(P.complete(p, key), true);
    p.project.selected = 'arena';
    P.normalize(p);
    assert.equal(P.complete(p, key), true);
  }
});
test('one earned license, no cash conversion or repeated claims', () => {
  const p = player();
  assert.equal(
    P.claim(p, 'frigate', () => {}),
    false,
  );
  for (const [k, n] of Object.entries(S.PROJECTS.collector.needs)) P.event(p, k, n);
  let writes = 0;
  assert.equal(
    P.claim(p, 'interceptor', () => writes++),
    true,
  );
  assert.equal(
    P.claim(p, 'frigate', () => writes++),
    false,
  );
  assert.equal(writes, 1);
  assert.deepEqual(p.owned.hull, ['fighter', 'interceptor']);
  P.normalize(p);
  assert.equal(P.status(p).done, true);
});
test('failed durable save restores ownership and allows retry', () => {
  const p = player();
  P.event(p, 'arena', 2);
  assert.throws(() =>
    P.claim(p, 'frigate', () => {
      throw Error('disk full');
    }),
  );
  assert.deepEqual(p.owned.hull, ['fighter']);
  assert.equal(p.project.claim, null);
  assert.equal(
    P.claim(p, 'frigate', () => {}),
    true,
  );
});
test('existing owners cannot claim duplicate hulls or both licenses', () => {
  const p = player();
  p.owned.hull.push('frigate');
  P.event(p, 'arena', 2);
  assert.equal(
    P.claim(p, 'frigate', () => {}),
    false,
  );
  assert.equal(
    P.claim(p, 'interceptor', () => {}),
    true,
  );
  assert.equal(P.status(p).done, true);
});

test('every skill cap backfills once from saved XP, independently of project completion', () => {
  for (const skill of ['mining', 'fishing', 'salvage', 'engineering', 'hacking', 'hauling', 'piloting']) {
    const p = player();
    p.skills = { [skill]: S.XP_AT[60] - 1 };
    for (const [k, n] of Object.entries(S.PROJECTS.collector.needs)) P.event(p, k, n);
    P.awardCosmetics(p);
    assert.deepEqual(p.skillLiveries || [], []);
    p.skills[skill]++;
    const expected = 'skill-' + skill;
    assert.equal(P.awardCosmetics(p)[0].item, expected);
    const restored = JSON.parse(JSON.stringify(p));
    assert.deepEqual(P.awardCosmetics(restored), []);
    assert.deepEqual(restored.skillLiveries, [expected]);
    assert.deepEqual(restored.cosmeticReceipts, p.cosmeticReceipts);
  }
});
test('catching the last real species and reaching Fishing 60 delivers one receipt for each achievement', () => {
  const p = player();
  const species = S.FISH_KEYS;
  assert.equal(species.length, 36);
  p.flog = Object.fromEntries(species.slice(0, -1).map(k => [k, 1]));
  const junk = Object.keys(S.FISH).find(k => !species.includes(k));
  p.flog[junk] = 100;
  p.skills = { fishing: S.XP_AT[60] - 1 };
  assert.deepEqual(
    P.awardCosmetics(p)
      .map(x => x.item)
      .sort(),
    ['lanternShoal', 'pearlCase'],
  );
  p.flog[species.at(-1)] = 1;
  p.skills.fishing++;
  assert.deepEqual(
    P.awardCosmetics(p).map(x => [x.id, x.item]),
    [
      ['ACH_SKILL_FISHING_60', 'skill-fishing'],
      ['ACH_SPECIES_36', 'rimAurora'],
    ],
  );
  assert.deepEqual(P.awardCosmetics(p), []);
  assert.equal(p.vault.pearlCase, 1);
  const empty = player();
  empty.flog = { [junk]: 100 };
  assert.deepEqual(P.awardCosmetics(empty), []);
});
test('the 28 assignments each deliver a single reward and preserve ownership and receipts across reconnects', () => {
  const p = player();
  p.lo = { ...S.DEFLO };
  p.skills = Object.fromEntries(
    ['mining', 'fishing', 'salvage', 'engineering', 'hacking', 'hauling', 'piloting'].map(k => [k, S.XP_AT[60]]),
  );
  p.owned.hull = Object.keys(S.HULLS);
  p.flog = Object.fromEntries(S.FISH_KEYS.map(k => [k, 1]));
  p.w = 10;
  p.solo.w = 15;
  p.race = { haven: { medal: 0 }, drift: { medal: 2 }, rim: { medal: 1 } };
  p.cosmeticProgress = {
    flightMetres: 100000,
    cubes: 1000,
    ore: Object.fromEntries(S.ORES.map(k => [k, 100])),
    tier1Craft: 1,
    tier4Craft: 1,
    hacks: 25,
    salvageDelivered: 250,
    havenDelivered: 10,
    driftDelivered: 10,
    qubiteDelivered: 250,
    captures: 10,
    assists: 25,
  };
  p.finishes = ['tinBlue'];
  const grants = P.awardCosmetics(p);
  assert.equal(grants.length, 28);
  assert.equal(new Set(grants.map(x => x.id)).size, 28);
  assert.equal(new Set(grants.map(x => x.item)).size, 28);
  assert.deepEqual(p.owned.trails, [
    'slagShower',
    'lanternShoal',
    'bitstream',
    'slipRings',
    'victoryStitch',
    'rimAurora',
  ]);
  assert.equal(grants.filter(x => x.kind === 'paint').length, 12);
  assert.equal(p.finishes.length, 12);
  assert.deepEqual(p.vault, { tinBlue: 1, pearlCase: 1, mineralCase: 1, salvageCase: 1 });
  const restored = JSON.parse(JSON.stringify(p));
  assert.deepEqual(P.awardCosmetics(restored), []);
  assert.deepEqual(restored, p);
  assert.deepEqual(p.lo, S.DEFLO);
  assert.deepEqual(
    Object.keys(S.TRAIL_RECIPES).filter(k => p.owned.trails.includes(k)),
    [],
  );
});
test('permanent trail eligibility boundaries exclude forged, incomplete and duplicate observations', () => {
  const p = player();
  p.w = 12;
  p.solo.w = 12;
  p.race = { haven: { medal: 2 }, drift: { medal: 1 }, rim: { medal: -1 } };
  p.cosmeticProgress = {
    havenDelivered: 10,
    driftDelivered: 9,
    ore: { ferrite: 100, lumen: 100, pyrene: 100, qubite: 99 },
  };
  p.owned.hull = ['fighter', 'fighter', 'fake', 'constructor'];
  assert.deepEqual(P.awardCosmetics(p), []);
  assert.equal(S.ownedLo({ ...S.DEFLO, trail: 'rimAurora' }, p.owned, [], []).trail, '');
  p.w++;
  p.race.rim.medal = 2;
  p.cosmeticProgress.driftDelivered++;
  p.cosmeticProgress.ore.qubite++;
  assert.deepEqual(
    P.awardCosmetics(p).map(x => x.item),
    ['victoryStitch', 'oxidizedTurquoise', 'stormSlate', 'saffronDust'],
  );
  assert.equal(S.ownedLo({ ...S.DEFLO, trail: 'victoryStitch' }, p.owned, [], []).trail, 'victoryStitch');
});
