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
// Pin only this test process's clock; moving dock positions and velocities are deterministic.
const realNow = Date.now;
let clock = 0;
Date.now = () => clock * 1000;
for (const hull of Object.keys(S.HULLS))
  for (const skin of ['', ...S.SKINS])
    for (let i = 0; i < 16; i++) {
      clock = [0, 120, 350, 1200][i % 4];
      const a = ((i + 0.5) * Math.PI) / 8,
        index = i % 6;
      const radius = [65, 100, 170][i % 3];
      const d = S.hubDiscPos(index),
        dv = S.hubDiscVel(index);
      const s = ship(),
        bodies = S.hubBodies();
      S.setLoadout(s, { ...S.DEFLO, hull, skin });
      s.pos.set(d.x + radius * Math.sin(a), d.y + 25, d.z + radius * Math.cos(a));
      s.q.setFromAxisAngle(new T.Vector3(0, 1, 0), a);
      s.vel.set(dv.x + 1, dv.y, dv.z + 1);
      for (let j = 0; j < 180; j++) {
        clock += S.STEP;
        S.syncHubDiscs(bodies);
        const deckNow = S.hubDiscPos(index);
        const expectedY = s.pos.y + (deckNow.y + S.landingHeight(s.lo) - s.pos.y) * (1 - Math.exp(-S.STEP * 4));
        S.fly(s, S.STEP, { ...ctl, engineOff: !!(i % 2) });
        assert.ok(Math.abs(s.pos.y - expectedY) < 1e-9, 'moving deck uses the docking spring, not a world-space snap');
        S.collide(s, bodies, () => assert.fail('Landing damaged ship'), S.SECTORS.hub.size);
      }
      // With the fixture clock held still, retain the original precise settling check.
      for (let j = 0; j < 180; j++) S.fly(s, S.STEP, { ...ctl, engineOff: !!(i % 2) });
      const deck = S.hubDiscPos(index),
        velocity = S.hubDiscVel(index);
      assert.equal(s.park, 1);
      assert.equal(s.dockDiscIdx, index);
      assert.ok(Math.abs(s.pos.y - deck.y - S.landingHeight(s.lo)) < 0.01);
      assert.ok(s.vel.distanceTo(new T.Vector3(velocity.x, velocity.y, velocity.z)) < 1e-8);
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
      assert.ok(s.pos.y > deck.y + S.landingHeight(s.lo) + 7);
    }
console.log(
  'PASS every hull and cosmetic follows moving docks with either engine state and lifts clear on gear retraction',
);
clock = 120;
for (const off of [false, true]) {
  const control = { ...ctl, engineOff: off, yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: false };
  for (const [radius, height, speed, tilt, gear, hub, expected] of [
    [100, 20, 44.9, 44, true, true, 1],
    [100, 20, 45, 0, true, true, 0],
    [100, 20, 0, 46, true, true, 0],
    [100, 20, 0, 180, true, true, 0],
    [100, 20, 0, 0, false, true, 0],
    [100, 20, 0, 0, true, false, 0],
    [190.01, 20, 0, 0, true, true, 0],
    [100, -4.01, 0, 0, true, true, 0],
    [100, 48, 0, 0, true, true, 0],
    [0, 20, 0, 0, true, true, 1],
    [190, 20, 0, 0, true, true, 1],
    [100, -4, 0, 0, true, true, 1],
  ]) {
    const s = ship(),
      d = S.hubDiscPos(0),
      v = S.hubDiscVel(0);
    s.hub = hub;
    s.pos.set(d.x + radius, d.y + height, d.z);
    s.vel.set(v.x + speed, v.y, v.z);
    s.q.setFromAxisAngle(new T.Vector3(0, 0, 1), (tilt * Math.PI) / 180);
    s.hp = 1;
    s.sh = 0;
    S.fly(s, S.STEP, { ...control, gearDown: gear });
    assert.equal(s.hp, expected ? s.st.hp : 1, 'repair only on valid docking');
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
S.syncHubDiscs(bodies);
assert.equal(S.hitsWorldPt(spawn.pos, bodies), false);
for (const [style, radius, corner] of [
  ['disc', 190, 180],
  ['pylon', 60, 55],
]) {
  const body = bodies.find(b => b.style === style);
  const center = new T.Vector3(body.c.x, body.c.y, body.c.z);
  const emptyCorner = new T.Vector3(body.c.x + corner, body.c.y, body.c.z + corner);
  assert.equal(S.hitsWorldPt(center, [body]), true, `${style} center blocks a point`);
  assert.equal(S.hitsWorldPt(emptyCorner, [body]), false, `${style} square corner is empty`);
  assert.equal(
    S.hitsWorld(
      new T.Vector3(body.c.x + radius - 5, body.c.y, body.c.z + radius),
      [body],
      null,
      new T.Vector3(body.c.x + radius - 5, body.c.y, body.c.z - radius),
    ),
    true,
    `${style} cylinder blocks a crossing segment`,
  );
}
assert.equal(S.hitsWorld(new T.Vector3(600, 425, 425), bodies, null, new T.Vector3(200, 425, 425)), true);
assert.equal(S.hitsWorld(new T.Vector3(0, 0, -600), bodies, null, new T.Vector3(0, 0, 600)), false);
const wall = ship();
wall.pos.set(425, 0, 425);
wall.vel.set(-2, 0, 0);
S.collide(wall, bodies, () => {}, S.SECTORS.hub.size);
assert.equal(S.hitsWorldPt(wall.pos, bodies), false, 'collision pushes the hull out of a cube beam');
for (const g of S.SECTORS.hub.gates) {
  assert.ok(Math.hypot(...g.p) > 1600);
  assert.equal(S.hitsWorldPt(new T.Vector3(...S.sectorSpot('hub', g.to).p), bodies), false);
}
assert.ok(S.genHulks(S.SECTORS.hub.seed, S.SECTORS.hub, []).every(h => h.c.length() > 950 + h.r0));
const midnight = Date.UTC(2026, 11, 17);
let largestDiscStep = 0;
for (let i = 0; i < S.HUB_DISCS.length; i++) {
  Date.now = () => midnight - 50;
  const before = S.hubDiscPos(i),
    clockBefore = S.hubClockSeconds();
  Date.now = () => midnight + 50;
  const after = S.hubDiscPos(i),
    clockAfter = S.hubClockSeconds();
  assert.ok(Math.abs(clockAfter - clockBefore - 0.1) < 1e-6, 'Hub clock advances across UTC midnight');
  largestDiscStep = Math.max(largestDiscStep, Math.hypot(after.x - before.x, after.y - before.y, after.z - before.z));
}
assert.ok(largestDiscStep < 2, `Moving discs must not jump at UTC midnight (${largestDiscStep} m)`);
Date.now = realNow;
console.log('PASS moving-disc approach limits, UTC wrap, station collision, clear spawns, separated gates and hulks');
