const assert = require('node:assert/strict'),
  { test } = require('node:test'),
  T = require('three'),
  S = require('./shared')(T);
const input = { yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: true };
test('Hub menu launches stop, while gate arrivals and combat keep their launch speed', () => {
  for (const hull of Object.keys(S.HULLS))
    for (const [sector, via, stopped] of [
      ['hub', 'menu', true],
      ['hub', 'haven', false],
      ['haven', 'hub', false],
      [null, null, false],
    ]) {
      const s = S.newShip({ lo: { ...S.DEFLO, hull }, hub: sector === 'hub' });
      S.spawnAt(s, () => 0.5, sector ? S.sectorSpot(sector, via) : null);
      assert.equal(s.thr, stopped ? 0 : 0.8);
      assert.equal(s.vel.length() < 0.001, stopped);
    }
});
test('Hub boost stays full on every hull; leaving the Hub restores consumption', () => {
  for (const hull of Object.keys(S.HULLS)) {
    const s = S.newShip({ lo: { ...S.DEFLO, hull }, hub: true });
    S.spawnAt(s, () => 0.5, S.sectorSpot('hub', 'menu'));
    s.thr = 1;
    s.boostE = 0;
    for (let i = 0; i < 1200; i++) S.fly(s, S.STEP, input);
    assert.equal(s.boostE, 1);
    assert.equal(s.boosting, true);
    S.fly(s, S.STEP, { ...input, brake: true });
    assert.equal(s.boosting, false);
    s.thr = 1;
    S.fly(s, S.STEP, { ...input, engineOff: true });
    assert.equal(s.boosting, false);
    s.hub = false;
    s.thr = 1;
    for (let i = 0; i < 120; i++) S.fly(s, S.STEP, { ...input, engineOff: false });
    assert.ok(s.boostE < 0.5);
    assert.ok(s.boostE >= 0);
  }
});
test('Haven approach legs clear static Hub geometry and derelicts', () => {
  const cfg = S.SECTORS.hub,
    field = S.genField(cfg.seed, cfg),
    rocks = [...field, ...S.genHulks(cfg.seed, cfg, field), ...S.hubBodies()];
  for (const side of [-1, 1])
    for (const dx of [-32, 0, 32]) {
      const route = [
        [dx, 120, 940],
        [side * 850, 180, 650],
        [side * 850, 180, -900],
        [0, 160, -2450],
      ];
      for (let i = 1; i < route.length; i++) {
        const a = new T.Vector3(...route[i - 1]),
          b = new T.Vector3(...route[i]);
        for (let n = 0; n <= 300; n++) {
          const p = a.clone().lerp(b, n / 300);
          for (const off of [
            [0, 0, 0],
            [14, 0, 0],
            [-14, 0, 0],
            [0, 14, 0],
            [0, -14, 0],
          ])
            assert.equal(!!S.hitsWorld(p.clone().add(new T.Vector3(...off)), rocks), false, 'route clearance');
        }
      }
    }
});
