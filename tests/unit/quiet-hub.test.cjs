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
    for (let i = 0; i < 16; i++) {
      const a = ((i + 0.5) * Math.PI) / 8;
      const radius = [465, 540, 615][i % 3];
      const s = ship();
      S.setLoadout(s, { ...S.DEFLO, hull, skin });
      s.pos.set(radius * Math.sin(a), 25, radius * Math.cos(a));
      s.q.setFromAxisAngle(new T.Vector3(0, 1, 0), a);
      s.vel.set(1, 0, 1);
      for (let j = 0; j < 180; j++) {
        S.fly(s, S.STEP, { ...ctl, engineOff: !!(i % 2) });
        S.collide(s, S.hubBodies(), () => assert.fail('Landing damaged ship'), S.SECTORS.hub.size);
      }
      assert.equal(s.park, 1);
      assert.ok(Math.abs(s.pos.y - S.landingHeight(s.lo)) < 0.01);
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
        gearDown: false,
      });
      assert.equal(s.park, 0);
      assert.ok(s.pos.y > S.landingHeight(s.lo) + 7);
    }
console.log(
  'PASS every hull and cosmetic settles across the ring with either engine state and lifts clear on gear retraction',
);
for (const off of [false, true]) {
  const control = { ...ctl, engineOff: off, yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: false };
  for (const [radius, height, speed, tilt, gear, hub, expected] of [
    [540, 20, 11.9, 14, true, true, 1],
    [540, 20, 12, 0, true, true, 0],
    [540, 20, 0, 16, true, true, 0],
    [540, 20, 0, 180, true, true, 0],
    [540, 20, 0, 0, false, true, 0],
    [540, 20, 0, 0, true, false, 0],
    [459, 20, 0, 0, true, true, 0],
    [621, 20, 0, 0, true, true, 0],
    [540, -2, 0, 0, true, true, 0],
    [540, 38, 0, 0, true, true, 0],
    [460, 20, 0, 0, true, true, 1],
    [620, 20, 0, 0, true, true, 1],
  ]) {
    const s = ship();
    s.hub = hub;
    s.pos.set(radius, height, 0);
    s.vel.set(speed, 0, 0);
    s.q.setFromAxisAngle(new T.Vector3(0, 0, 1), (tilt * Math.PI) / 180);
    s.hp = 1;
    s.sh = 0;
    S.fly(s, S.STEP, { ...control, gearDown: gear });
    assert.equal(s.hp, expected ? s.st.hp : 1);
    assert.equal(s.sh, 0);
    if (expected) {
      s.hp = 2;
      S.fly(s, S.STEP, { ...control, gearDown: gear });
      assert.equal(s.hp, 2, 'Repairs once per docking');
    }
    assert.equal(s.park, expected, JSON.stringify({ off, radius, height, speed, tilt, gear, hub }));
  }
}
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
console.log('PASS ring approach limits, station collision, clear spawns, separated gates and hulks');
