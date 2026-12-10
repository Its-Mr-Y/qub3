const assert = require('node:assert/strict'),
  T = require('three'),
  S = require('./shared')(T);
const ship = () => {
    const s = S.newShip({ lo: S.DEFLO, hub: true });
    S.spawnAt(s, () => 0.5, S.sectorSpot('hub', 'menu'));
    return s;
  },
  ctl = { yaw: 1, pitch: 1, roll: 1, strafe: 1, lift: 1, boost: true, brake: true, engineOff: true, gearDown: true };
const s = ship(),
  q = s.q.clone();
s.vel.set(20, 0, 0);
s.thr = 1;
for (let i = 0; i < 120; i++) S.fly(s, S.STEP, ctl);
assert.equal(s.thr, 0);
assert.equal(s.boosting, false);
assert.equal(s.vel.length(), 20);
assert.ok(s.q.angleTo(q) < 1e-6);
assert.equal(s.park, 0);
console.log('PASS engine shutdown removes thrust, steering and boost without losing momentum');
for (const hull of Object.keys(S.HULLS))
  for (const velocity of [
    [0, 0, 0],
    [0.001, -0.002, 0.003],
    [20, -7, 41],
    [200, 80, -130],
  ])
    for (const dt of [S.STEP, 1 / 30, 1 / 144]) {
      const s = ship();
      S.setLoadout(s, { ...S.DEFLO, hull });
      s.hub = false;
      s.vel.fromArray(velocity);
      s.thr = 1;
      s.boosting = true;
      const start = s.pos.clone(),
        v = s.vel.clone();
      for (let i = 0; i < 600; i++) S.fly(s, dt, ctl);
      assert.deepEqual(s.vel.toArray(), velocity);
      assert.ok(s.pos.distanceTo(start.addScaledVector(v, 600 * dt)) < 1e-7);
      assert.equal(s.boosting, false);
      assert.equal(s.thr, 0);
    }
console.log('PASS all hulls preserve zero, slow, diagonal and boosted momentum across frame rates');
for (const hull of Object.keys(S.HULLS))
  for (const skin of ['', ...S.SKINS])
    for (const [i, p] of S.HUB_PADS.entries()) {
      const s = ship();
      S.setLoadout(s, { ...S.DEFLO, hull, skin });
      s.pos.set(p.x, 25, p.z);
      s.vel.set(1, 0, 1);
      for (let j = 0; j < 180; j++) {
        S.fly(s, S.STEP, ctl);
        S.collide(s, S.hubBodies(), () => assert.fail('Landing damaged ship'), S.SECTORS.hub.size);
      }
      assert.equal(s.park, i + 1);
      assert.ok(Math.abs(s.pos.y - (p.y + S.landingHeight(s.lo))) < 0.01);
      assert.equal(s.vel.length(), 0);
      assert.ok(S.inHubDock(s.pos));
      S.fly(s, S.STEP, {
        ...ctl,
        yaw: 0,
        pitch: 0,
        roll: 0,
        strafe: 0,
        lift: 0,
        boost: false,
        brake: false,
        engineOff: false,
      });
      assert.equal(s.park, 0);
      assert.ok(s.pos.y > p.y + S.landingHeight(s.lo) + 7);
    }
console.log('PASS every hull and cosmetic lands safely on all sixteen pads and lifts clear on restart');
const fast = ship();
fast.pos.set(-144, 25, 210);
fast.vel.set(50, 0, 0);
S.fly(fast, S.STEP, ctl);
assert.equal(fast.park, 0);
const outside = ship();
outside.hub = false;
outside.pos.set(-144, 25, 210);
outside.vel.set(0, 0, 0);
S.fly(outside, S.STEP, ctl);
assert.equal(outside.park, 0);
const bodies = S.hubBodies(),
  spawn = ship();
assert.equal(S.hitsWorldPt(spawn.pos, bodies), false);
assert.equal(S.hitsWorld(new T.Vector3(0, 50, -200), bodies, null, new T.Vector3(0, 50, 200)), true);
assert.equal(S.hitsWorld(new T.Vector3(0, 80, 400), bodies, null, new T.Vector3(0, 80, 650)), false);
const wall = ship();
wall.pos.set(170, 50, 0);
wall.vel.set(-2, 0, 0);
S.collide(wall, bodies, () => {}, S.SECTORS.hub.size);
assert.ok(S.hubShapeD(wall.pos, 'core') >= wall.r - 0.001);
for (const g of S.SECTORS.hub.gates) {
  assert.ok(Math.hypot(...g.p) > 1600);
  assert.equal(S.hitsWorldPt(new T.Vector3(...S.sectorSpot('hub', g.to).p), bodies), false);
}
assert.ok(S.genHulks(S.SECTORS.hub.seed, S.SECTORS.hub, []).every(h => h.c.length() > 950 + h.r0));
console.log('PASS pad approach limits, station collision, clear spawns, separated gates and hulks');
