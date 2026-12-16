#!/usr/bin/env node
'use strict';
// Executes the ORIGINAL source functions. --verify never writes or refreshes the fixture.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = process.env.QUB3_SOURCE_ROOT || path.resolve(__dirname, '../..');
const output = path.join(__dirname, '../fixtures/sector-mesh-reference.json');
const args = process.argv.slice(2);
if (args.length > 1 || (args.length === 1 && !['--verify', '--export', '--current'].includes(args[0])))
  throw Error(
    'Use --verify (historical read-only), --current (current read-only), OR --export (historical generation), never combine modes',
  );
const exporting = args[0] === '--export';
const current = args[0] === '--current';
const pins = {
  'public/_partA.js': 'cc485f4a25172857217afe51dfe6128cb166851c00c098d5e9b97967c9223ece',
  'shared.js': '0fd147a7c933166d288da229da20e8e6a5711a8fdfb0612052fcc338f4e416fd',
};
// Independent current receipts, not fixture metadata. --current must additionally
// execute these actual functions against every frozen input/result and mutants.
const currentPins = {
  'public/_partA.js': '33adc9034151115ff6ada06e22c6cac1ce537d8e8b3b075127394386dc3dd030',
  'shared.js': 'f779c7cb406b4773a6249f18236194cf286914eb8918e3254ac8ff3f7e2a2f18',
};
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
for (const [file, hash] of Object.entries(current ? currentPins : pins))
  if (sha(fs.readFileSync(path.join(root, file))) !== hash) throw Error('Reviewed source drift: ' + file);
// Reviewed worker04 fixture receipt; never infer trust from fixture metadata alone.
const fixturePin = 'd77d84a68c6883c87693f4014817b5d4fea53c37f099891f20ad2e75d578da06';
if (!exporting && sha(fs.readFileSync(output)) !== fixturePin)
  throw Error('Reviewed mesh fixture drift; verification never updates fixture');
const source = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
function section(start, end) {
  const a = source.indexOf(start),
    b = source.indexOf(end, a + start.length);
  if (a < 0 || b < 0) throw Error('Missing source section ' + start);
  return source.slice(a, b);
}
// Real pinned Three is an offline development dependency, not a runtime oracle.
if (require(path.join(root, 'node_modules/three/package.json')).version !== '0.187.0')
  throw Error('Expected reviewed Three 0.187.0');
const T = require(path.join(root, 'node_modules/three'));
const S = require(path.join(root, 'shared.js'))(T);
T.ColorManagement.enabled = false;
const program =
  section('const FACES =', 'const MAT_CLOAK =') +
  '\n' +
  section('const hsh =', '\n') +
  '\n' +
  section('const VK = S.vkey,', 'const TINT =') +
  '\n' +
  section('const ORE_GLOW =', '// Near rocks draw fine meshes') +
  '\n' +
  'const RSTAT={chunks:0,ms:0,max:0,coarse:0,cms:0};\n' +
  section('function rockCell(a, vi)', 'function astFineStart(a)') +
  '\n' +
  'this.api={rockCell,astChunk,astCoarse,bodyMaterial:MAT_BODY,glowMaterial:MAT_GLOW};';
