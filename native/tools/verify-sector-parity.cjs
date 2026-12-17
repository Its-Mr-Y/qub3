#!/usr/bin/env node
'use strict';

// Independent, read-only audit. Never import/run the exporter or refresh its fixtures.
// Unlike the exporter, select complete declarations/statements with the pinned Babel
// parser, run the complete original gate loop and hulkBuild, and inspect real Three
// objects/geometry. Shared sectorData executes the original seeded generators.
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const { spawnSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const vm = require('node:vm');
const { parsers } = require('prettier/plugins/babel');

const ROOT = path.resolve(__dirname, '../..');
const currentMode = process.argv.includes('--current');
const DEFAULT_RESOURCES = path.join(
  ROOT,
  'native/Unity/Assets/Resources',
  currentMode ? 'CurrentSectorsV325' : 'OriginalSectors',
);
// Reviewed source receipt for accepted base 9ac3bf9. Do not derive these pins from
// catalog.json: changing both source and an export must not silently bless drift.
const HISTORICAL_SOURCE_PINS = Object.freeze({
  'shared.js': '0fd147a7c933166d288da229da20e8e6a5711a8fdfb0612052fcc338f4e416fd',
  'public/_partA.js': 'cc485f4a25172857217afe51dfe6128cb166851c00c098d5e9b97967c9223ece',
});
// Current source is admitted separately, never by reading the export's headers.
// Independent execution below must prove every versioned artifact; a source
// receipt alone never blesses missing sectors, changed geometry or material defaults.
const CURRENT_SOURCE_PINS = Object.freeze({
  'shared.js': '14af7c341bab79c8b36bf0b7e3e8877f70c31762124f700dc8f97cd41a5fb3fa',
  'public/_partA.js': '254f86edbe9b6324bafa307fd105460f440c978a067492834f7e99776f0c758b',
});
let SOURCE_PINS;
const SKY_PINS = Object.freeze({
  'qub3-skybox-1-starless-d0aab598.jpg': '642c8e69b3da84c890c8c9112eae6f8c3e7e3c737aedc2f01e72fffb97f56fb4',
  'qub3-skybox-3-unsmooth-315aa31f.jpg': 'd2532edb7d2ffd0019ac0cbe639bc142ad7d2af520507f84bb9696ec345f33f7',
  'qub3-skybox-4-b9d05f58.jpg': '6e8099b127ddc34ce76bbadaa3d78d43daeefc4b75e35097afccf0869c069e3f',
  'qub3-skybox-5-starless-5722bc71.jpg': '39697fceb76ae49de02e3ef675710dcc15d56377bfec2e788456d6bd47d1ed2d',
});
const JSON_FILES = [
  'catalog.json',
  'clouds.json',
  'gate.json',
  'references.json',
  ...(currentMode ? ['material-defaults.json'] : []),
];
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
// Cross-VM prototypes are not relevant to JSON parity, but numeric values are exact.
const plain = value => JSON.parse(JSON.stringify(value));
const same = (actual, expected, label) => assert.deepStrictEqual(actual, plain(expected), label);
const keys = (object, names, label) => same(Object.keys(object).sort(), [...names].sort(), label + ' keys');
const vector = v => [v.x, v.y, v.z];
const hex = n => n.toString(16).padStart(6, '0');

function originalOracle(resources) {
  const actual = Object.fromEntries(
    Object.keys(HISTORICAL_SOURCE_PINS).map(name => [name, sha(fs.readFileSync(path.join(ROOT, name)))]),
  );
  SOURCE_PINS = [HISTORICAL_SOURCE_PINS, CURRENT_SOURCE_PINS].find(receipt =>
    Object.entries(receipt).every(([name, pin]) => actual[name] === pin),
  );
  if (!SOURCE_PINS) {
    const name = Object.keys(actual).find(name => actual[name] !== CURRENT_SOURCE_PINS[name]);
    throw Error('Reviewed original source drift: ' + name);
  }
  for (const [name, pin] of Object.entries(SKY_PINS))
    assert.equal(
      sha(fs.readFileSync(path.join(ROOT, 'public/media', name))),
      pin,
      'Reviewed original sky drift: ' + name,
    );

  const source = fs.readFileSync(path.join(ROOT, 'public/_partA.js'), 'utf8');
  const ast = parsers.babel.parse(source).program;
  const text = node => source.slice(node.start, node.end);
  const declarations = new Map();
  const functions = new Map();
  for (const node of ast.body) {
    if (node.type === 'VariableDeclaration') {
      for (const d of node.declarations) if (d.id.type === 'Identifier') declarations.set(d.id.name, text(d));
    } else if (node.type === 'FunctionDeclaration') functions.set(node.id.name, node);
  }
  function declaration(name) {
    assert.ok(declarations.has(name), 'Original declaration missing: ' + name);
    return 'const ' + declarations.get(name) + ';\n';
  }
  function fn(name) {
    assert.ok(functions.has(name), 'Original function missing: ' + name);
    return text(functions.get(name)) + '\n';
  }
  const T = require('three');
  T.ColorManagement.enabled = false;
  const S = require(path.join(ROOT, 'shared.js'))(T);
  // Fail before constructing thousands of puffs when current world coverage is
  // genuinely missing. Source admission does not bless an incomplete art receipt.
  const received = JSON.parse(fs.readFileSync(path.join(resources, 'catalog.json'), 'utf8'));
  keys(received.sectors, Object.keys(S.SECTORS), 'Catalog sectors (current source coverage)');
  const scene = new T.Scene();
  scene.fog = new T.Fog(0, 0, 10000);
  const sun = new T.DirectionalLight();
  const context = vm.createContext({ T, S, scene, sun, G: {}, GLOW: new T.Texture() });
  const run = code =>
    vm.runInContext(code, context, { timeout: 30000, filename: 'executed-original-sector-oracle.js' });
  run(
    'let gasGroup = null; const SECT_DATA = {}; let havenGroup = new T.Group();' +
      'let selectedPanorama; function selectPanorama(file) { selectedPanorama = file; }',
  );
  for (const name of [
    'LIGHT_SCALE',
    'PANORAMAS',
    'FACES',
    'CORN',
    'TRI',
    'key',
    'hsh',
    'ORE_GLOW',
    'AST_COL',
    'HULK_COL',
    'GAS_MATS',
    'MAT_BODY',
    'MAT_GLOW',
    'VK',
    'bodySolid',
  ])
    run(declaration(name));
  for (const name of [
    'sectorLook',
    'voxGeo',
    'geoOf',
    'quads',
    'addQuads',
    'rockCell',
    'hulkBuild',
    'buildGasClouds',
    'dropGasClouds',
    'sectorData',
  ])
    run(fn(name));

  // Instrument function boundaries only. Source bodies and real Three meshes are unchanged.
  run(`const sourceVoxGeo = voxGeo, sourceQuads = quads;
    let gateCalls = [], hulkCells;
    voxGeo = (...args) => { const geometry = sourceVoxGeo(...args); gateCalls.push({cells:args[0], solid:args[2], geometry}); return geometry; };
    quads = (...args) => { hulkCells = args[0]; return sourceQuads(...args); };
    this.api = {
      look(name) { sectorLook(name); return {fog:scene.fog.color.getHex(),sun:sun.color.getHex(),intensity:sun.intensity/LIGHT_SCALE,file:selectedPanorama}; },
      clouds(name) { dropGasClouds(); buildGasClouds(name); return {centers:G.clouds,sprites:gasGroup.children}; },
      data:sectorData, cell:rockCell,
      hulk(h) { const parent = new T.Group(); hulkBuild(h,parent); const cells = hulkCells; parent.traverse(o => o.geometry && o.geometry.dispose()); return cells; },
      mesh:sourceVoxGeo,
      palettes:{asteroid:AST_COL,ore:ORE_GLOW,hulk:HULK_COL,gas:GAS_MATS}
    };`);
  const api = context.api;
  // Execute the entire original for-of gate statement, not an exporter-selected
  // prefix of its voxel generator. This also checks its actual mesh assembly.
  const gateLoops = functions
    .get('buildHaven')
    .body.body.filter(
      n =>
        n.type === 'ForOfStatement' &&
        n.right.type === 'MemberExpression' &&
        n.right.object.name === 'cfg' &&
        n.right.property.name === 'gates',
    );
  assert.equal(gateLoops.length, 1, 'Unique original buildHaven gate loop');
  const gates = {};
  for (const [variant, to] of [
    ['normal', 'haven'],
    ['red', currentMode ? 'crucible' : 'rim'],
  ]) {
    context.auditDestination = to;
    run(
      'gateCalls = []; havenGroup = new T.Group(); { const cfg = {gates:[{to:auditDestination,p:[0,0,0]}]};' +
        text(gateLoops[0]) +
        ' } this.auditGate = {calls:gateCalls,group:havenGroup};',
    );
    const { calls, group } = context.auditGate;
    assert.equal(calls.length, 2, 'Original gate body/glow calls');
    assert.equal(group.children.length, 1, 'Original gate group');
    const meshes = group.children[0].children;
    assert.equal(meshes.length, 2, 'Original gate real Three meshes');
    gates[variant] = { calls, meshes };
  }
  if (currentMode) {
    // Audit every real destination, not just two representatives. In today's game
    // Rim is PvE/cyan; Crucible is PvP/red. Never encode redness from sector names.
    assert.equal(S.SECTORS.rim.pvp, false, 'Accepted Rim is PvE');
    assert.equal(S.SECTORS.crucible.pvp, true, 'Accepted Crucible is PvP');
    for (const [name, cfg] of Object.entries(S.SECTORS)) {
      context.auditDestination = name;
      run(
        'gateCalls = []; havenGroup = new T.Group(); { const cfg = {gates:[{to:auditDestination,p:[0,0,0]}]};' +
          text(gateLoops[0]) +
          ' } this.auditGate = {calls:gateCalls,group:havenGroup};',
      );
      const actual = context.auditGate,
        expected = gates[cfg.pvp ? 'red' : 'normal'];
      assert.equal(actual.calls.length, 2, name + ' actual gate mesh count');
      for (let i = 0; i < 2; i++) {
        same(plain(actual.calls[i].cells), expected.calls[i].cells, name + ' actual destination gate cells/colors');
        for (const key of ['position', 'normal', 'color'])
          assert.deepEqual(
            Array.from(actual.group.children[0].children[i].geometry.attributes[key].array),
            Array.from(expected.meshes[i].geometry.attributes[key].array),
            name + ' real gate ' + key,
          );
      }
    }
  }
  const sectors = {},
    materialDefaults = {};

  for (const name of Object.keys(S.SECTORS)) {
    const look = api.look(name);
    const warnings = [];
    const priorWarn = console.warn;
    let built;
    try {
      if (currentMode) console.warn = (...args) => warnings.push(args);
      built = api.clouds(name); // unchanged source, real Three, no exporter shim
    } finally {
      console.warn = priorWarn;
    }
    const { centers, sprites } = built;
    if (currentMode) {
      const expectedWarnings = api.palettes.gas[name] === undefined ? sprites.length : 0;
      assert.equal(warnings.length, expectedWarnings, name + ' diagnosed material warnings');
      assert.ok(
        warnings.every(
          args => args.length === 1 && args[0] === "THREE.Material: parameter 'color' has value of undefined.",
        ),
        name + ' no unrelated material warning may be ignored',
      );
      if (expectedWarnings)
        assert.ok(
          sprites.every(p => p.material.color.getHex() === 0xffffff),
          name + ' real Three default is white',
        );
      materialDefaults[name] = {
        undefinedColorWarnings: warnings.length,
        effectiveColor: sprites.length ? sprites[0].material.color.getHexString() : null,
      };
    }
    assert.equal(sprites.length, centers.length * 18, 'Original cloud18puffs: ' + name);
    const clouds = centers.map((c, i) => ({
      id: c.id,
      center: vector(c.c),
      radius: c.r,
      puffs: sprites.slice(i * 18, (i + 1) * 18).map(p => ({
        position: vector(p.position),
        diameter: p.scale.x,
        color: [p.material.color.r, p.material.color.g, p.material.color.b],
        opacity: p.material.opacity,
      })),
    }));
    const data = api.data(name);
    sectors[name] = { look, clouds, data, hulkCells: data.hulks.map(h => api.hulk(h)) };
  }
  return { S, api, gates, sectors, materialDefaults };
}

function verify(resources, oracle) {
  const files = fs.readdirSync(resources);
  same(
    files.filter(n => !n.endsWith('.meta')).sort(),
    [...JSON_FILES, ...Object.keys(SKY_PINS)].sort(),
    'Resource filenames',
  );
  const load = name => JSON.parse(fs.readFileSync(path.join(resources, name), 'utf8'));
  const catalog = load('catalog.json'),
    clouds = load('clouds.json'),
    gate = load('gate.json'),
    refs = load('references.json');
  const provenance = { ...SOURCE_PINS };
  for (const [name, pin] of Object.entries(SKY_PINS)) {
    provenance['public/media/' + name] = pin;
    assert.equal(sha(fs.readFileSync(path.join(resources, name))), pin, 'Exported sky hash: ' + name);
  }
  same(catalog.sourceSha256, provenance, 'Catalog provenance');
  same(refs.sourceSha256, SOURCE_PINS, 'Reference provenance');
  keys(
    catalog,
    [
      'format',
      'sourceSha256',
      'voxelMeters',
      'coarseVoxelMeters',
      'gateTriggerMeters',
      'gateGeometry',
      'clouds',
      'references',
      'sectors',
    ],
    'Catalog',
  );
  assert.equal(catalog.format, currentMode ? 'QUB3-current-sectors-v325' : 'QUB3-original-sectors-1', 'Catalog format');
  if (currentMode)
    same(
      load('material-defaults.json'),
      {
        format: 'QUB3-current-material-defaults-v325',
        behavior: 'Three SpriteMaterial ignores undefined color and retains default white; no invented sector color',
        sectors: oracle.materialDefaults,
      },
      'Diagnosed material defaults',
    );
  assert.equal(catalog.voxelMeters, oracle.S.AST_V, 'Fine voxel meters');
  assert.equal(catalog.coarseVoxelMeters, oracle.S.AST_C, 'Coarse voxel meters');
  assert.equal(catalog.gateTriggerMeters, oracle.S.GATE_R, 'Gate trigger meters');
  assert.equal(catalog.gateGeometry, 'gate', 'Gate resource reference');
  assert.equal(catalog.clouds, 'clouds', 'Cloud resource reference');
  assert.equal(catalog.references, 'references', 'Golden resource reference');
  const names = Object.keys(oracle.S.SECTORS);
  keys(catalog.sectors, names, 'Catalog sectors');
  keys(clouds, names, 'Cloud sectors');
  keys(refs.field, names, 'Reference sectors');
  for (const name of names) {
    const cfg = oracle.S.SECTORS[name],
      expected = oracle.sectors[name],
      entry = catalog.sectors[name];
    keys(
      entry,
      [
        'name',
        ...(currentMode ? ['pvp', 'cloudCount'] : []),
        'seed',
        'fieldCount',
        'hulkCount',
        'fog',
        'sun',
        'sunIntensity',
        'panoramaFile',
        'panoramaResource',
        'gasColor',
        'gates',
      ],
      name + ' catalog',
    );
    for (const [key, value] of Object.entries({
      name: cfg.name,
      ...(currentMode ? { pvp: !!cfg.pvp, cloudCount: expected.clouds.length } : {}),
      seed: cfg.seed,
      fieldCount: cfg.n,
      hulkCount: cfg.hulks,
      fog: hex(expected.look.fog),
      sun: hex(expected.look.sun),
      sunIntensity: expected.look.intensity,
      panoramaFile: expected.look.file,
      panoramaResource: expected.look.file.replace(/\.jpg$/, ''),
      gasColor: currentMode
        ? oracle.materialDefaults[name].effectiveColor
        : name === 'hub'
          ? null
          : hex(oracle.api.palettes.gas[name]),
    }))
      same(entry[key], value, name + ' ' + key);
    same(
      entry.gates,
      cfg.gates.map(g => ({ to: g.to, position: g.p, red: !!oracle.S.SECTORS[g.to].pvp })),
      name + ' gates',
    );
    same(clouds[name], expected.clouds, name + ' cloud18puffs');
    const fieldRef = refs.field[name],
      { field, hulks } = expected.data;
    keys(fieldRef, ['count', 'hulkCount', 'asteroids', 'derelicts'], name + ' field');
    assert.equal(field.length, cfg.n, name + ' original field count');
    assert.equal(hulks.length, cfg.hulks, name + ' original hulk count');
    assert.equal(fieldRef.count, field.length, name + ' reference field count');
    assert.equal(fieldRef.hulkCount, hulks.length, name + ' reference hulk count');
    const chosen = [field[0], field[Math.floor(field.length / 2)], field[field.length - 1]].filter(Boolean);
    assert.equal(fieldRef.asteroids.length, chosen.length, name + ' sampled asteroid count');
    assert.equal(fieldRef.derelicts.length, hulks.length, name + ' sampled derelict count');
    chosen.forEach((body, i) =>
      verifyBody(
        fieldRef.asteroids[i],
        body,
        index => oracle.api.cell(body, index),
        { tint: body.tint, shape: body.shape },
        name + ' asteroid ' + i,
      ),
    );
    hulks.forEach((body, i) =>
      verifyBody(
        fieldRef.derelicts[i],
        body,
        index => expected.hulkCells[i][index],
        { swap: body.swap, lengthGridUnits: body.L },
        name + ' hulk ' + i,
      ),
    );
  }
  verifyGates(gate, refs.gates, oracle);
  same(refs.asteroidBaseColors, oracle.api.palettes.asteroid, 'Asteroid source palette');
  same(refs.oreGlow, oracle.api.palettes.ore, 'Ore source palette');
  same(refs.derelictBaseColors, oracle.api.palettes.hulk, 'Derelict source palette');
  assert.equal(refs.fineVoxelMeters, oracle.S.AST_V, 'Reference fine voxel meters');
  assert.equal(refs.coarseVoxelMeters, oracle.S.AST_C, 'Reference coarse voxel meters');
  assert.equal(refs.coarseOriginOffsetMeters, oracle.S.AST_V / 2, 'Reference coarse origin offset');
  assert.equal(
    refs.faceRules,
    'quads(cells, s, bodySolid(a, gone), o): emit only exposed neighbor faces; four shared vertices, six indices per face',
    'Reference face rules',
  );
  assert.equal(
    refs.ambientOcclusion,
    'none in original sector rock/hulk quads; Lambert body normals and Basic glow, no occlusion multiplier',
    'Reference ambient occlusion',
  );
  // These descriptive fields are schema documentation, not substitute behavioral oracles.
  assert.equal(refs.fineRockNoise, '0.78 + (hsh(x,y,z)%9)*0.05', 'Fine noise description');
  assert.equal(
    refs.derelictNoise,
    '0.85 + (hsh(x,y,z)%7)*0.03; lit types 2 and 4 use multiplier 1',
    'Derelict noise description',
  );
  assert.equal(refs.coarseVisibleMinCells, 3, 'Coarse visibility description');
  assert.equal(refs.coarseGlowMinCells, 4, 'Coarse glow description');
  keys(
    refs,
    [
      'sourceSha256',
      'asteroidBaseColors',
      'oreGlow',
      'gates',
      'derelictBaseColors',
      'fineVoxelMeters',
      'coarseVoxelMeters',
      'coarseOriginOffsetMeters',
      'faceRules',
      'ambientOcclusion',
      'fineRockNoise',
      'coarseVisibleMinCells',
      'coarseGlowMinCells',
      'derelictNoise',
      'field',
    ],
    'References',
  );
}

function verifyBody(ref, body, color, extra, label) {
  keys(ref, ['id', 'center', 'radius', 'voxelCount', 'voxelSha256', 'samples', ...Object.keys(extra)], label);
  for (const [key, value] of Object.entries({
    id: body.id,
    center: vector(body.c),
    radius: body.r,
    voxelCount: body.n,
    ...extra,
  }))
    same(ref[key], value, label + ' ' + key);
  const bytes = Buffer.from(body.vox.buffer, body.vox.byteOffset, body.vox.byteLength);
  assert.equal(ref.voxelSha256, sha(bytes), label + ' voxel hash');
  const indices = [...new Set([0, Math.floor(body.n / 2), body.n - 1])];
  assert.equal(ref.samples.length, indices.length, label + ' sample count');
  indices.forEach((index, i) => {
    same(
      ref.samples[i],
      { index, voxel: Array.from(body.vox.subarray(index * 4, index * 4 + 4)), color: color(index) },
      label + ' sample ' + index,
    );
  });
}

function verifyGates(gate, refs, oracle) {
  keys(gate, ['voxelMeters', 'plane', 'tubeGridUnits', 'radiusGridUnits', 'exposedFaces', 'variants'], 'Gate');
  assert.equal(gate.voxelMeters, 1.5, 'Gate voxel meters');
  assert.equal(gate.plane, 'XY', 'Gate plane');
  assert.equal(gate.tubeGridUnits, 3.2, 'Gate tube grid units');
  assert.equal(gate.radiusGridUnits, 26, 'Gate radius grid units');
  assert.equal(gate.exposedFaces, true, 'Gate exposed faces');
  keys(gate.variants, ['normal', 'red'], 'Gate variants');
  keys(refs, ['normal', 'red'], 'Gate references');
  for (const variant of ['normal', 'red']) {
    const exported = gate.variants[variant],
      { calls, meshes } = oracle.gates[variant],
      reference = refs[variant];
    keys(exported, ['body', 'glow', 'occupied'], variant + ' gate');
    same(exported.body, calls[0].cells, variant + ' gate body source cells');
    same(exported.glow, calls[1].cells, variant + ' gate glow source cells');
    const occupied = new Set([...exported.body, ...exported.glow].map(c => c.slice(0, 3).join(',')));
    assert.equal(occupied.size, exported.body.length + exported.glow.length, variant + ' gate duplicate cells');
    assert.equal(exported.occupied, occupied.size, variant + ' gate occupied');
    assert.equal(occupied.size, calls[0].solid.size, variant + ' source gate occupancy');
    keys(
      reference,
      [
        'cells',
        'bodyCells',
        'glowCells',
        'bodyVertices',
        'glowVertices',
        'bodyFirstPositions',
        'glowFirstPositions',
        'bodyFirstColors',
        'glowFirstColors',
      ],
      variant + ' gate reference',
    );
    assert.equal(reference.cells, occupied.size, variant + ' gate reference cells');
    for (const [i, kind] of ['body', 'glow'].entries()) {
      const sourceGeometry = meshes[i].geometry;
      assert.equal(reference[kind + 'Cells'], exported[kind].length, variant + ' gate reference ' + kind + ' cells');
      assert.equal(
        reference[kind + 'Vertices'],
        sourceGeometry.getAttribute('position').count,
        variant + ' gate vertices',
      );
      same(
        reference[kind + 'FirstPositions'],
        Array.from(sourceGeometry.getAttribute('position').array.slice(0, 18)),
        variant + ' gate sample positions',
      );
      same(
        reference[kind + 'FirstColors'],
        Array.from(sourceGeometry.getAttribute('color').array.slice(0, 18)),
        variant + ' gate sample colors',
      );
      // Rebuild from exported cells via the original mesher; compare every triangle
      // position, normal and color against the independently executed gate loop.
      const mesh = oracle.api.mesh(exported[kind], gate.voxelMeters, occupied);
      for (const [attribute, array] of [
        ['position', mesh.P],
        ['normal', mesh.N],
        ['color', mesh.C],
      ])
        same(
          Array.from(array),
          Array.from(sourceGeometry.getAttribute(attribute).array),
          variant + ' gate complete ' + attribute,
        );
    }
  }
}

function selfTest(resources, oracle) {
  const temporary = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-sector-parity-'));
  const fingerprints = () =>
    fs
      .readdirSync(resources)
      .sort()
      .map(n => [n, sha(fs.readFileSync(path.join(resources, n)))]);
  const before = fingerprints();
  let count = 0;
  try {
    fs.cpSync(resources, temporary, { recursive: true });
    const mutation = (name, file, change, diagnostic) => {
      const target = path.join(temporary, file),
        original = fs.readFileSync(target);
      try {
        if (file.endsWith('.json')) {
          const value = JSON.parse(original);
          change(value);
          fs.writeFileSync(target, JSON.stringify(value));
        } else {
          const bytes = Buffer.from(original);
          change(bytes);
          fs.writeFileSync(target, bytes);
        }
        assert.throws(
          () => verify(temporary, oracle),
          error => error.message.includes(diagnostic),
          'Negative control did not reject correctly: ' + name,
        );
        count++;
      } finally {
        fs.writeFileSync(target, original);
      }
    };
    mutation(
      'catalog provenance',
      'catalog.json',
      v => {
        v.sourceSha256['shared.js'] = '0'.repeat(64);
      },
      'Catalog provenance',
    );
    mutation(
      'reference provenance',
      'references.json',
      v => {
        v.sourceSha256['public/_partA.js'] = '0'.repeat(64);
      },
      'Reference provenance',
    );
    mutation(
      'sky bytes',
      Object.keys(SKY_PINS)[0],
      v => {
        v[20] ^= 1;
      },
      'Exported sky hash',
    );
    mutation(
      'sky filename',
      'catalog.json',
      v => {
        v.sectors.hub.panoramaFile = 'invented.jpg';
      },
      'hub panoramaFile',
    );
    mutation(
      'sky resource',
      'catalog.json',
      v => {
        v.sectors.rim.panoramaResource += '-wrong';
      },
      'rim panoramaResource',
    );
    mutation(
      'fog',
      'catalog.json',
      v => {
        v.sectors.haven.fog = 'ffffff';
      },
      'haven fog',
    );
    mutation(
      'sun color',
      'catalog.json',
      v => {
        v.sectors.drift.sun = '000000';
      },
      'drift sun',
    );
    mutation(
      'sun intensity',
      'catalog.json',
      v => {
        v.sectors.rim.sunIntensity *= Math.PI;
      },
      'rim sunIntensity',
    );
    mutation(
      'gate trigger',
      'catalog.json',
      v => {
        v.gateTriggerMeters = 39;
      },
      'Gate trigger meters',
    );
    mutation(
      'gate world position',
      'catalog.json',
      v => {
        v.sectors.hub.gates[0].position[0]++;
      },
      'hub gates',
    );
    mutation(
      'gate red destination',
      'catalog.json',
      v => {
        v.sectors.hub.gates[2].red = !v.sectors.hub.gates[2].red;
      },
      'hub gates',
    );
    mutation(
      'gas source color',
      'catalog.json',
      v => {
        v.sectors.rim.gasColor = '000000';
      },
      'rim gasColor',
    );
    mutation(
      'cloud count',
      'clouds.json',
      v => {
        v.haven.pop();
      },
      'haven cloud18puffs',
    );
    mutation(
      '18 puffs',
      'clouds.json',
      v => {
        v.drift[0].puffs.pop();
      },
      'drift cloud18puffs',
    );
    mutation(
      'cloud center',
      'clouds.json',
      v => {
        v.rim[0].center[0]++;
      },
      'rim cloud18puffs',
    );
    mutation(
      'cloud radius',
      'clouds.json',
      v => {
        v.haven[0].radius++;
      },
      'haven cloud18puffs',
    );
    mutation(
      'puff position',
      'clouds.json',
      v => {
        v.haven[0].puffs[1].position[2]++;
      },
      'haven cloud18puffs',
    );
    mutation(
      'puff diameter',
      'clouds.json',
      v => {
        v.haven[0].puffs[0].diameter++;
      },
      'haven cloud18puffs',
    );
    mutation(
      'puff color',
      'clouds.json',
      v => {
        v.rim[0].puffs[0].color[0] = 0;
      },
      'rim cloud18puffs',
    );
    mutation(
      'puff opacity',
      'clouds.json',
      v => {
        v.drift[0].puffs[0].opacity = 1;
      },
      'drift cloud18puffs',
    );
    mutation(
      'gate cell position',
      'gate.json',
      v => {
        v.variants.normal.body[0][0]++;
      },
      'normal gate body source cells',
    );
    mutation(
      'gate glow color',
      'gate.json',
      v => {
        v.variants.red.glow[0][3] = 0;
      },
      'red gate glow source cells',
    );
    mutation(
      'gate occupied',
      'gate.json',
      v => {
        v.variants.red.occupied--;
      },
      'red gate occupied',
    );
    mutation(
      'gate sampled geometry',
      'references.json',
      v => {
        v.gates.normal.bodyFirstPositions[0]++;
      },
      'normal gate sample positions',
    );
    mutation(
      'gate sampled color',
      'references.json',
      v => {
        v.gates.red.glowFirstColors[0] = 0;
      },
      'red gate sample colors',
    );
    mutation(
      'field count',
      'references.json',
      v => {
        v.field.haven.count++;
      },
      'haven reference field count',
    );
    mutation(
      'hulk count',
      'references.json',
      v => {
        v.field.hub.hulkCount++;
      },
      'hub reference hulk count',
    );
    mutation(
      'voxel hash',
      'references.json',
      v => {
        v.field.rim.asteroids[0].voxelSha256 = '0'.repeat(64);
      },
      'rim asteroid 0 voxel hash',
    );
    mutation(
      'asteroid sample geometry',
      'references.json',
      v => {
        v.field.haven.asteroids[0].samples[0].voxel[0]++;
      },
      'haven asteroid 0 sample',
    );
    mutation(
      'asteroid source color',
      'references.json',
      v => {
        v.field.drift.asteroids[0].samples[0].color[3] = 0;
      },
      'drift asteroid 0 sample',
    );
    mutation(
      'hulk sample geometry',
      'references.json',
      v => {
        v.field.hub.derelicts[0].samples[0].voxel[0]++;
      },
      'hub hulk 0 sample',
    );
    mutation(
      'hulk source color',
      'references.json',
      v => {
        v.field.rim.derelicts[0].samples[0].color[3] = 0;
      },
      'rim hulk 0 sample',
    );
    mutation(
      'source palette',
      'references.json',
      v => {
        v.oreGlow['1'][0] = 0;
      },
      'Ore source palette',
    );
    if (currentMode) {
      mutation(
        'destination PvP field',
        'catalog.json',
        v => {
          v.sectors.rim.pvp = true;
        },
        'rim pvp',
      );
      mutation(
        'current cloud count field',
        'catalog.json',
        v => {
          v.sectors.crucible.cloudCount = 0;
        },
        'crucible cloudCount',
      );
      mutation(
        'current sector coverage',
        'catalog.json',
        v => {
          delete v.sectors.gravlab;
        },
        'Catalog sectors',
      );
      mutation(
        'PvE Rim gate',
        'catalog.json',
        v => {
          v.sectors.hub.gates.find(g => g.to === 'rim').red = true;
        },
        'hub gates',
      );
      mutation(
        'material fallback receipt',
        'material-defaults.json',
        v => {
          v.sectors.abyss.undefinedColorWarnings--;
        },
        'Diagnosed material defaults',
      );
      mutation(
        'material fallback color',
        'clouds.json',
        v => {
          v.crucible[0].puffs[0].color[0] = 0.9;
        },
        'crucible cloud18puffs',
      );
    }
    const extra = path.join(temporary, 'unreviewed.json');
    fs.writeFileSync(extra, '{}');
    assert.throws(() => verify(temporary, oracle), /Resource filenames/, 'Reject extra resource');
    count++;
    fs.unlinkSync(extra);
    const missing = path.join(temporary, 'gate.json'),
      saved = fs.readFileSync(missing);
    fs.unlinkSync(missing);
    assert.throws(() => verify(temporary, oracle), /Resource filenames/, 'Reject missing resource');
    count++;
    fs.writeFileSync(missing, saved);
    verify(temporary, oracle);
    count += sourceNegativeControls(temporary);
  } finally {
    fs.rmSync(temporary, { recursive: true, force: true });
    same(fingerprints(), before, 'Self-test must not change original resources');
  }
  console.log('PASS ' + count + ' disposable-copy negative controls; original resource hashes unchanged');
}

// Relocate this verifier and real inputs into a disposable source tree so the
// immutable receipts are tested against actual source/media drift as well as
// forged JSON headers. Dependencies still resolve to the real pinned packages.
function sourceNegativeControls(resources) {
  const copy = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-sector-source-negative-'));
  try {
    fs.mkdirSync(path.join(copy, 'native/tools'), { recursive: true });
    fs.mkdirSync(path.join(copy, 'public/media'), { recursive: true });
    const script = path.join(copy, 'native/tools/verify-sector-parity.cjs');
    fs.copyFileSync(__filename, script);
    for (const name of [...Object.keys(SOURCE_PINS), ...Object.keys(SKY_PINS).map(n => 'public/media/' + n)])
      fs.copyFileSync(path.join(ROOT, name), path.join(copy, name));
    const cases = [
      ['shared.js', 'Reviewed original source drift: shared.js'],
      ['public/_partA.js', 'Reviewed original source drift: public/_partA.js'],
      ['public/media/' + Object.keys(SKY_PINS)[0], 'Reviewed original sky drift:'],
    ];
    for (const [file, diagnostic] of cases) {
      const target = path.join(copy, file),
        original = fs.readFileSync(target),
        changed = Buffer.from(original);
      changed[changed.length - 1] ^= 1;
      fs.writeFileSync(target, changed);
      try {
        const env = {
          ...process.env,
          NODE_PATH: [path.join(ROOT, 'node_modules'), process.env.NODE_PATH].filter(Boolean).join(path.delimiter),
        };
        const child = spawnSync(
          process.execPath,
          [script, ...(currentMode ? ['--current'] : []), '--resources', resources],
          {
            env,
            encoding: 'utf8',
            timeout: 30000,
          },
        );
        assert.ifError(child.error);
        assert.equal(child.status, 1, 'Source negative must exit 1: ' + file);
        assert.ok(
          child.stderr.includes(diagnostic),
          'Source negative must reject the specific receipt: ' + file + '\n' + child.stderr,
        );
      } finally {
        fs.writeFileSync(target, original);
      }
    }
    return cases.length;
  } finally {
    fs.rmSync(copy, { recursive: true, force: true });
  }
}

function main(args) {
  let resources = DEFAULT_RESOURCES,
    controls = false;
  for (let i = 0; i < args.length; i++) {
    if (args[i] === '--current' && currentMode) continue;
    else if (args[i] === '--self-test' && !controls) controls = true;
    else if (args[i] === '--resources' && args[i + 1] && !args[i + 1].startsWith('--'))
      resources = path.resolve(args[++i]);
    else throw Error('Usage: node native/tools/verify-sector-parity.cjs [--current] [--resources DIR] [--self-test]');
  }
  const oracle = originalOracle(resources);
  if (currentMode) {
    const receipt = path.join(ROOT, 'native/fixtures/sector-art-historical-receipt.json');
    assert.equal(
      sha(fs.readFileSync(receipt)),
      '4830159984c89ebd606814b70830c80ce1dd31dcb32e098af22104259b780546',
      'Retained historical receipt',
    );
    for (const [name, pin] of Object.entries(JSON.parse(fs.readFileSync(receipt)).resources))
      assert.equal(
        sha(fs.readFileSync(path.join(ROOT, 'native/Unity/Assets/Resources/OriginalSectors', name))),
        pin,
        'Retained historical resource ' + name,
      );
  }
  verify(resources, oracle);
  console.log(
    'PASS independent executed-source sector parity: source/media provenance, 4 skies/fog/lights, complete gate cells/triangles/colors, cloud18puffs, seeded field/hulk counts/hashes/samples',
  );
  if (currentMode)
    console.log(
      'PASS 11 real destination gate loops (Rim PvE/cyan, Crucible PvP/red); ' +
        Object.values(oracle.materialDefaults).reduce((n, v) => n + v.undefinedColorWarnings, 0) +
        ' source material warnings diagnosed and matched to real Three default-white sprites',
    );
  if (controls) selfTest(resources, oracle);
}

if (require.main === module) {
  try {
    main(process.argv.slice(2));
  } catch (error) {
    console.error(error.stack || error);
    process.exitCode = 1;
  }
}
