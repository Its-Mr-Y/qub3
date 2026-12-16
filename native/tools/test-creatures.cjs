#!/usr/bin/env node
'use strict';
// Independent binary parser: compare every exported triangle, normal, palette and bound with the browser oracle.
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const root = path.resolve(process.argv[2]);
const out = path.resolve(process.argv[3] || path.join(__dirname, '../..'));
const V = require(path.join(root, 'fishvox.js'));
const T = require(path.join(root, 'node_modules/three'));
const S = require(path.join(root, 'shared.js'))(T);
const catalog = JSON.parse(
  fs.readFileSync(path.join(out, 'native/Unity/Assets/Resources/OriginalCreatures/catalog.json')),
);
const fixture = JSON.parse(fs.readFileSync(path.join(out, 'native/fixtures/creature-differential.json')));
const sha = b => crypto.createHash('sha256').update(b).digest('hex');
for (const file of ['fishvox.js', 'shared.js', 'public/_fishart.js']) {
  let actual = sha(fs.readFileSync(path.join(root, file)));
  assert.equal(actual, catalog.source[file], file + ' source drift');
  if (file !== 'shared.js') assert.equal(actual, fixture.source[file]);
}
// Historical provenance is not rewritten to match a later whole shared module.
assert.equal(
  sha(fs.readFileSync(path.join(out, 'native/fixtures/creature-differential.json'))),
  '65f117cda693d5dd8ce244fd632dea5d9a127e90a7d2556342652b3cd93b1880',
  'immutable complete creature differential',
);
assert.equal(fixture.source['shared.js'], '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa');
assert.ok(
  [fixture.source['shared.js'], 'f779c7cb406b4773a6249f18236194cf286914eb8918e3254ac8ff3f7e2a2f18'].includes(
    catalog.source['shared.js'],
  ),
  'separately reviewed current creature source',
);
assert.deepEqual(catalog.counts, { fish: 36, junk: 9, total: 45 });
assert.deepEqual(catalog.order, Object.keys(S.FISH));
assert.equal(S.FISH_KEYS.length, 36);
for (const key of catalog.order) {
  const f = S.FISH[key],
    m = V.model(key),
    ref = catalog.models[key],
    expected = fixture.models[key];
  assert.equal(ref.name, f.n);
  assert.equal(ref.sector, f.s);
  assert.equal(ref.rarity, f.r);
  assert.equal(ref.size, f.z);
  assert.deepEqual(ref.palette, V.palette(key, f));
  assert.deepEqual([ref.min, ref.max, ref.direction], [m.min, m.max, m.dir]);
  assert.deepEqual(
    [expected.min, expected.max, expected.dir, expected.voxelCount],
    [m.min, m.max, m.dir, m.list.length],
  );
  const gl = m.list.filter(v => V.GLOW.has(v[3]));
  assert.deepEqual(
    ref.halo,
    gl.filter((_, i) => i % Math.max(1, Math.ceil(gl.length / 12)) === 0).map(v => v),
  );
  const data = fs.readFileSync(path.join(out, 'native/Unity/Assets/Resources/OriginalCreatures', ref.asset));
  assert.equal(sha(data), ref.sha256);
  assert.equal(data.toString('ascii', 0, 4), 'QCR1');
  let offset = 8,
    count = data.readUInt32LE(4),
    triangles = 0;
  const shades = Object.entries(m.groups).filter(([, g]) => g.positions.length);
  assert.equal(count, shades.length);
  assert.deepEqual(
    Object.keys(expected.groups),
    shades.map(([s]) => s),
  );
  for (const [shade, group] of shades) {
    assert.equal(data.toString('ascii', offset, offset + 1), shade);
    let n = data.readUInt32LE(offset + 1);
    offset += 5;
    assert.equal(n * 3, group.positions.length);
    let geometry = Buffer.alloc(n * 3 * 8);
    data.copy(geometry, 0, offset, offset + n * 12);
    data.copy(geometry, n * 12, offset + n * 12, offset + n * 24);
    // Triangles are OUTWARD facing. Reflection into left-handed Unity must swap second and third indices.
    assert.equal(sha(geometry), expected.groups[shade].geometrySha256);
    for (let i = 0; i < group.positions.length; i++) {
      assert.equal(data.readFloatLE(offset + i * 4), group.positions[i]);
      assert.equal(data.readFloatLE(offset + group.positions.length * 4 + i * 4), group.normals[i]);
    }
    offset += n * 24;
    assert.equal(expected.groups[shade].triangles, n / 3);
    triangles += n / 3;
  }
  assert.equal(offset, data.length);
  assert.equal(triangles, ref.triangles);
}
console.log(
  'PASS: 45/45 original models; every triangle and normal, source palette, bounds, orientation, halos, dimensions and provenance',
);
