#!/usr/bin/env node
'use strict';
// Offline executed-original-source reference. Default/--verify NEVER writes reference files.
// --generate is an explicit authoring action, not a validation step.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const { isDeepStrictEqual } = require('node:util');
// Parse the complete CLI before source execution, dependency loading or any write.
const args = process.argv.slice(2);
let mode = null,
  referencePath = null;
function usage() {
  throw Error('Use [--verify OR --current OR --generate] [--reference <path>]; default is read-only verification');
}
for (let i = 0; i < args.length; i++) {
  const arg = args[i];
  if (arg === '--verify' || arg === '--current' || arg === '--generate') {
    if (mode !== null) usage();
    mode = arg;
  } else if (arg === '--reference') {
    if (referencePath !== null || !args[i + 1] || args[i + 1].startsWith('--')) usage();
    referencePath = args[++i];
  } else usage();
}
const generating = mode === '--generate';
const current = mode === '--current';
const root = process.env.QUB3_SOURCE_ROOT || path.resolve(__dirname, '../..');
const output =
  referencePath === null
    ? path.join(__dirname, '../fixtures/sector-actor-reference.json')
    : path.resolve(referencePath);
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
// Independent receipts transcribed from the reviewed worker12 fixture, not loaded
// from it at runtime: changing source AND fixture metadata cannot bless drift.
const pins = {
  'shared.js': '0fd147a7c933166d288da229da20e8e6a5711a8fdfb0612052fcc338f4e416fd',
  'public/_partA.js': 'cc485f4a25172857217afe51dfe6128cb166851c00c098d5e9b97967c9223ece',
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'public/_world.js': '9dc4cd1e2d66a9564fa11d70556ee79421682156106d57433f912d878f9e9af5',
  'public/_garden.js': '67d46fc53d8b365f1a79bbfa28073297f98d6d20b14b4f6f8a7bf7bbcede9d74',
};
// Exact current receipts are independent of frozen fixture metadata. The partB
// receipt is the reviewed firstOuting sentence in bb4235e2 (also in 55643d10),
// not a wildcard for arbitrary browser changes. Current execution below proves
// the frozen geometry/classification/team/damage results plus behavioral mutants.
const currentPins = {
  'shared.js': 'f779c7cb406b4773a6249f18236194cf286914eb8918e3254ac8ff3f7e2a2f18',
  'public/_partA.js': '33adc9034151115ff6ada06e22c6cac1ce537d8e8b3b075127394386dc3dd030',
  'public/_partB.js': '5e3a8016efef0ffc92f69a08c73450951aed0c07f0aadf42f8b3b2337d965d2c',
  'public/_world.js': '6b5058af87050e5427bae6a28c143505e172b31b8a4ba5043ad12b14f98b3325',
  'public/_garden.js': '67d46fc53d8b365f1a79bbfa28073297f98d6d20b14b4f6f8a7bf7bbcede9d74',
};
for (const [file, hash] of Object.entries(current ? currentPins : pins))
  assert.equal(sha(fs.readFileSync(path.join(root, file))), hash, 'Reviewed source drift: ' + file);
const fixturePin = '946992798563a96bba901b9196bdce18a336fdae030d165135253a4096536d68';
if (!generating)
  assert.equal(
    sha(fs.readFileSync(output)),
    fixturePin,
    'Reviewed actor fixture drift; verification never updates fixture',
  );
// Real pinned Three is an offline development dependency, not a runtime oracle.
assert.equal(require(path.join(root, 'node_modules/three/package.json')).version, '0.187.0', 'Expected reviewed Three');
const T = require(path.join(root, 'node_modules/three'));
const S = require(path.join(root, 'shared.js'))(T);
T.ColorManagement.enabled = false;
const read = f => fs.readFileSync(path.join(root, f), 'utf8');
const a = read('public/_partA.js'),
  w = read('public/_world.js'),
  b = read('public/_partB.js');
function section(text, start, end) {
  const i = text.indexOf(start),
    j = text.indexOf(end, i);
  assert.ok(i >= 0 && j > i, 'Missing original source seam: ' + start);
  return text.slice(i, j);
}
// Same actual generator dependencies as export-original-art.cjs; no substitute geometry.
const program =
  `const T=THREE,S=QUB3;const {clamp,lerp,HULLS,PAINTS,WEAPONS,VOX}=S;
   const hsh=(x,y,z)=>((x*73856093)^(y*19349663)^(z*83492791))>>>0;
   const GLOW=new T.Texture();const hubResources=[],havenGroup=new T.Group();const VIS={active:false,features:{}};` +
  read('public/_garden.js') +
  '\n' +
  section(a, 'const FACES =', 'const MAT_CLOAK =') +
  section(a, 'function fine(fn, R)', '// meshes share cached geometry') +
  section(w, '// Living-world visuals.', 'function livingFrame(dt)') +
  ';this.api={shipGeo,buildCapital};';
