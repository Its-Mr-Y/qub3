'use strict';
// Source-to-source mount parity; the optional Editor check handles actual Unity resource loading.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const root = process.env.QUB3_SOURCE || path.resolve(__dirname, '../../..');
const T = require(require.resolve('three', { paths: [root] }));
const S = require(path.join(root, 'shared.js'))(T);
const view = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/CombatView.cs'), 'utf8');
const build = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Editor/Build.cs'), 'utf8');
const shader = fs.readFileSync(
  path.join(root, 'native/Unity/Assets/QUB3/Runtime/Resources/CombatAdditive.shader'),
  'utf8',
);
const browser = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const matches = [...view.matchAll(/\{ "(\w+)", new\[\] \{ new Mount\(([^)]+)\), new Mount\(([^)]+)\) \} \}/g)];
assert.equal(matches.length, 16, 'all sixteen hulls present in mounted beam geometry');
for (const [, hull, primary, secondary] of matches) {
  const parse = raw => raw.split(',').map(s => Number(s.trim().replace(/f$/, '')));
  assert.deepEqual(parse(primary), [...S.GUNS[hull], S.HULLS[hull].size], hull + ' primary mount');
  assert.deepEqual(parse(secondary), [...S.GUNS2[hull], S.HULLS[hull].size], hull + ' secondary mount');
}
assert.equal(S.VOX, 0.21);
assert.match(view, /side = m\.Side \* \.21;/);
assert.match(view, /y = m\.Y \* \.21;/);
assert.match(view, /z = m\.Z \* \.21;/);
assert.match(browser, /const sides = g && g\[0\] \? \[-1, 1\] : \[0\]/);
// Current native/server input maps slot 0/1 to left/right wings, not both wings
// for every received beam. The retired browser renderer remains checked above,
// but is not the authority for native per-wing presentation.
function wingContract(source) {
  assert.match(source, /var m = slots\[0\];/);
  assert.match(source, /double xSign = b\.Slot == 0 \? -1 : 1;/);
  assert.match(source, /rotation\.Rotate\(new V3\(xSign \* side \* size, y \* size, z \* size\)\)/);
  assert.doesNotMatch(source, /int sides = known && side != 0/);
}
wingContract(view);
for (const [before, after] of [
  ['b.Slot == 0 ? -1 : 1', 'b.Slot == 0 ? 1 : -1'],
  ['var m = slots[0];', 'var m = slots[b.Slot];'],
  ['xSign * side * size', 'side * size'],
]) {
  assert.ok(view.includes(before));
  assert.throws(() => wingContract(view.replace(before, after)), 'native wing mapping mutation');
}
let wingCases = 0;
for (const [, hull, primary] of matches) {
  const [side, y, z, size] = primary.split(',').map(s => Number(s.trim().replace(/f$/, '')));
  for (const slot of [0, 1])
    for (const yaw of [0, 0.7, -2.1]) {
      const ship = S.newShip({ id: 1, team: 0, skill: 1, lo: { ...S.DEFLO, hull, wep: 'laser', wep2: 'laser' } });
      S.spawnAt(ship, () => 0.5);
      ship.pos.set(23, -41, 19);
      ship.q.setFromAxisAngle(new T.Vector3(0, 1, 0), yaw);
      ship.fireT = ship.fireT2 = ship.heat = ship.heat2 = 0;
      ship.oh = ship.oh2 = false;
      const muzzle = new T.Vector3();
      assert.ok(S.gunFire(ship, new T.Vector3(0, 0, -1), slot, () => 0.5, muzzle, new T.Vector3()));
      // Numerically exercise the source-guarded native equation against real shared gunFire.
      const nativeMount = new T.Vector3((slot === 0 ? -1 : 1) * side * 0.21 * size, y * 0.21 * size, z * 0.21 * size)
        .applyQuaternion(ship.q)
        .add(ship.pos);
      assert.ok(muzzle.distanceTo(nativeMount) < 1e-9, hull + '/' + slot + '/' + yaw);
      wingCases++;
    }
}
assert.equal(wingCases, 96);
assert.match(view, /Resources\.Load<Shader>\("CombatAdditive"\)/);
assert.match(shader, /Shader "QUB3\/CombatAdditive"/);
assert.equal((build.match(/"QUB3\/CombatAdditive"/g) || []).length, 2, 'shader included and diagnosed in build');
assert.match(view, /OwnedUnityResources\.Release\(material\)/);
assert.match(view, /OwnedUnityResources\.Release\(cube\)/);
console.log(
  'PASS source parity 16 primary+secondary hull mounts, voxel scaling, 96 per-wing muzzle cases + 3 negative controls, shader resource/build/dispose',
);
