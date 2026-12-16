#!/usr/bin/env node
'use strict';
// Deliberate offline export of the reviewed browser generators. Default mode never writes.
// This receipt pins source and media separately from generated fixtures: --export cannot bless drift.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../..');
const currentMode = process.argv.includes('--current');
const output = path.join(root, 'native/Unity/Assets/Resources', currentMode ? 'CurrentSectorsV325' : 'OriginalSectors');
const historicalPins = Object.freeze({
  'shared.js': '0fd147a7c933166d288da229da20e8e6a5711a8fdfb0612052fcc338f4e416fd',
  'public/_partA.js': 'e94fe8a350be3ab041044852af38ee84f3281b5a852ca736148e5600891e7290',
  'public/media/qub3-skybox-1-starless-d0aab598.jpg':
    '642c8e69b3da84c890c8c9112eae6f8c3e7e3c737aedc2f01e72fffb97f56fb4',
  'public/media/qub3-skybox-3-unsmooth-315aa31f.jpg':
    'd2532edb7d2ffd0019ac0cbe639bc142ad7d2af520507f84bb9696ec345f33f7',
  'public/media/qub3-skybox-4-b9d05f58.jpg': '6e8099b127ddc34ce76bbadaa3d78d43daeefc4b75e35097afccf0869c069e3f',
  'public/media/qub3-skybox-5-starless-5722bc71.jpg':
    '39697fceb76ae49de02e3ef675710dcc15d56377bfec2e788456d6bd47d1ed2d',
});
// Separately versioned current source receipt. verify-sector-parity.cjs audits
// real Three/AST semantics independently; this exporter cannot bless drift.
// Retained original resources and all historical/media pins remain immutable.
const currentPins = Object.freeze({
  ...historicalPins,
  'shared.js': 'f779c7cb406b4773a6249f18236194cf286914eb8918e3254ac8ff3f7e2a2f18',
  'public/_partA.js': '33adc9034151115ff6ada06e22c6cac1ce537d8e8b3b075127394386dc3dd030',
});
let pins;
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
function requirePinned() {
  pins = [historicalPins, currentPins].find(receipt =>
    Object.entries(receipt).every(
      ([file, hash]) => fs.existsSync(path.join(root, file)) && sha(fs.readFileSync(path.join(root, file))) === hash,
    ),
  );
  if (!pins) throw Error('Reviewed source/media changed or missing; no complete historical/current receipt');
}
function section(text, start, end) {
  const i = text.indexOf(start),
    j = text.indexOf(end, i + start.length);
  if (i < 0 || j < 0) throw Error('Source segment missing: ' + start + ' ... ' + end);
  return text.slice(i, j);
}
function json(o, compact = false) {
  return Buffer.from(JSON.stringify(o, null, compact ? 0 : 2) + '\n');
}
function vec(v) {
  return [v.x, v.y, v.z];
}
function sampled(body, cell, indices) {
  return indices.map(i => ({ index: i, voxel: Array.from(body.vox.subarray(i * 4, i * 4 + 4)), color: cell(body, i) }));
}
function retainHistorical() {
  const file = path.join(root, 'native/fixtures/sector-art-historical-receipt.json');
  if (sha(fs.readFileSync(file)) !== '4830159984c89ebd606814b70830c80ce1dd31dcb32e098af22104259b780546')
    throw Error('Retained historical sector receipt drift');
  for (const [name, hash] of Object.entries(JSON.parse(fs.readFileSync(file)).resources))
    if (sha(fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/OriginalSectors', name))) !== hash)
      throw Error('Retained historical sector resource drift: ' + name);
}
function generate() {
  const T = require(path.join(root, 'node_modules/three'));
  T.ColorManagement.enabled = false;
  const S = require(path.join(root, 'shared.js'))(T);
  const source = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
  const hsh = section(source, 'const hsh =', '\n');
  const defaults = {};
  let buildingSector;
  // Three deliberately leaves SpriteMaterial.color at white for undefined input.
  // Normalize *only* that diagnosed case, record each use, and prove the library
  // default. The independent verifier executes the original warning-producing path.
  const BrowserT = {
    ...T,
    SpriteMaterial: class extends T.SpriteMaterial {
      constructor(parameters) {
        const missing = parameters.color === undefined;
        const normalized = { ...parameters };
        if (missing) delete normalized.color;
        super(normalized);
        if (missing) {
          if (!buildingSector || this.color.r !== 1 || this.color.g !== 1 || this.color.b !== 1)
            throw Error('Unexpected material default');
          defaults[buildingSector].undefinedColorWarnings++;
        }
      }
    },
  };
  const ctx = vm.createContext({
    T: currentMode ? BrowserT : T,
    S,
    scene: {
      fog: {
        color: {
          setHex(n) {
            this.hex = n;
          },
        },
      },
      add() {},
    },
    sun: {
      color: {
        setHex(n) {
          this.hex = n;
        },
      },
    },
    G: {},
    GLOW: new T.Texture(),
  });
  const execute = code => vm.runInContext(code, ctx, { timeout: 30000 });
  execute(
    section(source, 'const PANORAMAS =', 'let requestedPanorama =') +
      'this.PANORAMAS = PANORAMAS; this.selectPanorama = file => this.selectedPanorama = file;',
  );
  // Run the original sectorLook with a stubbed panorama selection; preserve the source light-scale factor.
  execute(
    section(source, 'function sectorLook(name)', 'const FACES =') +
      section(source, 'const LIGHT_SCALE =', '\n') +
      '\nthis.look = name => { sectorLook(name); return {fog:scene.fog.color.hex, sun:sun.color.hex, sunIntensity:sun.intensity / LIGHT_SCALE, panoramaFile:this.selectedPanorama}; };',
  );
  execute(
    hsh +
      '\n' +
      section(source, 'const FACES =', 'function geoOf(parts)') +
      '\nthis.gateMesh = (list, occupied) => voxGeo(list, 1.5, occupied);',
  );
  const out = new Map();
  const catalog = {
    format: currentMode ? 'QUB3-current-sectors-v325' : 'QUB3-original-sectors-1',
    sourceSha256: pins,
    voxelMeters: S.AST_V,
    coarseVoxelMeters: S.AST_C,
    gateTriggerMeters: S.GATE_R,
    gateGeometry: 'gate',
    clouds: 'clouds',
    references: 'references',
    sectors: {},
  };
  if (catalog.voxelMeters !== 1.5 || catalog.coarseVoxelMeters !== 3 || catalog.gateTriggerMeters !== 42)
    throw Error('Unexpected shared constants');
  const hex = n => n.toString(16).padStart(6, '0');
  for (const [name, cfg] of Object.entries(S.SECTORS)) {
    const look = ctx.look(name);
    if (!pins['public/media/' + look.panoramaFile]) throw Error('Unexpected panorama ' + name);
    catalog.sectors[name] = {
      name: cfg.name,
      ...(currentMode ? { pvp: !!cfg.pvp, cloudCount: null } : {}),
      seed: cfg.seed,
      fieldCount: cfg.n,
      hulkCount: cfg.hulks,
      fog: hex(look.fog),
      sun: hex(look.sun),
      sunIntensity: look.sunIntensity,
      panoramaFile: look.panoramaFile,
      panoramaResource: look.panoramaFile.replace(/\.jpg$/, ''),
      gasColor: null, // filled directly from browser GAS_MATS below
      gates: cfg.gates.map(g => ({ to: g.to, position: g.p, red: !!S.SECTORS[g.to].pvp })),
    };
    out.set(look.panoramaFile, fs.readFileSync(path.join(root, 'public/media', look.panoramaFile)));
  }
  // Evaluate the exact original gate body/glow voxel generator (no proxy torus or 42m ring).
  const gateCode = section(source, '    const red = S.SECTORS[gt.to].pvp,', '    const gate = new T.Group();');
  const gates = {},
    gateReferences = {};
  for (const [label, to] of [
    ['normal', 'haven'],
    ['red', currentMode ? 'crucible' : 'rim'],
  ]) {
    ctx.gt = { to };
    const cells = execute('{ ' + gateCode + ' this.generatedGate = {body:gb,glow:gg,occupied:gs.size}; }');
    void cells;
    const gate = ctx.generatedGate;
    if (!gate.body.length || !gate.glow.length || gate.occupied !== gate.body.length + gate.glow.length)
      throw Error('Gate generator lost or duplicated occupied cells');
    gates[label] = { body: gate.body, glow: gate.glow, occupied: gate.occupied };
    const occupied = new Set([...gate.body, ...gate.glow].map(v => v.slice(0, 3).join(',')));
    const body = ctx.gateMesh(gate.body, occupied),
      glow = ctx.gateMesh(gate.glow, occupied);
    gateReferences[label] = {
      cells: gate.occupied,
      bodyCells: gate.body.length,
      glowCells: gate.glow.length,
      bodyVertices: body.P.length / 3,
      glowVertices: glow.P.length / 3,
      bodyFirstPositions: Array.from(body.P.slice(0, 18)),
      glowFirstPositions: Array.from(glow.P.slice(0, 18)),
      bodyFirstColors: Array.from(body.C.slice(0, 18)),
      glowFirstColors: Array.from(glow.C.slice(0, 18)),
    };
  }
  out.set(
    'gate.json',
    json(
      { voxelMeters: 1.5, plane: 'XY', tubeGridUnits: 3.2, radiusGridUnits: 26, exposedFaces: true, variants: gates },
      true,
    ),
  );
  // Execute original source RNG, source cloud center generator, and actual Sprite puff layout.
  execute(
    section(source, 'const GAS_MATS =', 'function dropGasClouds()') +
      'let gasGroup = null;\n' +
      section(source, 'function buildGasClouds(name)', 'function sectorData(name)') +
      '\nthis.buildGasClouds = buildGasClouds; this.getGasGroup = () => gasGroup; this.gasColors = GAS_MATS;',
  );
  const clouds = {};
  for (const name of Object.keys(S.SECTORS)) {
    buildingSector = name;
    defaults[name] = { undefinedColorWarnings: 0, effectiveColor: null };
    ctx.buildGasClouds(name);
    const groups = ctx.G.clouds;
    if (currentMode) catalog.sectors[name].cloudCount = groups.length;
    const sprites = ctx.getGasGroup().children;
    if (sprites.length !== groups.length * 18) throw Error('Gas puff count mismatch ' + name);
    if (sprites.length) {
      defaults[name].effectiveColor = sprites[0].material.color.getHexString();
      if (currentMode) catalog.sectors[name].gasColor = defaults[name].effectiveColor;
    }
    clouds[name] = groups.map((c, i) => ({
      id: c.id,
      center: vec(c.c),
      radius: c.r,
      puffs: sprites.slice(i * 18, (i + 1) * 18).map(p => ({
        position: vec(p.position),
        diameter: p.scale.x,
        color: [p.material.color.r, p.material.color.g, p.material.color.b],
        opacity: p.material.opacity,
      })),
    }));
  }
  out.set('clouds.json', json(clouds, true));
  if (!currentMode)
    for (const name of ['haven', 'drift', 'rim']) catalog.sectors[name].gasColor = hex(ctx.gasColors[name]);
  if (currentMode)
    out.set(
      'material-defaults.json',
      json({
        format: 'QUB3-current-material-defaults-v325',
        behavior: 'Three SpriteMaterial ignores undefined color and retains default white; no invented sector color',
        sectors: defaults,
      }),
    );
  // Independent, source-executed field/hulk references. Do not bake full voxel meshes: live world wire carries cells.
  execute(
    section(source, 'const ORE_GLOW =', '// Near rocks draw fine meshes') +
      section(source, 'function rockCell(a, vi)', 'function astCoarse(a)') +
      section(source, 'const HULK_COL =', 'function hulkBuild(h, parent)') +
      '\nthis.rockCell = rockCell; this.HULK_COL = HULK_COL; this.AST_COL = AST_COL; this.ORE_GLOW = ORE_GLOW;',
  );
  // The derelict cell-color loop is evaluated verbatim, including source hsh tint and type-dependent glow.
  const hulkLoop = section(
    source,
    '  const cells = [];\n  for (let i = 0; i < h.n; i++) {\n    const x = h.vox',
    '  const g = addQuads(new T.Group(), quads(cells, S.AST_V',
  );
  execute('this.hulkColors = h => { ' + hulkLoop + 'return cells; };');
  const references = {
    sourceSha256: { 'shared.js': pins['shared.js'], 'public/_partA.js': pins['public/_partA.js'] },
    asteroidBaseColors: ctx.AST_COL,
    oreGlow: ctx.ORE_GLOW,
    gates: gateReferences,
    derelictBaseColors: ctx.HULK_COL,
    fineVoxelMeters: S.AST_V,
    coarseVoxelMeters: S.AST_C,
    coarseOriginOffsetMeters: S.AST_V / 2,
    faceRules:
      'quads(cells, s, bodySolid(a, gone), o): emit only exposed neighbor faces; four shared vertices, six indices per face',
    ambientOcclusion:
      'none in original sector rock/hulk quads; Lambert body normals and Basic glow, no occlusion multiplier',
    fineRockNoise: '0.78 + (hsh(x,y,z)%9)*0.05',
    coarseVisibleMinCells: 3,
    coarseGlowMinCells: 4,
    derelictNoise: '0.85 + (hsh(x,y,z)%7)*0.03; lit types 2 and 4 use multiplier 1',
    field: {},
  };
  for (const [name, cfg] of Object.entries(S.SECTORS)) {
    const field = S.genField(cfg.seed, cfg);
    const hulks = S.genHulks(cfg.seed, cfg, field);
    if (field.length !== cfg.n || hulks.length !== cfg.hulks) throw Error('Unexpected generated counts ' + name);
    const brief = (a, colors) => {
      const indices = [...new Set([0, Math.floor(a.n / 2), a.n - 1])];
      return {
        id: a.id,
        center: vec(a.c),
        radius: a.r,
        voxelCount: a.n,
        voxelSha256: sha(Buffer.from(a.vox.buffer, a.vox.byteOffset, a.vox.byteLength)),
        samples: sampled(a, colors, indices),
      };
    };
    references.field[name] = {
      count: field.length,
      hulkCount: hulks.length,
      asteroids: [field[0], field[Math.floor(field.length / 2)], field[field.length - 1]]
        .filter(Boolean)
        .map(a => ({ ...brief(a, ctx.rockCell), tint: a.tint, shape: a.shape })),
      derelicts: hulks.map(h => {
        const cells = ctx.hulkColors(h);
        return { ...brief(h, (_h, i) => cells[i]), swap: h.swap, lengthGridUnits: h.L };
      }),
    };
  }
  out.set('references.json', json(references));
  out.set('catalog.json', json(catalog));
  return out;
}
function main() {
  const arg = process.argv.slice(2).filter(a => a !== '--current');
  if (arg.length > 1 || (arg.length && arg[0] !== '--verify' && arg[0] !== '--export'))
    throw Error('Usage: node native/tools/export-sector-art.cjs [--current] [--verify|--export]');
  requirePinned();
  if (currentMode) retainHistorical();
  if (arg[0] === '--export' && pins === currentPins && !currentMode)
    throw Error(
      'Retained OriginalSectors cannot be refreshed; use --current to export versioned CurrentSectorsV325 resources',
    );
  const files = generate();
  if (arg[0] === '--export') {
    fs.mkdirSync(output, { recursive: true });
    for (const [name, data] of files) fs.writeFileSync(path.join(output, name), data);
    console.log(
      'Exported ' +
        (currentMode ? 'current v325' : 'historical') +
        ' sector data and pinned panorama bytes (' +
        files.size +
        ' resources).',
    );
  } else {
    for (const [name, expected] of files) {
      const file = path.join(output, name);
      if (!fs.existsSync(file) || !fs.readFileSync(file).equals(expected))
        throw Error('Missing/changed exported resource: ' + name + '. --verify never regenerates goldens');
    }
    for (const name of fs.readdirSync(output))
      if (!files.has(name) && !name.endsWith('.meta')) throw Error('Unreviewed sector resource: ' + name);
    console.log(
      'PASS reviewed source/media and ' +
        files.size +
        (currentMode ? ' current v325' : ' historical') +
        ' sector resources',
    );
  }
}
try {
  main();
} catch (error) {
  console.error(error.stack || error);
  process.exitCode = 1;
}
