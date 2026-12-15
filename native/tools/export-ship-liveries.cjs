'use strict';
// OFFLINE source canvas bake; browser is headless about:blank, never a game/client/player.
// The shipping Unity client loads only these PNGs; no JavaScript or web view runs there.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { chromium } = require('playwright');
const root = path.resolve(__dirname, '../..');
const dir = path.resolve(
  process.argv[2] || path.join(root, 'native/Unity/Assets/QUB3/Runtime/Resources/OriginalLiveries'),
);
const source = fs.readFileSync(path.join(root, 'public/_liveries.js'), 'utf8');
const layout = fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/OriginalArt/catalog.json'), 'utf8');
const catalog = JSON.parse(layout);
const part = (from, to) => {
  const start = source.indexOf(from),
    end = source.indexOf(to, start);
  if (start < 0 || end <= start) throw Error('Missing reviewed livery source: ' + from);
  return source.slice(start, end);
};
const cells = part('const RECORDER_CELLS =', 'function liveryLayout(');
const material = part('function liveryMaterial(', 'function dressShip(');
// Only substitute the final GPU material constructor: canvas draw operations are
// verbatim source, as are the source cell coordinates and normalized UV contract.
const marker = '  const texture = new T.CanvasTexture(canvas);';
if (material.split(marker).length !== 2) throw Error('Source canvas end changed');
const functionSource = material.slice(0, material.indexOf(marker)) + '  return canvas.toDataURL("image/png");\n}';
const width = /const LIVERY_WIDTH = ([0-9.]+);/.exec(source);
if (!width) throw Error('Source UV strip changed');
const script = `const VOX=${JSON.stringify(catalog.voxelSize)};const LIVERY_WIDTH=${width[1]};
const LIVERY_MATERIALS=new Map();const SKILL_PATTERNS={};\n${cells}\n${functionSource}\nglobalThis.sourceBake=liveryMaterial;`;
const box = vox => {
  const min = [Infinity, Infinity, Infinity],
    max = [-Infinity, -Infinity, -Infinity];
  for (const [x, y, z] of vox)
    for (const [i, v] of [x, y, z].entries()) {
      min[i] = Math.min(min[i], (v - 1) * catalog.voxelSize);
      max[i] = Math.max(max[i], v * catalog.voxelSize);
    }
  const xyz = v => ({ x: v[0], y: v[1], z: v[2] });
  return { min: xyz(min), max: xyz(max) };
};
const entries = [
  ...['sounding-line', 'redshift', 'night-survey', 'event-horizon'].map(id => ({
    id,
    hull: 'fighter',
    skin: null,
    filename: id,
  })),
  ...Object.keys(catalog.ships).map(hull => ({
    id: 'flight-recorder',
    hull,
    skin: null,
    filename: 'flight-recorder--' + hull,
  })),
  { id: 'flight-recorder', hull: 'fighter', skin: 'garden', filename: 'flight-recorder--garden' },
];
(async () => {
  fs.mkdirSync(dir, { recursive: true });
  const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });
  try {
    const page = await browser.newPage({ viewport: { width: 16, height: 16 } });
    await page.goto('about:blank');
    await page.evaluate(script);
    const manifest = {
      source: 'public/_liveries.js',
      sourceSha256: crypto.createHash('sha256').update(source).digest('hex'),
      width: Number(width[1]),
      files: {},
    };
    for (const { id, hull, skin, filename } of entries) {
      const png = await page.evaluate(({ id, hull, skin, box }) => globalThis.sourceBake(id, { hull, skin }, { box }), {
        id,
        hull,
        skin,
        box: box(catalog.ships[hull].vox),
      });
      if (!png.startsWith('data:image/png;base64,')) throw Error('Canvas did not render ' + filename);
      const bytes = Buffer.from(png.slice('data:image/png;base64,'.length), 'base64');
      fs.writeFileSync(path.join(dir, filename + '.png'), bytes);
      manifest.files[filename + '.png'] = crypto.createHash('sha256').update(bytes).digest('hex');
    }
    fs.writeFileSync(path.join(dir, 'manifest.json'), JSON.stringify(manifest, null, 2) + '\n');
    console.log('PASS original source canvas livery raster: ' + entries.length + ' PNGs; ' + dir);
  } finally {
    await browser.close();
  }
})().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
