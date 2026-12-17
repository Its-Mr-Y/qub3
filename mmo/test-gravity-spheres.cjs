'use strict';
// Analytic sources are deliberately not part of a game world or a network stream.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const T = require('three');
const S = require('../shared.js')(T);
const V = (...v) => new T.Vector3(...v);
const lab = { sector: 'gravlab', rocks: [] };
const near = (a, b, eps = 1e-10) => assert(Math.abs(a - b) <= eps, `${a} != ${b}`);
const at = (p, bodies, seconds = 0) => S.gravityAt(p, lab, undefined, bodies, seconds);
const planet = (dy = 0) => S.gravitySphere(1e11, 10000, V(), V(0, dy));
const describe = b => ({ ...b, center: b.center.toArray(), velocity: b.velocity.toArray() });

// Also exported to the real Core port via test-voxel-gravity.cjs --fixture.
function samples() {
  const rows = [];
  function sample(p, bodies, seconds = 0) {
    const a = at(p, bodies, seconds);
    assert(a.toArray().every(Number.isFinite));
    rows.push({ p: p.toArray(), bodies: bodies.map(describe), seconds, a: a.toArray() });
    return a;
  }
  const b = planet();
  const g = b.surfaceGravity;
  near(g, 0.6989386487186126);
  near(b.escapeSpeed, 118.23186107971172);
  const pull = x => -sample(V(b.radius * x), [b]).x;
  near(pull(0), 0);
  near(pull(0.5), 1.0625 * g);
  near(pull(1), g);
  near(pull(2), g / 4);
  near(pull(1e4), g / 1e8, 1e-20);
  const h = 1e-6;
  for (const d of [h, -h]) near((pull(1 + d) - g) / d, -2 * g, 5e-6);
  // No classification cliff at the surface/escape crossover (R = 300 m).
  const radii = [1e-200, 1, 72.9, 299.999, 300, 300.001, 1e4, 1e150, 1e300];
  for (const radius of radii) {
    const dense = S.gravitySphere(Number.MAX_VALUE, radius, V());
    assert(dense.surfaceGravity > 0 && dense.surfaceGravity <= 24);
    assert(dense.escapeSpeed > 0 && dense.escapeSpeed <= 120 + 1e-12);
    near(sample(V(radius), [dense]).x, -dense.surfaceGravity, dense.surfaceGravity * 1e-14);
    if (Math.abs(radius - 300) < 1) near(dense.surfaceGravity, 12, 0.00003);
  }
  for (const mass of [0, 1e-8, 1e3, 1e4, 1e10]) {
    const r = 450,
      raw = (5.4 * mass) / r ** 2;
    near(-sample(V(r), [S.gravitySphere(mass, r, V())]).x, raw / (1 + raw / 24 + (2 * raw * r) / 120 ** 2));
  }
  const other = S.gravitySphere(2e10, 4000, V(2e4, 7000, 600), V(-40, 0, 1));
  const p = V(1200, -2e4, 400),
    pair = [planet(30), other];
  const together = sample(p, pair, 12);
  near(together.distanceTo(at(p, [pair[0]], 12).add(at(p, [other], 12))), 0);
  near(S.gravityAt(p, { ...lab, gravityScale: 0.5 }, undefined, pair, 12).length(), together.length() / 2);
  near(S.gravityAt(p, { ...lab, sector: 'hub' }, undefined, pair, 12).length(), 0);
  const left = S.gravitySphere(1e20, 100, V(-100)),
    right = S.gravitySphere(1e20, 100, V(100));
  near(sample(V(), [left, right]).length(), 0);
  near(sample(V(), [left, left, left, left, right]).x, -3 * left.surfaceGravity);
  near(sample(V(), [left, left, left, left]).x, -58.5);
  return rows;
}