function actorContext(code) {
  const ctx = vm.createContext({ THREE: T, QUB3: S, console });
  vm.runInContext(code, ctx, { timeout: 30000 });
  return ctx;
}
const ctx = actorContext(program);
const damageSource = section(b, '    const f = s.hp / s.st.hp,', '\n    if (stage !==');
const damage = vm.runInNewContext('(hp,hpMax)=>{const s={hp,st:{hp:hpMax}};' + damageSource + ';return stage;}');
const teamSource = section(b, 'const teamCol =', '\nfunction disposeMesh');
const team = vm.runInNewContext(
  '(actorTeam,viewerTeam)=>{const G={myTeam:viewerTeam},ALLYC="#3ee8d2",ENEMYC="#ff5a4c";' +
    teamSource +
    ';return teamCol({team:actorTeam});}',
);
// Pin the original addShip dispatch seam; geometry below executes its actual generators.
const dispatch = b.match(
  /s\.mesh = (s\.capital \? buildCapital\(s\.npcKind\) : buildShip\(s\.lo, teamCol\(s\), 0, s\.livery\));/,
);
assert.ok(dispatch, 'Original addShip dispatch changed');
// Geometry references use shipGeo directly, exactly as the existing art exporter does.
// buildShip also adds engine sprites, gear and livery; these are separately deferred/checked.
function meshReference(object) {
  object.updateMatrixWorld(true);
  const points = [],
    colors = [];
  object.traverse(o => {
    if (!o.isMesh) return;
    const g = o.geometry,
      p = g.attributes.position,
      c = g.attributes.color;
    const indices = g.index ? Array.from(g.index.array) : Array.from({ length: p.count }, (_, i) => i);
    for (let j = 0; j < indices.length; j += 3) [indices[j + 1], indices[j + 2]] = [indices[j + 2], indices[j + 1]];
    for (const i of indices) {
      const v = new T.Vector3(p.getX(i), p.getY(i), p.getZ(i)).applyMatrix4(o.matrixWorld);
      points.push([v.x, v.y, -v.z]);
      colors.push([c.getX(i), c.getY(i), c.getZ(i)]);
    }
  });
  const samples = [];
  const stride = Math.max(1, Math.floor(points.length / 96));
  for (let i = 0; i < points.length; i += stride) samples.push({ index: i, p: points[i], c: colors[i] });
  return {
    vertices: points.length,
    triangles: points.length / 3,
    min: [0, 1, 2].map(i => Math.min(...points.map(p => p[i]))),
    max: [0, 1, 2].map(i => Math.max(...points.map(p => p[i]))),
    samples,
  };
}
const models = [];
for (const npc of ['guardian', 'dreadnought']) models.push({ npc, ...meshReference(ctx.api.buildCapital(npc)) });
for (const hull of ['fighter', 'frigate', 'engineer', 'interceptor', 'lancer', 'recon'])
  for (const color of [team(0, 0), team(1, 0)]) {
    const lo = S.cleanLo({ hull });
    const sg = ctx.api.shipGeo(lo, color, 0),
      model = new T.Group();
    model.scale.setScalar(S.HULLS[hull].size);
    for (const g of [sg.body, sg.glow]) model.add(new T.Mesh(g));
    models.push({ npc: null, lo, stage: 0, teamColor: color, ...meshReference(model) });
  }
