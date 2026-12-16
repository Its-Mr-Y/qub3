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
test('first-outing guidance from the current menu spawn clears Hub geometry and derelicts', () => {
  const fs = require('node:fs'),
    vm = require('node:vm');
  const src = fs.readFileSync('public/_partB.js', 'utf8');
  const begin = src.indexOf('function havenGuidance()');
  const end = src.indexOf('// radar:', begin);
  assert.ok(begin > 0 && end > begin);
  const cfg = S.SECTORS.hub,
    field = S.genField(cfg.seed, cfg);
  const rocks = [...field, ...S.genHulks(cfg.seed, cfg, field), ...S.hubBodies()];
  const spawn = S.sectorSpot('hub', 'menu');
  for (const time of [0, 120, 350, 1200]) {
    S.syncHubDiscs(rocks, time);
    for (const dx of [-spawn.spread, 0, spawn.spread]) {
      const P = { alive: true, pos: new T.Vector3(...spawn.p).add(new T.Vector3(dx, 0, 0)) };
      const G = { sector: 'hub', havenRouteSide: null, havenRouteStep: 0 };
      const guidance = vm.runInNewContext(src.slice(begin, end) + ';havenGuidance', {
        S,
        T,
        P,
        G,
        firstOuting: () => ({ destination: 'haven' }),
      });
      const hint = guidance();
      assert.equal(hint.step, 3, 'current spawn is already beyond the station');
      assert.deepEqual(hint.p.toArray(), cfg.gates.find(g => g.to === 'haven').p);
      for (let n = 0; n <= 300; n++) {
        const p = P.pos.clone().lerp(hint.p, n / 300);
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