// Kick then drift, just like a coasting ship. Use the same initial relative
// state in each frame of reference. Never count a moving center as thrust.
function pass(dy, hz, report) {
  const b = planet(dy),
    bodies = [b],
    dt = 1 / hz;
  const p = V(-30000, 16500),
    v = V(112, dy),
    start = p.length();
  const row = { bodies: [describe(b)], p: p.toArray(), v: v.toArray(), dt };
  const mu = b.surfaceGravity * b.radius ** 2,
    energy = 112 ** 2 / 2 - mu / start,
    angular = 112 * p.y;
  const periapsis = angular ** 2 / mu / (1 + Math.sqrt(1 + 2 * energy * (angular / mu) ** 2));
  // The eccentricity vector points to periapsis. On the symmetric outbound
  // crossing the velocity is the reflection about the tangent at periapsis.
  const periAngle = Math.atan2((angular * 112) / mu - p.y / start, -p.x / start);
  const expectedTurn = T.MathUtils.radToDeg(Math.PI - 2 * periAngle);
  let previous = start,
    closest = start,
    peak = v.length();
  for (let i = 0; i < 700 * hz; i++) {
    const a = at(p, bodies, i * dt);
    v.addScaledVector(a, dt);
    p.addScaledVector(v, dt);
    const r = Math.hypot(p.x, p.y - dy * (i + 1) * dt);
    closest = Math.min(closest, r);
    peak = Math.max(peak, v.length());
    if (r >= start) {
      const out = v.clone().addScaledVector(a, (-dt * (r - start)) / (r - previous));
      const relative = out.clone().sub(b.velocity);
      const turn = T.MathUtils.radToDeg(relative.angleTo(V(1)));
      near(closest, periapsis, 3 / hz);
      near(relative.length(), 112, 0.06 / hz);
      near(turn, expectedTurn, 0.001);
      if (!dy) near(peak, angular / periapsis, 0.0011);
      // Equal radius: delta specific energy = body velocity dot change in relative velocity.
      const gain = (out.lengthSq() - 112 ** 2 - dy ** 2) / 2;
      near(gain, dy * relative.y, 7 / hz);
      if (dy) assert(gain * dy < 0);
      if (report)
        report(
          `${hz} Hz, center Vy=${dy}: closest ${closest.toFixed(4)} m, peak ${peak.toFixed(4)}, relative turn ${turn.toFixed(4)} deg, speed ${Math.hypot(112, dy).toFixed(4)} -> ${out.length().toFixed(4)} (relative ${relative.length().toFixed(5)}) m/s`,
        );
      return { ...row, steps: i + 1, endP: p.toArray(), endV: v.toArray() };
    }
    previous = r;
  }
  assert.fail('missing outbound crossing');
}

module.exports = () => ({ samples: samples(), passes: [0, -30, 30].map(dy => pass(dy, 60)) });
if (require.main === module) {
  test('bounded analytic fields: finite center through far field, smooth joins and multi-source composition', () => {
    samples();
    for (const [m, r] of [
      [1, 0],
      [-1, 2],
      [Infinity, 1],
      [1, NaN],
    ])
      assert.throws(() => S.gravitySphere(m, r, V()), RangeError);
  });
  test('a sub-escape radial launch turns back; a faster one clears four radii with energy to spare', () => {
    const b = planet(),
      bodies = [b],
      dt = 1 / 60;
    for (const ratio of [0.7, 1.05]) {
      const p = V(b.radius),
        v = V(b.escapeSpeed * ratio);
      for (let i = 0; i < 600 / dt && v.x > 0 && p.x < 4 * b.radius; i++) {
        v.addScaledVector(at(p, bodies), dt);
        p.addScaledVector(v, dt);
      }
      if (ratio < 1) {
        assert(v.x <= 0);
        near(p.x, b.radius / (1 - ratio ** 2), 4);
      } else {
        assert(p.x >= 4 * b.radius);
        near(v.x, b.escapeSpeed * Math.sqrt(ratio ** 2 - 1 + b.radius / p.x), 0.02);
      }
    }
  });
  test('static and moving planet-scale passes conserve relative energy and follow the predicted conic', t => {
    for (const hz of [30, 60, 120]) for (const dy of [0, -30, 30]) pass(dy, hz, msg => t.diagnostic(msg));
  });
}
