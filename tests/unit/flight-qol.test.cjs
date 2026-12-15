const { test } = require('node:test'),
  assert = require('node:assert/strict'),
  T = require('three'),
  S = require('./shared')(T);
const idle = { yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: false, brake: false };
function ship(hull = 'fighter') {
  const s = S.newShip({ lo: { ...S.DEFLO, hull } });
  S.spawnAt(s, () => 0.5);
  s.pos.set(0, 0, 0);
  s.q.identity();
  s.thr = 1;
  return s;
}
test('every player hull flies 10% faster at every engine tier in cruise and boost', () => {
  for (const [hull, def] of Object.entries(S.HULLS)) {
    const lo = { ...S.DEFLO, hull };
    for (let engine = 0; engine <= S.UP_MAX; engine++) {
      for (const boost of [false, true]) {
        const up = { engine };
        const player = S.newShip({ lo, up, human: true });
        const npc = S.newShip({ lo, up, human: null });
        assert.equal(npc.st.spd, def.spd * (1 + 0.03 * engine));
        assert.equal(player.st.spd, npc.st.spd * 1.1);
        assert.equal(S.stats(lo, up).spd, player.st.spd);
        for (const s of [player, npc]) {
          s.thr = 1;
          S.fly(s, S.STEP, { ...idle, boost, strafe: 0.5, lift: 0.5 });
        }
        assert.ok(npc.vel.length() > 0);
        assert.ok(player.vel.distanceTo(npc.vel.clone().multiplyScalar(1.1)) < 1e-9);
      }
    }
  }
});

