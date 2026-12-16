// Offline-only conversion of reviewed browser landing-gear geometry and materials.
// No JavaScript engine or source evaluation is shipped in the native player.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..'),
  T = require('three'),
  S = require('../../shared.js')(T),
  read = f => fs.readFileSync(path.join(root, f), 'utf8');
const current = process.argv.includes('--current');
if (current) {
  assert.ok(process.argv.includes('--verify'), 'current landing-gear verification cannot overwrite historical exports');
  require('./art-current-proof.cjs').admit(root);
}
T.ColorManagement.enabled = false;
function section(text, a, b) {
  const start = text.indexOf(a),
    end = text.indexOf(b, start);
  assert.ok(start >= 0 && end > start, 'source extraction changed: ' + a);
  return text.slice(start, end);
}
const a = read('public/_partA.js'),
  w = read('public/_world.js');
const ctx = vm.createContext({ THREE: T, QUB3: S });
vm.runInContext(
  `const T=THREE,S=QUB3; const {clamp,lerp,HULLS,PAINTS,WEAPONS,VOX}=S; const hsh=(x,y,z)=>((x*73856093)^(y*19349663)^(z*83492791))>>>0;` +
    read('public/_garden.js') +
    '\n' +
    section(a, 'const FACES =', 'const MAT_CLOAK =') +
    section(a, 'function fine(fn, R)', '// meshes share cached geometry') +
    section(w, '// Living-world visuals.', 'function renderGardenOptions()') +
    section(w, 'const GEAR_MAT =', 'function buildCapital(kind)') +
    ';this.api={shipGeo,addLandingGear,landingGearMaterials,GARDEN_DATA};',
  ctx,
);
const api = ctx.api,
  data = { sourceHashes: {}, cases: {}, materials: {} };
for (const file of ['shared.js', 'public/_partA.js', 'public/_world.js', 'public/_garden.js'])
  data.sourceHashes[file] = crypto.createHash('sha256').update(read(file)).digest('hex');
for (const hull of Object.keys(S.HULLS))
  for (const skin of ['', ...Object.keys(api.GARDEN_DATA)])
    for (let stage = 0; stage < 4; stage++) {
      const lo = { ...S.cleanLo({ hull }), skin },
        geo = api.shipGeo(lo, '#3ee8d2', stage);
      const group = new T.Group();
      group.add(new T.Mesh(geo.body));
      api.addLandingGear(group, lo);
      data.cases[hull + '/' + skin + '/' + stage] = {
        landingHeight: S.landingHeight(lo),
        pieces: group.userData.gear.children.map(m => ({ p: m.position.toArray(), scale: m.scale.toArray() })),
      };
    }
for (let paint = -1; paint < S.PAINTS.length; paint++)
  data.materials[paint] = api
    .landingGearMaterials(paint)
    .map(m => ({ color: m.color.toArray(), metalness: m.metalness, roughness: m.roughness }));
const dest = path.join(root, 'native/Unity/Assets/Resources/OriginalArt/landing-gear.json');
const text = JSON.stringify(data);
if (process.argv.includes('--verify')) {
  if (current) {
    const retained = JSON.parse(read(path.relative(root, dest)));
    assert.deepEqual(
      JSON.parse(JSON.stringify(data.cases)),
      retained.cases,
      'current gear geometry differs from immutable export',
    );
    assert.deepEqual(
      JSON.parse(JSON.stringify(data.materials)),
      retained.materials,
      'current gear materials differ from immutable export',
    );
  } else assert.equal(read(path.relative(root, dest)), text, 'landing gear source/data drift; review before re-export');
  console.log(
    'PASS original browser gear geometry: ' +
      Object.keys(data.cases).length +
      ' hull/skin/damage cases and ' +
      Object.keys(data.materials).length +
      ' paints',
  );
} else {
  fs.writeFileSync(dest, text);
  console.log('Exported original browser landing gear: ' + Object.keys(data.cases).length + ' cases');
}