const classification = [null, '', 'guardian', 'dreadnought', 'civilian', 'hunter', 'pirate', 'Guardian', 'capital'].map(
  npc => {
    const s = S.newShip({ id: 1, name: 'reference', team: 1, lo: S.cleanLo({ hull: 'frigate' }), npcKind: npc });
    S.worldStats(s);
    return { npc, capital: !!s.capital };
  },
);
const stages = [100, 76, 75, 74, 51, 50, 49, 26, 25, 24, 0, -1].map(hp => ({ hp, hpMax: 100, stage: damage(hp, 100) }));
const sourceFiles = ['shared.js', 'public/_partA.js', 'public/_partB.js', 'public/_world.js', 'public/_garden.js'];
const reference = {
  sourceHashes: Object.fromEntries(
    sourceFiles.map(f => [f, crypto.createHash('sha256').update(read(f)).digest('hex')]),
  ),
  classification,
  stages,
  teams: [
    { actor: 0, viewer: 0, color: team(0, 0) },
    { actor: 1, viewer: 0, color: team(1, 0) },
    { actor: 7, viewer: 7, color: team(7, 7) },
  ],
  models,
};
if (current) {
  const frozen = JSON.parse(fs.readFileSync(output, 'utf8'));
  const payload = ({ sourceHashes, ...result }) => JSON.parse(JSON.stringify(result));
  assert.deepEqual(payload(reference), payload(frozen), 'Current actor execution differs from frozen results');
  // Each mutant re-executes the consumed current function with one deliberate
  // semantic error. Never change candidate source receipts or historical goldens.
  assert.ok(damageSource.includes('f < 0.25'), 'Damage negative-control seam');
  const badDamage = vm.runInNewContext(
    '(hp,hpMax)=>{const s={hp,st:{hp:hpMax}};' + damageSource.replace('f < 0.25', 'f <= 0.25') + ';return stage;}',
  );
  assert.notDeepEqual(
    frozen.stages.map(x => ({ ...x, stage: badDamage(x.hp, x.hpMax) })),
    frozen.stages,
    'Damage threshold negative control escaped',
  );
  assert.ok(teamSource.includes('s.team === G.myTeam'), 'Team negative-control seam');
  const badTeam = vm.runInNewContext(
    '(actorTeam,viewerTeam)=>{const G={myTeam:viewerTeam},ALLYC="#3ee8d2",ENEMYC="#ff5a4c";' +
      teamSource.replace('s.team === G.myTeam', 's.team !== G.myTeam') +
      ';return teamCol({team:actorTeam});}',
  );
  assert.notDeepEqual(
    frozen.teams.map(x => ({ ...x, color: badTeam(x.actor, x.viewer) })),
    frozen.teams,
    'Team color negative control escaped',
  );
  const classificationSeam = "s.npcKind === 'guardian' || s.npcKind === 'dreadnought'";
  assert.ok(S.worldStats.toString().includes(classificationSeam), 'Classification negative-control seam');
  const badStats = vm.runInNewContext('(' + S.worldStats.toString().replace(classificationSeam, '!!s.npcKind') + ')');
  const badClasses = frozen.classification.map(({ npc }) => {
    const ship = S.newShip({ id: 1, name: 'reference', team: 1, lo: S.cleanLo({ hull: 'frigate' }), npcKind: npc });
    badStats(ship);
    return { npc, capital: !!ship.capital };
  });
  assert.notDeepEqual(badClasses, frozen.classification, 'Capital classification negative control escaped');
  const capitalSeam = 'function buildCapital(kind) {';
  assert.ok(program.includes(capitalSeam), 'Geometry negative-control seam');
  const badCtx = actorContext(program.replace(capitalSeam, capitalSeam + 'kind = "guardian";'));
  const dreadnought = frozen.models.find(x => x.npc === 'dreadnought');
  assert.ok(dreadnought, 'Frozen capital geometry input');
  assert.notDeepEqual(
    { npc: 'dreadnought', ...meshReference(badCtx.api.buildCapital('dreadnought')) },
    dreadnought,
    'Capital geometry negative control escaped',
  );
  console.log(
    `PASS current-source actor execution: ${classification.length} classifications, ${stages.length} damage thresholds, ${models.length} frozen mesh references; 4 behavioral negative controls; historical fixture ${fixturePin} unchanged; no files written`,
  );
} else {
  const bytes = Buffer.from(JSON.stringify(reference, null, 2) + '\n');
  assert.equal(sha(bytes), fixturePin, 'Generated actor reference differs from reviewed bytes; do not rebaseline');
  if (generating) {
    fs.writeFileSync(output, bytes);
    console.log('AUTHORED original-source actor reference (not verification)');
  } else {
    assert.ok(
      isDeepStrictEqual(JSON.parse(fs.readFileSync(output)), JSON.parse(JSON.stringify(reference))),
      'Actor reference/source drift; do not refresh during verification',
    );
    console.log(
      `PASS executed original source: ${classification.length} classifications, ${stages.length} strict damage thresholds, ${models.length} real mesh references; no files written`,
    );
  }
}
