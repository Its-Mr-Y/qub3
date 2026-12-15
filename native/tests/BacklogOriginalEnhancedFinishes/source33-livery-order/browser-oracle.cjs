'use strict';
// Executes the unmodified browser voxGeo, liveryLayout and liveryBody against the
// imported original catalog. Emits test-only observations OUTSIDE the checkout.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../../..');
const dest = path.resolve(process.argv[2] || '');
assert(process.argv[2] && !dest.startsWith(root + path.sep), 'Use an output-only oracle destination');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const art = read('public/_partA.js'),
  livery = read('public/_liveries.js');
const nativeArt = read('native/Unity/Assets/QUB3/Runtime/OriginalArt.cs');
const liveView = read('native/Unity/Assets/QUB3/Runtime/ShipLiveryView.cs');
// The negative source mutant is IN MEMORY; never write or execute a Unity source mutation.
assert([undefined, '--source-mutant-f+2'].includes(process.argv[3]), 'Unsupported oracle mode');
const nativeView =
  process.argv[3] === '--source-mutant-f+2'
    ? liveView.replace('Source(sourceVertices[f+1])', 'Source(sourceVertices[f+2])')
    : liveView;
if (process.argv[3]) assert.notEqual(nativeView, liveView, 'Old selector source mutation did not apply');
assert.match(nativeArt, /if \(t % 3 == 1\)\s*index = triangles\[t \+ 1\]/);
assert.match(nativeArt, /indices\[i\] = i/);
const production = nativeView.match(/Source\(sourceVertices\[f\+(\d+)\]\), Source\(sourceNormals\[f\]\)/);
assert(production, 'The production opposite selector has changed; review and update the executable regression');
const selector = Number(production[1]);
const catalog = JSON.parse(read('native/Unity/Assets/Resources/OriginalArt/catalog.json'));
const fixture = JSON.parse(read('native/fixtures/sector-actor-reference.json'));
const hulls = [...new Set(fixture.models.filter(m => m.lo && m.stage === 0).map(m => m.lo.hull))];
assert.deepEqual(hulls, ['fighter', 'frigate', 'engineer', 'interceptor', 'lancer', 'recon']);
class Vec {
  constructor(x, y, z) {
    Object.assign(this, { x, y, z });
  }
}
class Box {
  constructor() {
    this.min = new Vec(Infinity, Infinity, Infinity);
    this.max = new Vec(-Infinity, -Infinity, -Infinity);
  }
  expandByPoint(v) {
    for (const a of ['x', 'y', 'z']) {
      this.min[a] = Math.min(this.min[a], v[a]);
      this.max[a] = Math.max(this.max[a], v[a]);
    }
  }
}
class Attr {
  constructor(array, itemSize) {
    Object.assign(this, { array, itemSize, count: array.length / itemSize });
  }
  getX(i) {
    return this.array[i * this.itemSize];
  }
  getY(i) {
    return this.array[i * this.itemSize + 1];
  }
  getZ(i) {
    return this.array[i * this.itemSize + 2];
  }
}
class Geometry {
  constructor() {
    this.attributes = {};
  }
  setAttribute(name, attr) {
    this.attributes[name] = attr;
    return this;
  }
}
const key = (x, y, z) => x + ',' + y + ',' + z;
const ctx = vm.createContext({
  Float32Array,
  Map,
  Math,
  T: { Vector3: Vec, Box3: Box, BufferGeometry: Geometry, BufferAttribute: Attr },
  VOX: catalog.voxelSize,
  key,
  shipVox: h => catalog.ships[h].vox,
});
const start = art.indexOf('const FACES = [', art.indexOf('function sectorLook(name)'));
const end = art.indexOf('function geoOf(parts) {', start);
assert(start > 0 && end > start, 'Missing original browser voxel emitter');
vm.runInContext(art.slice(start, end) + '\nthis.originalVoxGeo = voxGeo;', ctx);
const layoutStart = livery.indexOf('function liveryLayout(lo, sg) {');
const bodyStart = livery.indexOf('function liveryBody(sg, layout) {', layoutStart);
const bodyEnd = livery.indexOf('\nfunction ', bodyStart + 10);
assert(layoutStart > 0 && bodyStart > layoutStart && bodyEnd > bodyStart, 'Missing original browser livery functions');
const browserFunctions =
  'const LIVERY_LAYOUTS = new Map(); const LIVERY_WIDTH = 0.96;\n' +
  livery.slice(layoutStart, bodyEnd) +
  '\nthis.originalLayout=liveryLayout;this.originalLiveryBody=liveryBody;';
