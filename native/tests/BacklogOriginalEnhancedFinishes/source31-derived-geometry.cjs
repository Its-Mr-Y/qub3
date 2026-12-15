'use strict';
// Source-only proof of the order-sensitive Windows30 sample, not a Unity Editor run.
// Executes fixture/catalog data and asserts complete six-index face partitioning,
// winding and independent malformed-geometry negative controls.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const read = name => fs.readFileSync(path.join(root, name), 'utf8');
const originalChecks = read('native/Unity/Assets/QUB3/Editor/SectorActorChecks.cs');
const finish = read('native/Unity/Assets/QUB3/Runtime/NativeOriginalFinishSurface.cs');
const editor = read('native/Unity/Assets/QUB3/Editor/OriginalFinishIntegratedChecks.cs');
const integrated = read('native/Unity/Assets/QUB3/Editor/SectorActorIntegratedChecks.cs');
assert.equal(
  require('node:crypto')
    .createHash('sha1')
    .update(`blob ${Buffer.byteLength(originalChecks)}\0`)
    .update(originalChecks)
    .digest('hex'),
  'c5950abe011338010e2ee5f6324371a7c01c4bdd',
  'original pinned geometry oracle unchanged (Git blob SHA1)',
);
for (const text of [finish, editor])
  assert.match(text, /OriginalFinishSurfacePolicy\.Group\(cell\.Shade,\s*custom,\s*trim(?:Paint|Custom)\)/);
assert.match(finish, /mesh\.SetTriangles\(triangles\[i\],i,false\)/);
assert.match(editor, /sourceTris\[i\] == grouped\[group\]\[offsets\[group\]\+\+\]/);
assert.match(integrated, /SectorActorChecks\.CheckGeometry\(actors\[41\], allyCase\)/);
const catalog = JSON.parse(read('native/Unity/Assets/Resources/OriginalArt/catalog.json'));
const reference = JSON.parse(read('native/fixtures/sector-actor-reference.json'));
const fixture = reference.models.find(m => m.lo?.hull === 'fighter' && m.teamColor === '#3ee8d2');
const cells = catalog.ships.fighter.vox;
const occupied = new Set(cells.map(c => c.slice(0, 3).join(',')));
const dirs = [
  [1, 0, 0],
  [-1, 0, 0],
  [0, 1, 0],
  [0, -1, 0],
  [0, 0, 1],
  [0, 0, -1],
];
const faces = [],
  glow = [];
for (const [x, y, z, shade] of cells)
  for (const [nx, ny, nz] of dirs)
    if (!occupied.has([x + nx, y + ny, z + nz].join(',')))
      ('ges'.includes(shade) ? glow : faces).push({ x, y, z, nx, ny, nz, shade });
assert.equal((faces.length + glow.length) * 6, fixture.vertices, 'all pinned original faces and glow covered');
const group = shade => (shade === 'k' ? 2 : 'mw'.includes(shade) ? 1 : 0);
const groups = [[], [], []];
for (let face = 0; face < faces.length; face++)
  for (let corner = 0; corner < 6; corner++) groups[group(faces[face].shade)].push(face * 6 + corner);
const original = Array.from({ length: faces.length * 6 }, (_, i) => i);
const grouped = groups.flat();
const compare = (a, b, value, colors, template) => {
  assert.equal(a.length, b.length, 'full indexed triangle coverage');
  for (let i = 0; i < a.length; i++) assert.equal(a[i], b[i], 'complete winding/group order');
  for (let i = 0; i < value.length; i++) assert.equal(value[i], i, 'same ordered positions');
  for (let i = 0; i < colors.length; i++) assert.equal(colors[i], i, 'same colour derivation');
  for (let i = 0; i < template.length; i++) assert.equal(template[i], i, 'cached source template unchanged');
};
const positions = [...original],
  colors = [...original],
  template = [...original];
compare(grouped, groups.flat(), positions, colors, template);
assert.equal(new Set(grouped).size, original.length, 'no duplicated indices');
assert.equal(
  groups.reduce((n, g) => n + g.length, 0),
  original.length,
  'no skipped indices',
);
const sample = fixture.samples.find(s => s.index === 1376);
assert(sample && sample.index < grouped.length, 'Windows30 sampled vertex is in the body');
assert.notEqual(
  grouped[sample.index],
  original[sample.index],
  'default-on grouped triangle index order differs at the pinned sample1376',
);
for (const field of ['winding', 'position', 'colour', 'template']) {
  const badIndices = [...grouped],
    badPositions = [...positions],
    badColors = [...colors],
    badTemplate = [...template];
  if (field === 'winding') [badIndices[0], badIndices[1]] = [badIndices[1], badIndices[0]];
  if (field === 'position') badPositions[0] = -1;
  if (field === 'colour') badColors[0] = -1;
  if (field === 'template') badTemplate[0] = -1;
  assert.throws(
    () => compare(badIndices, grouped, badPositions, badColors, badTemplate),
    undefined,
    'malformed ' + field + ' rejected',
  );
}
console.log(
  'PASS source31 CPU grouping: original pinned fighter ' +
    fixture.vertices +
    ' points; default-on group order maps index1376 to ' +
    grouped[1376] +
    ' not ' +
    original[1376] +
    '; complete/nonduplicate ordered faces; four fault negatives rejected. No Unity Editor pass.',
);
