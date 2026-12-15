const fs = require('fs'),
  path = require('path');
const sourceDir = process.argv[2];
if (!sourceDir)
  throw Error(
    'Usage: node tools/assets/build-garden.cjs <Garden Squadron data directory>. The normal client build uses the checked-in public/_garden.js.',
  );
const fleet = {};
for (const id of ['frog', 'bee', 'strawberry', 'carrot', 'eggplant', 'pea-pod']) {
  const d = JSON.parse(fs.readFileSync(path.join(sourceDir, id + '.json'))),
    cells = new Map();
  for (const [x, y, z, c] of d.voxels) {
    const p = [Math.floor(x / 2), Math.floor(y / 2), Math.floor(z / 2)],
      k = p.join(',');
    let e = cells.get(k);
    if (!e) cells.set(k, (e = { p, counts: new Map() }));
    e.counts.set(c, (e.counts.get(c) || 0) + 1);
  }
  const vox = [...cells.values()].map(e => [...e.p, [...e.counts].sort((a, b) => b[1] - a[1])[0][0]]);
  fleet[id] = { name: d.name, palette: d.palette.map(p => [p.color, p.emissive ? 1 : 0]), vox };
  console.log(id, d.voxels.length, '→', vox.length);
}
fs.writeFileSync(
  path.join(__dirname, '../../public/_garden.js'),
  '// Original Garden Squadron assets, downsampled for live flight. Regenerate with build-garden.cjs.\nconst GARDEN_DATA=' +
    JSON.stringify(fleet) +
    ';\n',
);
