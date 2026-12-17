const assert = require('node:assert/strict'),
  T = require('three'),
  S = require('./shared')(T);
const owned = { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] };
for (const skin of S.SKINS) {
  const lo = { ...S.DEFLO, skin };
  assert.equal(S.ownedLo(lo, owned).skin, '');
  assert.equal(S.ownedLo(lo, owned, [skin]).skin, skin);
  assert.deepEqual(S.stats(lo, {}), S.stats(S.DEFLO, {}));
}
assert.equal(S.cleanLo({ skin: '__proto__' }).skin, '');
console.log('PASS six cosmetics require entitlement and leave combat stats unchanged');
for (const sector of ['hub', 'rim']) {
  const c = S.SECTORS[sector],
    field = S.genField(c.seed, c),
    hulks = S.genHulks(c.seed, c, field);
  for (let t = 0; t < 1100; t += 2) {
    const p = new T.Vector3(...S.worldPose(sector === 'hub' ? 'guardian' : 'dreadnought', 0, t).p);
    assert.ok(p.length() + 190 < c.size);
    for (const rock of field.concat(hulks))
      assert.ok(p.distanceTo(rock.c) > rock.r0 + 190, 'capital route intersects terrain');
  }
  if (sector === 'hub')
    for (let i = 0; i < 6; i++)
      for (let t = 0; t < 260; t++) {
        const p = new T.Vector3(...S.worldPose('civilian', i, t).p);
        assert.equal(S.hitsWorldPt(p, S.hubBodies()), false);
        for (const h of hulks) assert.ok(p.distanceTo(h.c) > h.r0 + 5, 'civilian intersects derelict');
      }
}
console.log('PASS complete capital orbits and all six civilian routes clear terrain and stay inside sector bounds');
// The capital patrol is directly positioned by worldStep, bypassing ordinary
// ship collision. Check its visible hull (bottom = center y - 26), not its
// intentionally generous 190 m combat radius. The dormant engineer shuttle
// routes are swept as well, so restoring ambient traffic cannot put a hull
// through a moving disc.
const engineerRadius = S.newShip({ lo: S.cleanLo({ hull: 'engineer' }), hub: true }).r;
const cylinderGap = (p, d, radius, low, high) =>
  Math.hypot(
    Math.max(0, Math.hypot(p[0] - d.x, p[2] - d.z) - radius),
    Math.max(0, d.y + low - p[1], p[1] - d.y - high),
  );
let guardianGap = Infinity,
  civilianGap = Infinity;
const dayStart = Date.UTC(2026, 11, 17) / 1000;
for (const offset of [0, 65, 130, 195])
  for (let sec = 0; sec < 86400; sec += 10) {
    const guardian = S.worldPose('guardian', 0, sec + offset).p;
    for (let i = 0; i < 6; i++) {
      const d = S.hubDiscPos(i, dayStart + sec);
      guardianGap = Math.min(guardianGap, guardian[1] - 26 - (d.y + 84));
      for (let route = 0; route < 6; route++) {
        const p = S.worldPose('civilian', route, sec + offset).p;
        civilianGap = Math.min(
          civilianGap,
          cylinderGap(p, d, 190, -26, 0) - engineerRadius,
          cylinderGap(p, d, Math.SQRT2 * 18, 0, 84) - engineerRadius,
          cylinderGap(p, d, 60, -91, -25) - engineerRadius,
        );
      }
    }
  }
assert.ok(guardianGap >= 129, `Guardian visible hull intersects a moving disc (${guardianGap} m)`);
assert.ok(civilianGap > 20, `Civilian route intersects a moving disc (${civilianGap} m)`);
console.log(
  `PASS moving Hub discs clear active guardian and dormant shuttles (minimum ${guardianGap.toFixed(1)} m / ${civilianGap.toFixed(1)} m)`,
);
const n = new T.Vector3();
for (const kind of ['core', 'ring'])
  for (const p of [
    [230, 250, 0],
    [540, 0, 0],
    [0, 120, 940],
    [540, 10, 0],
    [0, 1500, 0],
  ]) {
    const v = new T.Vector3(...p),
      d = S.hubShapeD(v, kind, n);
    assert.ok(Number.isFinite(d));
    assert.ok(n.toArray().every(Number.isFinite));
  }
console.log('PASS shared station distance fields');
