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
