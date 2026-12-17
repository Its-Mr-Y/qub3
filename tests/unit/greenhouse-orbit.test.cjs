'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const root = fs.existsSync(path.join(__dirname, 'shared.js')) ? __dirname : path.resolve(__dirname, '../..');
const T = require('three');
const S = require(path.join(root, 'shared.js'))(T);
const { createRollout, parseFeed, pairedFeeds } = require(path.join(root, 'greenhouse-orbit.cjs'));
const V = (...p) => new T.Vector3(...p);
const E = 1797494400000;
const pose = (elapsed, epoch = E) => {
  const p = V();
  const yaw = S.greenhouseOrbit(epoch, epoch + elapsed, p);
  return { p, yaw };
};

// Exact inputs to the Unity editor parity check, sampled once per second through
// the rise and a full orbit. Explicitly straddle midnight and phase wrap, too.
if (require.main === module && process.argv[2] === '--vectors') {
  const offsets = Array.from({ length: 1893 }, (_, i) => (i - 1) * 1000);
  offsets.push(1, 19999, 20001, 89999, 90001, 1809999, 1810001, 57599999, 57600001, 86400001, 8640000000);
  fs.writeFileSync(
    process.argv[3],
    JSON.stringify(
      offsets.map(ms => {
        const { p, yaw } = pose(ms);
        return { epoch: E, ts: E + ms, p: p.toArray(), yaw };
      }),
    ),
  );
} else {
  test('gate trajectory is finite, starts at rest, spans 30 minutes, and survives date/phase wrap', () => {
    const start = V(0, 220, 1860);
    assert.deepEqual(pose(0).p, start);
    assert.deepEqual(pose(-5000).p, start);
    assert.ok(pose(1).p.distanceTo(start) < 0.00001);
    assert.ok(pose(1810000).p.distanceTo(pose(3610000).p) < 1e-8);
    for (const invalid of [NaN, Infinity, -Infinity, null, -1, 1.25, 9e15]) {
      assert.equal(S.greenhouseOrbit(invalid, E, start), 0);
      assert.deepEqual(start.toArray(), [0, 220, 1860]);
    }
    for (let ms = 0; ms < 1920000; ms += 125) {
      const { p } = pose(ms);
      assert.ok(Math.abs(Math.hypot(p.x, p.z) - 1860) < 1e-9);
      assert.ok(p.y >= 220 && p.y <= 660);
      assert.ok(p.distanceTo(pose(ms + 125).p) < 10 * 0.125);
    }
  });

  test('moving trigger is swept in ship/gate relative space and works from both radial approaches', () => {
    for (let ms = 90000; ms < 1890000; ms += 30000) {
      const a = pose(ms).p,
        b = pose(ms + 100).p;
      const radial = V(a.x, 0, a.z).normalize();
      for (const sign of [-1, 1]) {
        const p = a.clone().addScaledVector(radial, sign * 64),
          q = b.clone().addScaledVector(radial, -sign * 64);
        assert.ok(S.movingGateCrossing(q, p, b, a), `t=${ms}, direction=${sign}`);
        p.y += 43;
        q.y += 43;
        assert.ok(!S.movingGateCrossing(q, p, b, a), 'pass just above the trigger');
      }
      assert.ok(!S.movingGateCrossing(V(0, 220, 1860), null, b, a), 'no stale trigger at the launch point');
    }
    const a = pose(91000).p,
      b = pose(90000).p;
    const along = a.clone().sub(b).normalize();
    assert.ok(!S.movingGateCrossing(a.clone().addScaledVector(along, 70), b.clone().addScaledVector(along, -70), a, b));
  });

  test('paired, matching feed builds and a drained session set are required; epoch persists across restart', () => {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-orbit-epoch-'));
    try {
      const file = path.join(dir, 'epoch');
      const p = parseFeed('version: v33.4\r\ncommit: bbbbbbbbbb\r\n');
      assert.ok(pairedFeeds(p, p));
      for (const bad of [
        'version: v33.3',
        'version: v33.4',
        'version: v33.4\ncommit: cccccccccc',
        'version: v33.4\nversion: v33.3\ncommit: bbbbbbbbbb',
      ])
        assert.ok(!pairedFeeds(p, parseFeed(bad)));
      const first = createRollout(file, () => E);
      assert.ok(!first.blocksLegacy(false));
      assert.ok(first.blocksLegacy(true));
      assert.ok(!first.advance(false, false));
      assert.ok(!first.advance(true, true));
      assert.equal(first.frame(12), undefined);
      assert.ok(first.advance(true, false));
      assert.deepEqual(first.frame(12), { mid: 12, ts: E, epoch: E + 5000 });
      const later = createRollout(file, () => E + 1830000);
      assert.ok(later.blocksLegacy(false), 'already deployed code never unmoves, even if feeds go missing');
      assert.ok(!later.advance(true, false));
      assert.equal(later.epoch, first.epoch);
      assert.deepEqual(pose(1825000, first.epoch), pose(1825000, later.epoch));
      fs.writeFileSync(file, 'corrupt');
      assert.throws(() => createRollout(file), /refusing to reset phase/);
      fs.rmSync(file);
      fs.mkdirSync(file);
      assert.throws(() => createRollout(file));
      const failed = createRollout(path.join(dir, 'absent', 'epoch'), () => E);
      assert.throws(() => failed.advance(true, false));
      assert.equal(failed.epoch, null);
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  });

  test('full exterior and two radial approaches clear Hub contents and normal ship routes', () => {
    const cfg = S.SECTORS.hub;
    const otherGates = cfg.gates.filter(g => g.to !== 'greenhouse');
    const field = S.genField(cfg.seed, cfg);
    // Conservative exterior AABB, in root-local wire axes; includes the low
    // thrusters and outer undercarriage ring (outer ring, deck and signed roofs).
    const low = [-220, -132, -60],
      high = [220, 142, 190];
    const routeBounds = [-320, 320];
    const routes = [];
    for (const gate of otherGates) {
      const p = V(...gate.p);
      const direction = V(p.x, 0, p.z).normalize();
      for (let r = 1220; r <= Math.hypot(p.x, p.z); r += 10) {
        // The radial deck-to-gate lane including either arrival direction;
        // include a level approach and an interpolated descent to gravlab.
        routes.push(direction.clone().multiplyScalar(r).setY(Math.max(p.y, 260)));
        if (p.y < 0) routes.push(direction.clone().multiplyScalar(r).setY(p.y));
      }
    }
    // Civilian traffic is currently disabled. All phases independently checked
    // on each route which connects a gate to the Hub, not phase-locked to this orbit.
    const shuttles = [];
    for (let i = 0; i < otherGates.length; i++)
      for (let j = 0; j < 260; j++) shuttles.push(V(...S.worldPose('civilian', i, j + 260).p));
    const returnSpot = V(...S.sectorSpot('hub', 'greenhouse').p);
    const menuSpot = V(...S.sectorSpot('hub', 'menu').p);
    const hulks = S.genHulks(cfg.seed, cfg, field);
    const fixed = S.hubBodies().slice(0, 12).concat(hulks, field);
    const metrics = {
      gateGap: Infinity,
      approachObstacles: Infinity,
      fixedObstacles: Infinity,
      routeGap: Infinity,
      routeAt220: Infinity,
      dormantShuttleGap: Infinity,
      guardianGap: Infinity,
      dockDiscGap: Infinity,
      returnTriggerGap: Infinity,
      menuTriggerGap: Infinity,
    };
    function evaluate(g, yaw, baseline = false) {
      const c = Math.cos(yaw),
        s = Math.sin(yaw);
      const boxGap = (p, route = false) => {
        const x = p.x - g.x,
          z = p.z - g.z,
          y = p.y - g.y;
        const a = c * x - s * z,
          b = s * x + c * z;
        if (route) return Math.hypot(a, y, b - Math.max(routeBounds[0], Math.min(routeBounds[1], b)));
        return Math.hypot(
          Math.max(low[0] - a, a - high[0], 0),
          Math.max(low[1] - y, y - high[1], 0),
          Math.max(low[2] - b, b - high[2], 0),
        );
      };
      if (baseline) {
        for (const p of routes) metrics.routeAt220 = Math.min(metrics.routeAt220, boxGap(p));
        return;
      }
      for (const gate of otherGates)
        metrics.gateGap = Math.min(metrics.gateGap, boxGap(V(...gate.p)) - (gate.to === 'quarry' ? 89 : 47));
      for (const body of fixed) {
        metrics.fixedObstacles = Math.min(metrics.fixedObstacles, boxGap(body.c) - body.r);
        metrics.approachObstacles = Math.min(metrics.approachObstacles, boxGap(body.c, true) - body.r);
      }
      for (const p of routes) metrics.routeGap = Math.min(metrics.routeGap, boxGap(p));
      for (const p of shuttles) metrics.dormantShuttleGap = Math.min(metrics.dormantShuttleGap, boxGap(p) - 16);
      // Disc radial extent is 1220 + 190 m at any time, including the underside
      // and spire. Capital route reaches 1230 + 190 m independently of phase.
      metrics.dockDiscGap = Math.min(metrics.dockDiscGap, 1860 + low[2] - 1410, 1860 + routeBounds[0] - 1410);
      metrics.guardianGap = Math.min(metrics.guardianGap, 1860 + low[2] - 1420, 1860 + routeBounds[0] - 1420);
      metrics.returnTriggerGap = Math.min(
        metrics.returnTriggerGap,
        g.distanceTo(returnSpot) - Math.hypot(20, 8, 10) - S.GATE_R,
      );
      metrics.menuTriggerGap = Math.min(
        metrics.menuTriggerGap,
        g.distanceTo(menuSpot) - Math.hypot(32, 12.8, 16) - S.GATE_R,
      );
      assert.ok(Math.hypot(g.x, g.y, g.z) + 400 < cfg.size);
    }
    for (let ms = 0; ms < 1891000; ms += 1000) {
      const { p, yaw } = pose(ms);
      evaluate(p, yaw);
      evaluate(p.clone().setY(220), yaw, true);
    }
    console.log(
      'Clearance (m):',
      JSON.stringify(Object.fromEntries(Object.entries(metrics).map(([k, v]) => [k, +v.toFixed(2)]))),
    );
    assert.equal(metrics.routeAt220, 0, 'constant 220m orbit overlaps modelled through-traffic');
    assert.ok(metrics.routeGap > 60);
    assert.ok(metrics.gateGap > 200);
    assert.ok(metrics.fixedObstacles > 200 && metrics.approachObstacles > 180);
    assert.ok(metrics.dormantShuttleGap > 40);
    assert.ok(metrics.dockDiscGap >= 130 && metrics.guardianGap >= 120);
    assert.ok(metrics.returnTriggerGap > 4 && metrics.menuTriggerGap > 200);
    assert.deepEqual(S.SECTORS.greenhouse.gates, [{ p: [0, 0, -360], to: 'hub' }]);
  });
}