test('braking is gradual, monotonic and reaches exact rest for every hull and direction', () => {
  for (const hull of Object.keys(S.HULLS))
    for (const direction of [
      [0, 0, -1],
      [0, 0, 1],
      [1, 1, 1],
    ]) {
      const s = ship(hull),
        axis = new T.Vector3(...direction).normalize(),
        speed = s.st.spd * 1.65;
      s.vel.copy(axis).multiplyScalar(speed);
      S.fly(s, S.STEP, { ...idle, brake: true, boost: true, strafe: 1, lift: 1 });
      assert.ok(s.vel.length() > speed * 0.98 && s.vel.length() < speed);
      assert.equal(s.thr, 0);
      assert.equal(s.boosting, false);
      let previous = s.vel.length();
      for (let i = 0; i < 240; i++) {
        S.fly(s, S.STEP, { ...idle, brake: true });
        const v = s.vel.length();
        assert.ok(v <= previous + 1e-9);
        assert.ok(s.vel.dot(axis) >= 0);
        previous = v;
      }
      assert.equal(s.vel.length(), 0);
      const p = s.pos.clone();
      for (let i = 0; i < 60; i++) S.fly(s, S.STEP, { ...idle, brake: true });
      assert.deepEqual(s.pos.toArray(), p.toArray());
    }
});
test('braking distance is independent of timestep and speed cannot cross through zero', () => {
  for (const speed of [0.01, 10, 80, 132]) {
    const positions = [];
    for (const dt of [1 / 30, 1 / 60, 1 / 120]) {
      const s = ship();
      s.vel.set(speed, 0, 0);
      for (let t = 0; t < 5; t += dt) S.fly(s, dt, { ...idle, brake: true });
      assert.equal(s.vel.length(), 0);
      const expected = (speed * speed) / (2 * s.st.spd * S.BRAKE_RATE);
      assert.ok(Math.abs(s.pos.x - expected) < 1e-8);
      positions.push(s.pos.x);
    }
    assert.ok(Math.max(...positions) - Math.min(...positions) < 1e-8);
  }
});
test('turning still works while braking; engine-off coasting and committed skills remain', () => {
  const s = ship();
  s.vel.set(0, 0, -80);
  const q = s.q.clone();
  S.fly(s, 0.1, { ...idle, brake: true, yaw: 1 });
  assert.ok(s.q.angleTo(q) > 0);
  assert.equal(s.vel.x, 0);
  const coast = ship();
  coast.vel.set(12, 3, -40);
  const v = coast.vel.clone();
  S.fly(coast, 0.5, { ...idle, engineOff: true, brake: true });
  assert.deepEqual(coast.vel.toArray(), v.toArray());
  for (const skill of ['dashT', 'rmT']) {
    const a = ship();
    a[skill] = 1;
    a.vel.set(0, 0, 0);
    S.fly(a, 0.1, { ...idle, brake: true });
    assert.ok(a.vel.length() > 0, skill);
  }
});
test('holding boost through depletion yields recovery windows, not one-frame sputtering', () => {
  for (const dt of [1 / 30, 1 / 60, 1 / 120]) {
    const s = ship();
    s.boostE = 0.06;
    let recoveries = 0,
      lastEmpty = null,
      run = 0,
      minRun = Infinity;
    for (let i = 0; i < Math.round(6 / dt); i++) {
      const prior = s.boostCooldown;
      S.fly(s, dt, { ...idle, boost: true });
      if (s.boostCooldown > prior + 0.5) {
        recoveries++;
        lastEmpty = i * dt;
        if (run) minRun = Math.min(minRun, run);
        run = 0;
      } else if (s.boostCooldown > 0) {
        assert.equal(s.boosting, false);
      } else if (s.boosting && lastEmpty !== null) {
        assert.ok(i * dt - lastEmpty >= S.BOOST_RECOVERY - dt - 1e-8);
        run += dt;
      }
    }
    assert.ok(recoveries >= 3 && recoveries <= 7);
    assert.ok(minRun > 0.15);
    assert.ok(s.boostE >= 0 && s.boostE <= 1);
  }
});
test('releasing boost or cycling engines does not clear recovery; Hub/free boost and respawn work', () => {
  const s = ship();
  s.boostE = 0.021;
  S.fly(s, S.STEP, { ...idle, boost: true });
  assert.equal(s.boostCooldown, S.BOOST_RECOVERY);
  S.fly(s, 0.2, { ...idle, engineOff: true });
  assert.ok(s.boostCooldown > 0);
  S.fly(s, 0.1, { ...idle, engineOff: false, boost: true });
  assert.equal(s.boosting, false);
  s.free = 1;
  s.thr = 1;
  S.fly(s, S.STEP, { ...idle, boost: true });
  assert.equal(s.boosting, true);
  s.free = 0;
  s.hub = true;
  S.fly(s, S.STEP, { ...idle, boost: true });
  assert.equal(s.boostE, 1);
  assert.equal(s.boostCooldown, 0);
  s.hub = false;
  s.boostCooldown = 0.8;
  S.spawnAt(s, () => 0.5);
  assert.equal(s.boostCooldown, 0);
  assert.equal(s.boostE, 1);
});
test('mounted cargo increases stopping distance and outboard cargo resists turning', () => {
  const run = (mount, units) => {
    const s = ship();
    s.mount = mount;
    s.cargoUnits = units;
    s.vel.set(0, 0, -80);
    for (let i = 0; i < 180; i++) S.fly(s, S.STEP, { ...idle, brake: true, yaw: i < 30 ? 1 : 0 });
    assert.equal(s.vel.length(), 0);
    return { distance: s.pos.length(), turn: new T.Quaternion().angleTo(s.q) };
  };
  const arena = run(null, 100),
    empty = run(S.DEFAULT_MOUNT, 0),
    center = run(S.DEFAULT_MOUNT, 100);
  const racks = { hold: 'racks', winch: 'port' },
    outboard = run(racks, 100);
  assert.deepEqual(arena, empty);
  assert.ok(center.distance > empty.distance * 1.3);
  assert.equal(outboard.distance, center.distance);
  assert.ok(outboard.turn < center.turn * 0.85);
  assert.equal(S.cargoCap('fighter', 0, {}, racks), 130);
  assert.equal(S.cargoCap('fighter', 0, {}), 100);
  const fit = { mod: 'sboost1' };
  assert.equal(S.fitBonus(fit, racks).sh, S.fitBonus(fit).sh * 1.1);
  assert.equal(S.fitBonus({}, racks).sh, 1);
  assert.deepEqual(S.mountLayout(null), S.DEFAULT_MOUNT);
});
test('a taut chain pulls along its first span and offset winches rotate in opposite directions', () => {
  const routed = { ph: 'reel', tn: 0.8, rope: [new T.Vector3(), new T.Vector3(0, 0, -20), new T.Vector3(20, 0, -20)] };
  assert.deepEqual(S.winchLoad(routed), [0, 0, -0.8]);
  assert.equal(S.winchLoad({ ...routed, ph: 'wait' }), null);
  const run = winch => {
    const s = ship();
    s.mount = { hold: 'center', winch };
    s.winchLoad = S.winchLoad(routed);
    const anchor = S.fishAnchor(s);
    S.fly(s, 0.25, { ...idle, engineOff: true });
    assert.ok(s.pos.z < 0);
    return { flow: s.q.y, x: anchor.x };
  };
  const center = run('center'),
    port = run('port'),
    starboard = run('starboard');
  assert.equal(center.flow, 0);
  assert.equal(center.x, 0);
  assert.ok(port.x < 0 && starboard.x > 0 && port.flow < 0 && starboard.flow > 0);
  assert.equal(port.flow, -starboard.flow);
});

test('neutral stop cancels forward and reverse motion below 10 m/s and preserves lateral drift', () => {
  for (const speed of [-10, -9.99, -2, 2, 9.99, 10]) {
    const s = ship();
    s.thr = 0;
    s.vel.set(3, 0, -speed);
    S.fly(s, S.STEP, { ...idle, throttleStop: true });
    if (Math.abs(speed) < 10) assert.equal(s.vel.z, 0);
    else assert.ok(s.vel.z * speed < 0);
    assert.ok(s.vel.x > 0);
    s.vel.set(0, 0, -speed);
    S.fly(s, S.STEP, { ...idle, throttleStop: true });
    if (Math.abs(speed) < 10) assert.equal(s.vel.length(), 0);
  }
});
