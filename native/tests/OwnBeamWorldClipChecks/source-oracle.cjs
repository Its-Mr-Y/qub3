'use strict';
// Execute the ORIGINAL shared.js beamWorld/hitsWorld, never a copied approximation.
const fs = require('fs');
const T = require('three');
const S = require('../../../shared.js')(T);
const ast = (z, vox = [[0, 0, 0, 0]]) => ({ kind: 'voxels', sourceKind: 'asteroid', p: [0, 80, z], vox });
const sphere = (z, r = 5) => ({ kind: 'sphere', sourceKind: 'station', p: [0, 80, z], r });
const cases = [
  {
    name: 'nearest voxel before sphere',
    sector: 'haven',
    bodies: [ast(-90), sphere(-200)],
    o: [0, 80, 0],
    d: [0, 0, -1],
  },
  {
    name: 'accepted removed voxel reveals sphere',
    sector: 'haven',
    bodies: [ast(-90), sphere(-200)],
    removed: [0],
    o: [0, 80, 0],
    d: [0, 0, -1],
  },
  {
    name: 'accepted restored voxel re-clips',
    sector: 'haven',
    bodies: [ast(-90), sphere(-200)],
    removed: [0],
    restored: [0],
    o: [0, 80, 0],
    d: [0, 0, -1],
  },
  {
    name: 'hollow voxel row lets ray through',
    sector: 'haven',
    bodies: [
      ast(-90, [
        [-5, 0, 0, 0],
        [5, 0, 0, 0],
      ]),
      sphere(-200),
    ],
    o: [0, 80, 0],
    d: [0, 0, -1],
  },
  { name: 'sphere nearer than voxel', sector: 'haven', bodies: [sphere(-45), ast(-90)], o: [0, 80, 0], d: [0, 0, -1] },
  { name: 'origin inside accepted voxel', sector: 'haven', bodies: [ast(-90)], o: [0, 80, -90], d: [0, 0, -1] },
  { name: 'origin inside accepted sphere', sector: 'haven', bodies: [sphere(0, 12)], o: [0, 80, 0], d: [0, 0, -1] },
  { name: 'pure miss', sector: 'haven', bodies: [sphere(-80)], o: [80, 80, 0], d: [0, 0, -1] },
  {
    name: 'hulk cubes do not use mining edits',
    sector: 'drift',
    bodies: [{ kind: 'voxels', sourceKind: 'hulk', p: [0, 80, -110], vox: [[0, 0, 0, 4]] }],
    o: [0, 80, 0],
    d: [0, 0, -1],
  },
  {
    name: 'Hub box finite segment',
    sector: 'hub',
    bodies: [{ kind: 'box', sourceKind: 'station', p: [0, 80, -120], half: [4, 14, 4], r: Math.hypot(8, 28, 8) / 2 }],
    o: [0, 80, 0],
    d: [0, 0, -1],
  },
  {
    name: 'Hub core signed distance',
    sector: 'hub',
    bodies: [{ kind: 'core', sourceKind: 'station', p: [0, 250, 0], r: 800 }],
    o: [300, 250, 0],
    d: [-1, 0, 0],
  },
  {
    name: 'Hub ring signed distance',
    sector: 'hub',
    bodies: [{ kind: 'ring', sourceKind: 'station', p: [0, -12, 0], r: 625 }],
    o: [700, -12, 0],
    d: [-1, 0, 0],
  },
  {
    name: 'Hub halo tube',
    sector: 'hub',
    bodies: [{ kind: 'halo', sourceKind: 'station', p: [0, 550, 0], r: 336 }],
    o: [400, 550, 0],
    d: [-1, 0, 0],
  },
];
for (const test of cases) {
  const mined = new Map();
  const rocks = test.bodies.map((b, index) => {
    const c = new T.Vector3(...b.p);
    if (b.kind === 'voxels') {
      const vox = b.vox.flat();
      const a = { c, vox, n: b.vox.length, id: index, idx: new Map(), hulk: b.sourceKind === 'hulk' };
      for (let vi = 0; vi < b.vox.length; vi++) a.idx.set(S.vkey(...b.vox[vi].slice(0, 3)), vi);
      if (b.sourceKind === 'asteroid' && test.removed) mined.set(index, new Set(test.removed));
      if (b.sourceKind === 'asteroid' && test.restored) for (const id of test.restored) mined.get(index).delete(id);
      S.astRadius(a, mined.get(index) || null);
      return a;
    }
    if (b.kind === 'box') return { c, r: b.r, half: new T.Vector3(...b.half), hubBox: true };
    if (b.kind === 'core' || b.kind === 'ring') return { c, r: b.r, hubShape: b.kind };
    if (b.kind === 'halo') return { c, r: b.r, hubHalo: true };
    return { c, r: b.r };
  });
  test.expected = S.beamWorld(new T.Vector3(...test.o), new T.Vector3(...test.d), 850, rocks, mined);
  if (!(test.expected >= 0 && test.expected <= 850)) throw Error(test.name + ': invalid browser result');
}
fs.writeFileSync(process.argv[2], JSON.stringify({ cases }, null, 2) + '\n');
console.log(`Original browser beamWorld/hitsWorld: ${cases.length} source differential cases`);