function meshContext(code) {
  const ctx = vm.createContext({ T, S, performance, G: { mined: new Map() } });
  vm.runInContext(code, ctx, { timeout: 30000 });
  return ctx;
}
let ctx = meshContext(program);
function floats(values, reflectZ) {
  const bytes = Buffer.alloc(values.length * 4);
  values.forEach((v, i) => {
    if (reflectZ && i % 3 === 2) v = -v;
    bytes.writeFloatLE(v === 0 ? 0 : v, i * 4); // canonicalize signed zero, not numerical data
  });
  return sha(bytes);
}
function indices(values) {
  const bytes = Buffer.alloc(values.length * 4);
  for (let i = 0; i < values.length; i += 3) {
    bytes.writeInt32LE(values[i], i * 4);
    bytes.writeInt32LE(values[i + 2], (i + 1) * 4);
    bytes.writeInt32LE(values[i + 1], (i + 2) * 4);
  }
  return sha(bytes);
}
const cases = [];
function add(name, packed, tint, removed = [], coarse = false) {
  const cells = Array.from(packed),
    a = {
      id: 17,
      vox: cells,
      n: cells.length / 4,
      tint,
      idx: new Map(),
      grp: new T.Group(),
      chunks: new Map(),
      fine: new T.Group(),
      chOf: new Map([[0, Array.from({ length: cells.length / 4 }, (_, i) => i)]]),
    };
  for (let i = 0; i < a.n; i++) a.idx.set(S.vkey(...cells.slice(i * 4, i * 4 + 3)), i);
  ctx.G.mined.set(a.id, new Set(removed));
  if (coarse) ctx.api.astCoarse(a);
  else ctx.api.astChunk(a, 0);
  const group = coarse ? a.coarse : a.chunks.get(0),
    expected = {};
  for (const [kind, material] of [
    ['body', ctx.api.bodyMaterial],
    ['glow', ctx.api.glowMaterial],
  ]) {
    const mesh = group.children.find(c => c.material === material);
    const g = mesh?.geometry;
    const P = g?.attributes.position.array || [],
      N = g?.attributes.normal.array || [],
      C = g?.attributes.color.array || [],
      I = g?.index.array || [];
    expected[kind] = {
      vertices: P.length / 3,
      indices: I.length,
      positionSha256: floats(P, true),
      normalSha256: floats(N, true),
      colorSha256: floats(C, false),
      indexSha256: indices(I),
    };
    if (g && Object.hasOwn(g.attributes, 'ao')) throw Error('Unexpected fine/coarse AO');
  }
  cases.push({ name, cells, tint, removed, coarse, size: S.AST_V, expected });
  for (const child of group.children) child.geometry.dispose();
}
if (current) {
  const frozen = JSON.parse(fs.readFileSync(output, 'utf8'));
  // Replay frozen inputs, not today's regenerated fields or changed fixture headers.
  for (const c of frozen.cases) add(c.name, c.cells, c.tint, c.removed, c.coarse);
  assert.deepEqual(cases, frozen.cases, 'Current mesh execution differs from frozen results');
  const controls = [
    ['fine mined-cell removal', 'gone.has(vi)', 'false', 'all-mined'],
    ['coarse voxel scale', 'S.AST_V * 2', 'S.AST_V * 2.1', 'coarse-threshold-4'],
  ];
  for (const [name, from, to, input] of controls) {
    assert.ok(program.includes(from), 'Negative control seam: ' + name);
    ctx = meshContext(program.replace(from, to));
    const c = frozen.cases.find(c => c.name === input);
    assert.ok(c, 'Frozen negative-control input: ' + input);
    add(c.name, c.cells, c.tint, c.removed, c.coarse);
    assert.notDeepEqual(cases.pop(), c, 'Mesh negative control escaped: ' + name);
  }
  console.log(
    `PASS current-source asteroid execution: ${cases.length} frozen cases; ${controls.length} behavioral negative controls; historical fixture ${fixturePin} unchanged; no files written`,
  );
} else {
  add('empty', [], 0);
  for (let tint = 0; tint < 4; tint++) add('tint-' + tint, [-7, -3, 11, 0, 12, 2, -13, 0, 0, 0, 0, 0], tint);
  const mixed = [0, 0, 0, 0, 1, 0, 0, 1, -1, 0, 0, 2, 0, 1, 0, 3, 0, -1, 0, 0, 0, 0, 1, 0, 0, 0, -1, 1];
  add('mixed-solid-neighbors', mixed, 2);
  add('mined-center-exposes-six-faces', mixed, 2, [0]);
  add('all-mined', mixed, 2, [0, 1, 2, 3, 4, 5, 6]);
  add('int8-boundaries', [-128, -128, -128, 0, 127, 127, 127, 3], 3);
  // Preserve ORIGINAL packed-vkey edge-query aliasing, not a cleaner tuple-key approximation.
  add('source-vkey-positive-y-edge', [0, 127, 0, 0, 1, -128, 0, 1], 0);
  add('source-vkey-positive-z-edge', [0, 0, 127, 0, 0, 1, -128, 2], 1);
  const shell = [];
  for (let x = -2; x <= 2; x++)
    for (let y = -2; y <= 2; y++)
      for (let z = -2; z <= 2; z++)
        if (Math.max(Math.abs(x), Math.abs(y), Math.abs(z)) === 2) shell.push(x, y, z, (x * x + y * y + z * z) % 4);
  add('hollow-cavity', shell, 1);
  const coarse = [];
  for (let x = -3; x <= 2; x++)
    for (let y = -2; y <= 1; y++) for (let z = -2; z <= 1; z++) coarse.push(x, y, z, (x * x + y * y + z * z) % 4);
  add('coarse-negative-offset-neighbors', coarse, 1, [3, 4, 5, 6, 7, 8, 9], true);
  for (let count = 1; count <= 8; count++) {
    const a = [];
    for (let i = 0; i < count; i++) a.push(i & 1, (i >> 1) & 1, (i >> 2) & 1, i === 0 ? 3 : 0);
    add('coarse-threshold-' + count, a, 0, [], true);
  }
  const isolated = [];
  for (let i = 0; i < 5000; i++)
    isolated.push(
      (i % 40) * 3 - 60,
      (Math.floor(i / 40) % 25) * 3 - 36,
      Math.floor(i / 1000) * 3 - 6,
      i % 7 === 0 ? 1 : 0,
    );
  add('bounded-multiple-meshes', isolated, 3);
  for (const sector of ['haven', 'drift', 'rim']) {
    const cfg = S.SECTORS[sector],
      field = S.genField(cfg.seed, cfg);
    const selected = [field.reduce((a, b) => (a.n < b.n ? a : b)), field.reduce((a, b) => (a.n > b.n ? a : b))];
    for (let i = 0; i < selected.length; i++) {
      const a = selected[i],
        removed = [0, Math.floor(a.n / 2), a.n - 1];
      add(sector + '-generated-' + (i ? 'largest' : 'smallest'), a.vox, a.tint, removed);
      add(sector + '-generated-coarse-' + (i ? 'largest' : 'smallest'), a.vox, a.tint, removed, true);
    }
  }
  const bytes = Buffer.from(
    JSON.stringify({ format: 'QUB3-asteroid-mesh-checks-1', sourceSha256: pins, canonicalSignedZero: true, cases }) +
      '\n',
  );
  if (sha(bytes) !== fixturePin) throw Error('Generated mesh reference differs from reviewed bytes; do not rebaseline');
  if (exporting) {
    fs.writeFileSync(output, bytes);
    console.log('EXPORTED', cases.length, 'cases', bytes.length, 'bytes');
  } else {
    if (!fs.existsSync(output) || !fs.readFileSync(output).equals(bytes))
      throw Error('Reference mismatch; verification never updates fixture');
    console.log('PASS source-executed asteroid references:', cases.length, 'cases;', sha(bytes));
  }
}
