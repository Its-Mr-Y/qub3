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
assert.match(view, /int sides = known && side != 0 \? 2 : 1/);
assert.match(view, /Resources\.Load<Shader>\("CombatAdditive"\)/);
assert.match(shader, /Shader "QUB3\/CombatAdditive"/);
assert.equal((build.match(/"QUB3\/CombatAdditive"/g) || []).length, 2, 'shader included and diagnosed in build');
assert.match(view, /OwnedUnityResources\.Release\(material\)/);
assert.match(view, /OwnedUnityResources\.Release\(cube\)/);
console.log(
  'PASS source parity 16 primary+secondary hull mounts, voxel scaling, beam sides, shader resource/build/dispose',
);
