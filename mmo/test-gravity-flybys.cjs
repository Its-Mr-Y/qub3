'use strict';
// node --test mmo/test-gravity-flybys.cjs
// node mmo/test-gravity-flybys.cjs --baseline /path/to/v325.cjs
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { resolve } = require('node:path');
const T = require('three');
const current = require('../shared.js')(T);
const controls = { yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, brake: false, boost: false };
const fighter = S => S.newShip({ id: 1, lo: S.cleanLo({ hull: 'fighter' }), human: {}, alive: true, hub: false });

function range(S) {
  const cfg = S.SECTORS.gravlab;
  const rocks = S.genField(cfg.seed, cfg);
  rocks.push(...S.genHulks(cfg.seed, cfg, rocks));
  assert.equal(rocks.length, 41);
  const center = S.gravityMass(rocks[4], null, 'gravlab').center.clone();
  return { cfg, sector: 'gravlab', gravityScale: cfg.gravityScale, rocks, mined: new Map(), center };
}

function step(S, w, ship, dt, command) {
  S.fly(ship, dt, command, w);
  assert(!ship.boosting);
  // Keep the pre-response sample. A gentle voxel push need not trigger onCrash.
  const pos = ship.pos.clone(),
    vel = ship.vel.clone();
  let crash = false;
  S.collide(ship, w.rocks, () => (crash = true), w.cfg.size, w.mined);
  return { pos, vel, hit: crash || !pos.equals(ship.pos) || !vel.equals(ship.vel) };
}

// Earn the entry speed once in today's full field. Reuse this exact state even
// for the old build so different approach speeds don't confound the comparison.
function approach(w) {
  const s = fighter(current);
  s.pos.set(220, 0, 300);
  s.q.set(0, 1, 0, 0); // face +Z
  s.thr = 0;
  for (let i = 0; i < 150; i++) {
    s.thr = Math.min(1, s.thr + 1.3 / 60); // hold throttle-up for 2.5 s
    assert(!step(current, w, s, 1 / 60, controls).hit);
  }
  return s;
}

function pass(S, w, entry, mode, hz) {
  const ship = fighter(S);
  ship.q.copy(entry.q);
  ship.pos.copy(entry.pos);
  ship.vel.copy(entry.vel);
  ship.thr = mode === 'powered' ? 1 : 0;
  const command = { ...controls, engineOff: mode === 'coast' || mode === 'isolated' };
  const radius = entry.pos.distanceTo(w.center);
  let prev = entry,
    closest = radius,
    peak = entry.vel.length();
  for (let i = 0; i < 12 * hz; i++) {
    const next = step(S, w, ship, 1 / hz, command);
    const r = next.pos.distanceTo(w.center);
    closest = Math.min(closest, S.segDist(prev.pos, next.pos, w.center));
    if (next.hit || r >= radius) {
      // Interpolate velocity at the outbound radius, not the next whole frame.
      const before = prev.pos.distanceTo(w.center);
      const f = next.hit ? 1 : (radius - before) / (r - before);
      if (!next.hit) assert(Math.abs(prev.pos.clone().lerp(next.pos, f).distanceTo(w.center) - radius) < 0.01);
      const v = prev.vel.clone().lerp(next.vel, f);
      return {
        closest,
        peak: Math.max(peak, v.length()),
        turn: T.MathUtils.radToDeg(entry.vel.angleTo(v)),
        exit: next.hit ? null : v.length(),
        seconds: (i + f) / hz,
      };
    }
    peak = Math.max(peak, next.vel.length());
    prev = next;
  }
  assert.fail(`${mode} ${hz} Hz: no exit or contact within 12 s`);
}

function checkPass(S, mode, hz, tag, result, previous, radius, speed) {
  const { closest, peak, turn, exit, seconds } = result;
  assert.equal(exit === null, mode === 'assist', tag);
  if (previous) {
    for (const key of ['closest', 'peak', 'turn', 'seconds'])
      assert(Math.abs(result[key] - previous[key]) < 1, `${tag}: ${key} drift`);
    if (exit !== null) assert(Math.abs(exit - previous.exit) < 1, `${tag}: exit drift`);
  }
  if (mode === 'assist') {
    assert(closest > 75 && closest < 78 && seconds > 6 && seconds < 9 && turn > 54 && turn < 57, tag);
  } else if (mode === 'powered') {
    assert(closest > 165 && closest < 171 && peak < 97 && turn < 2 && exit > 68 && exit < 73, tag);
  } else if (mode === 'isolated') {
    // Single stationary well, capped throughout. Kick-then-drift can leave
    // a first-order speed error; it should shrink when halving the step.
    const g = S.GRAVITY.maxAccel;
    const expectedPeak = Math.sqrt(speed ** 2 + 2 * g * (radius - closest));
    const error = Math.abs(exit - speed);
    assert(Math.abs(peak - expectedPeak) < g / hz && error < g / hz, tag);
    if (previous) assert(error <= 0.55 * Math.abs(previous.exit - speed) + 0.01, tag);
  } else {
    assert(closest > 100 && closest < 110 && peak > 150 && turn > 80 && Math.abs(exit - speed) < 1, tag);
    if (S === current) assert(closest > 106 && peak < 153 && turn < 84, tag);
  }
}