assert.match(livery.slice(bodyStart, bodyEnd), /position\.array\[\(f \+ 2\) \* 3 \+ axis\]/);
vm.runInContext(browserFunctions, ctx);
const translation = {
  elements: [
    1,
    0,
    0,
    0,
    0,
    1,
    0,
    0,
    0,
    0,
    1,
    0,
    -catalog.voxelSize / 2,
    -catalog.voxelSize / 2,
    -catalog.voxelSize / 2,
    1,
  ],
};
const cases = [];
for (const hull of hulls)
  for (const stage of [0, 1]) {
    const all = catalog.ships[hull].vox;
    const cut = stage
      ? new Set(
          catalog.ships[hull].cuts
            .slice(0, Math.floor(catalog.ships[hull].cuts.length * 0.1 * stage))
            .map(v => (Array.isArray(v) ? key(...v) : v)),
        )
      : new Set();
    const cells = all.filter(v => !cut.has(key(v[0], v[1], v[2])));
    const solid = new Set(cells.map(v => key(v[0], v[1], v[2])));
    const bodyCells = cells.filter(v => !['g', 'e', 's'].includes(v[3]));
    const geometry = ctx.originalVoxGeo(
      bodyCells.map(v => [...v.slice(0, 3), 0.4, 0.5, 0.6]),
      catalog.voxelSize,
      solid,
      translation,
    );
    const body = new Geometry()
      .setAttribute('position', new Attr(geometry.P, 3))
      .setAttribute('normal', new Attr(geometry.N, 3))
      .setAttribute('color', new Attr(geometry.C, 3));
    const sg = { body };
    const finished = ctx.originalLiveryBody(sg, ctx.originalLayout({ hull }, sg));
    const { uv, color, liveryCoord } = finished.attributes;
    assert.equal(geometry.P.length % 18, 0);
    const rows = [];
    // The source browser emits each cell's visible faces in order; this is
    // independent of native OriginalArt's physical vertex permutation.
    for (const v of bodyCells)
      for (const normal of [
        [1, 0, 0],
        [-1, 0, 0],
        [0, 1, 0],
        [0, -1, 0],
        [0, 0, 1],
        [0, 0, -1],
      ]) {
        if (solid.has(key(v[0] + normal[0], v[1] + normal[1], v[2] + normal[2]))) continue;
        const f = rows.length * 6;
        rows.push([
          v[0],
          v[1],
          v[2],
          v[3],
          ...Array.from(geometry.P.slice(f * 3, f * 3 + 3)),
          ...Array.from(geometry.P.slice((f + 2) * 3, (f + 2) * 3 + 3)),
          ...Array.from(uv.array.slice(f * 2, f * 2 + 2)),
          ...Array.from(uv.array.slice((f + 2) * 2, (f + 2) * 2 + 2)),
          ...Array.from(liveryCoord.array.slice(f * 4, f * 4 + 4)),
          ...Array.from(color.array.slice(f * 3, f * 3 + 3)),
        ]);
      }
    assert.equal(rows.length, geometry.P.length / 18, `Browser face order ${hull}:${stage}`);
    cases.push({ hull, stage, sourceBodyFaces: rows.length, faces: rows });
  }
fs.mkdirSync(path.dirname(dest), { recursive: true });
fs.writeFileSync(
  dest,
  JSON.stringify({
    source: 'unmodified _partA.js voxGeo + _liveries.js liveryLayout/liveryBody',
    productionOppositeOffset: selector,
    voxel: catalog.voxelSize,
    cases,
  }) + '\n',
);
console.log(
  `Browser original executable oracle: ${cases.length} ordinary hull/stage cases, ${cases.reduce((n, c) => n + c.sourceBodyFaces, 0)} SOURCE faces; production opposite f+${selector}; ${dest}`,
);
