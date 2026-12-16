'use strict';
// Read-only current-source proof. Historical assets, sample cases and source receipts
// remain immutable. The old Hub resources are retained bytes, not current-world evidence.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const receipt = require('./art-current-receipt.json');
const sha = b => crypto.createHash('sha256').update(b).digest('hex');
function admit(root) {
  for (const [file, expected] of Object.entries({ ...receipt.source, ...receipt.retained }))
    assert.equal(
      sha(fs.readFileSync(path.join(root, file))),
      expected,
      'current art source/retained receipt drift: ' + file,
    );
}
function section(text, start, end) {
  const i = text.indexOf(start),
    j = text.indexOf(end, i);
  assert.ok(i >= 0 && j > i, 'current art extraction: ' + start);
  return text.slice(i, j);
}
function generate(root) {
  admit(root);
  const read = f => fs.readFileSync(path.join(root, f), 'utf8');
  const T = require(require.resolve('three', { paths: [root] }));
  const S = require(path.join(root, 'shared.js'))(T);
  T.ColorManagement.enabled = false;
  const a = read('public/_partA.js'),
    w = read('public/_world.js');
  const ctx = vm.createContext({ THREE: T, QUB3: S, console });
  vm.runInContext(
    'const T=THREE,S=QUB3;const {clamp,lerp,HULLS,PAINTS,WEAPONS,VOX}=S;' +
      'const hsh=(x,y,z)=>((x*73856093)^(y*19349663)^(z*83492791))>>>0;' +
      'const GLOW=new T.Texture();const hubResources=[],havenGroup=new T.Group();const VIS={active:false,features:{}};' +
      read('public/_garden.js') +
      '\n' +
      section(a, 'const FACES =', 'const MAT_CLOAK =') +
      section(a, 'function fine(fn, R)', '// meshes share cached geometry') +
      section(w, '// Living-world visuals.', 'function livingFrame(dt)') +
      ';this.api={shipGeo,buildCapital,GARDEN_DATA};',
    ctx,
    { timeout: 30000 },
  );
  const output = new Map();
  const exporter = read('native/tools/export-original-art.cjs');
  // Execute the actual binary serializer and sample builder in memory, without
  // building the retired Hub/whale or permitting filesystem writes.
  const capture = vm.createContext({
    T,
    S,
    ctx,
    api: ctx.api,
    vm,
    Buffer,
    out: 'art',
    manifest: { models: {} },
    fs: {
      writeFileSync: (file, bytes) => {
        assert.match(file, /^art\/[a-z0-9-]+\.bytes$/);
        assert.ok(!output.has(file), 'duplicate generated model');
        output.set(file, Buffer.from(bytes));
      },
    },
    console: { log() {} },
  });
  vm.runInContext(
    section(exporter, 'function save(name, object)', '// Preserve moving subgraphs') +
      "for(const kind of ['guardian','dreadnought'])save(kind,api.buildCapital(kind));" +
      section(exporter, "vm.runInContext('this.materials=", 'for (const [sector, file]') +
      section(
        exporter,
        'const references = [];',
        "fs.writeFileSync(\n  root + '/native/Unity/Assets/QUB3/Editor/VisualReference.json'",
      ) +
      ';this.references=references;',
    capture,
    { timeout: 90000 },
  );
  return { models: output, cases: JSON.parse(JSON.stringify(capture.references)) };
}
function compare(root, generated) {
  assert.equal(generated.models.size, 24, '16 hulls, 6 garden skins, 2 capitals');
  for (const [file, bytes] of generated.models)
    assert.ok(
      bytes.equals(fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/OriginalArt', path.basename(file)))),
      'current full model differs from retained binary: ' + file,
    );
  const historical = JSON.parse(
    fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Editor/VisualReference.json')),
  ).cases;
  assert.equal(historical.length, 251);
  assert.equal(generated.cases.length, 256);
  const key = c => JSON.stringify([c.lo, c.stage]);
  const current = new Map(generated.cases.map(c => [key(c), c]));
  for (const c of historical) assert.deepEqual(current.get(key(c)), c, 'retained visual sample: ' + key(c));
  const original = new Set(historical.map(key));
  const extra = generated.cases.filter(c => !original.has(key(c)));
  assert.deepEqual(
    extra.map(c => c.lo.wep),
    ['flak', 'plasma', 'arc', 'gatling', 'medbeam'],
  );
  // New weapon choices retain geometry and change only source-defined weapon
  // colors. Compare immutable positions and independently calculate the seven
  // possible voxel shade factors; no newly generated golden is accepted.
  const fighter = historical.find(c => c.lo.hull === 'fighter' && c.stage === 0 && !c.lo.skin);
  const S = require(path.join(root, 'shared.js'))(require(require.resolve('three', { paths: [root] })));
  const color = (hex, shade) => [16, 8, 0].map(shift => Math.fround((((hex >> shift) & 255) / 255) * shade));
  const shades = [-3, -2, -1, 0, 1, 2, 3].map(n => 1 + n * 0.015);
  for (const c of extra) {
    assert.deepEqual({ ...c.lo, wep: fighter.lo.wep }, fighter.lo);
    assert.equal(c.stage, fighter.stage);
    assert.equal(c.vertices, fighter.vertices);
    assert.equal(c.samples.length, fighter.samples.length);
    const weaponIndices = [];
    for (const [i, sample] of c.samples.entries()) {
      const old = fighter.samples[i];
      assert.equal(sample.index, old.index);
      assert.deepEqual(sample.p, old.p, 'new weapon must retain fighter geometry');
      const shade = shades.find(s => color(S.WEAPONS[fighter.lo.wep].col, s).every((v, k) => v === old.c[k]));
      if (shade !== undefined) weaponIndices.push(old.index);
      assert.deepEqual(
        sample.c,
        shade === undefined ? old.c : color(S.WEAPONS[c.lo.wep].col, shade),
        'only source-defined weapon colors may change: ' + c.lo.wep + '/' + sample.index,
      );
    }
    assert.deepEqual(weaponIndices, [13068, 14278], 'immutable fighter weapon sample indices');
  }
}
function verify(root) {
  compare(root, generate(root));
  console.log(
    'PASS current art: 24 complete binary models, 251 immutable sample cases, 5 new weapon choices with unchanged geometry and source-defined colors',
  );
}
module.exports = { admit, generate, compare, verify, receipt };