test('engine restart preserves a real slingshot, including the throttle ramp and steering', t => {
  const lab = range(current);
  const flyby = approach(lab);
  for (let i = 0; i < 110; i++) assert(!step(current, lab, flyby, 1 / 60, { ...controls, engineOff: true }).hit);
  const peak = flyby.vel.length();
  assert(peak > flyby.st.spd * 1.65 && flyby.gravityCarry);
  const old = fighter(current);
  old.pos.copy(flyby.pos);
  old.vel.copy(flyby.vel);
  old.q.copy(flyby.q);
  const heading = flyby.vel.clone();
  for (let i = 0; i < 30; i++) {
    const ballistic = flyby.vel.clone();
    current.gravityKick(flyby.pos, ballistic, 1 / 60, lab);
    old.thr = flyby.thr = i < 6 ? 0 : ((i - 5) * 1.3) / 60;
    for (const s of [old, flyby]) assert(!step(current, lab, s, 1 / 60, { ...controls, engineOff: false }).hit);
    assert(Math.abs(flyby.vel.length() - ballistic.length()) < 1e-9);
    if (i < 6) assert(flyby.vel.distanceTo(ballistic) < 1e-9);
  }
  t.diagnostic(
    'Same entry ' +
      peak.toFixed(2) +
      ' m/s. At 0.5 s with carry ' +
      flyby.vel.length().toFixed(2) +
      ' m/s, ordinary assist ' +
      old.vel.length().toFixed(2) +
      ' m/s',
  );
  assert(flyby.vel.length() > old.vel.length() * 2 && flyby.vel.angleTo(heading) > 0.01);
  // No acceleration from toggling in an empty field, even when steering hard.
  const empty = { ...lab, rocks: [] };
  const speed = flyby.vel.length();
  for (let i = 0; i < 180; i++) {
    flyby.thr = 1;
    current.fly(flyby, 1 / 60, { ...controls, engineOff: i % 8 === 0, yaw: 0.7 }, empty);
    assert(Math.abs(flyby.vel.length() - speed) < 1e-8);
  }
  for (const [input, thr, world] of [
    [{ brake: true }, 0, empty],
    [{ throttleStop: true }, 0, empty],
    [{}, -0.2, empty],
    [{}, 0, { ...empty, sector: 'haven' }],
  ]) {
    const s = fighter(current);
    s.gravityCarry = true;
    s.vel.set(0, 0, -speed);
    s.thr = thr;
    current.fly(s, 1 / 60, { ...controls, ...input, engineOff: false }, world);
    assert(!s.gravityCarry && s.vel.length() < speed);
  }
});

test('gravlab fighter: equal-radius coast, zero-throttle assist and straight powered flight', t => {
  const lab = range(current),
    entry = approach(lab),
    speed = entry.vel.length();
  const radius = entry.pos.distanceTo(lab.center);
  assert(Math.abs(radius - 227.47) < 0.1 && Math.abs(speed - 94.97) < 0.1);
  const at = process.argv.indexOf('--baseline');
  const builds = [current];
  if (at !== -1) builds.unshift(require(resolve(process.argv[at + 1]))(T));
  t.diagnostic(`Entry r=${radius.toFixed(3)} m at ${speed.toFixed(3)} m/s. Turn = velocity angle to exit or contact.`);
  t.diagnostic('G mode Hz | closest(m) peak(m/s) turn(deg) exit(m/s) seconds');
  for (const S of builds) {
    const w = S === current ? lab : range(S);
    for (const mode of ['coast', 'assist', 'powered', 'isolated']) {
      const field = mode === 'isolated' ? { ...w, rocks: [w.rocks[4]] } : w;
      let previous;
      for (const hz of [30, 60, 120]) {
        const result = pass(S, field, entry, mode, hz);
        const tag = `${S.GRAVITY.G} ${mode} ${hz}`;
        const row = Object.values(result).map(x => x?.toFixed(3) ?? 'contact');
        t.diagnostic(`${tag} | ${row.join(' ')}`);
        checkPass(S, mode, hz, tag, result, previous, radius, speed);
        previous = result;
      }
    }
  }
});
