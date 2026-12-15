const fs = require('fs'),
  path = require('path'),
  vm = require('vm');
const root = path.resolve(__dirname, '../..');
const T = require(root + '/node_modules/three'),
  S = require(root + '/shared.js')(T);
T.ColorManagement.enabled = false;
const read = f => fs.readFileSync(root + '/public/' + f, 'utf8');
const a = read('_partA.js'),
  w = read('_world.js'),
  whale = read('_whale.js');
function section(text, start, end) {
  const i = text.indexOf(start),
    j = text.indexOf(end, i);
  if (i < 0 || j < 0) throw Error(start);
  return text.slice(i, j);
}
const ctx = vm.createContext({ THREE: T, QUB3: S, console });
const script =
  `const T=THREE,S=QUB3;const {clamp,lerp,HULLS,PAINTS,WEAPONS,VOX}=S; const hsh=(x,y,z)=>((x*73856093)^(y*19349663)^(z*83492791))>>>0; const GLOW=new T.Texture(); const hubResources=[],havenGroup=new T.Group(); const VIS={active:false,features:{}};` +
  read('_garden.js') +
  '\n' +
  section(a, 'const FACES =', 'const MAT_CLOAK =') +
  section(a, 'function fine(fn, R)', '// meshes share cached geometry') +
  section(w, '// Living-world visuals.', 'function livingFrame(dt)') +
  section(whale, 'const whaleProfile =', 'function whalePortalTexture()') +
  `;this.api={S,shipGeo,buildCapital,whaleModel,buildLivingHub,havenGroup,shipVox,cutOrder,GARDEN_DATA,hubMotion};`;
vm.runInContext(script, ctx);
const api = ctx.api;
api.buildLivingHub();
console.log('hub', api.havenGroup.children.length);
const out = root + '/native/Unity/Assets/Resources/OriginalArt';
fs.mkdirSync(out, { recursive: true });
const manifest = { models: {}, source: '2b67c77', panoramas: {}, counts: {} };
function save(name, object) {
  object.updateMatrixWorld(true);
  const chunks = [],
    materials = [],
    geometries = [],
    instances = [],
    gm = new Map(),
    mm = new Map();
  let triangles = 0;
  const u = n => {
      const b = Buffer.alloc(4);
      b.writeUInt32LE(n);
      chunks.push(b);
    },
    f = n => {
      const b = Buffer.alloc(4);
      b.writeFloatLE(n);
      chunks.push(b);
    },
    str = s => {
      const b = Buffer.from(s);
      u(b.length);
      chunks.push(b);
    },
    floats = a => {
      u(a.length);
      const b = Buffer.alloc(a.length * 4);
      a.forEach((n, i) => b.writeFloatLE(n, i * 4));
      chunks.push(b);
    };
  function mesh(o, matrix) {
    if (Array.isArray(o.material)) throw Error('Multi-material mesh ' + name);
    const g = o.geometry,
      m = o.material;
    if (!gm.has(g)) {
      gm.set(g, geometries.length);
      geometries.push(g);
    }
    if (!mm.has(m)) {
      mm.set(m, materials.length);
      materials.push(m);
    }
    instances.push({ geometry: gm.get(g), material: mm.get(m), matrix, name: o.name || '' });
    triangles += (g.index ? g.index.count : g.attributes.position.count) / 3;
  }
  object.traverse(o => {
    if (!o.isMesh || !o.visible) return;
    if (o.isInstancedMesh) {
      const mat = new T.Matrix4();
      for (let i = 0; i < o.count; i++) {
        o.getMatrixAt(i, mat);
        mesh(o, new T.Matrix4().multiplyMatrices(o.matrixWorld, mat).elements.slice());
      }
    } else mesh(o, o.matrixWorld.elements.slice());
  });
  str('QUB3-ART-2');
  u(materials.length);
  for (const m of materials) {
    str(m.name || '');
    floats([m.color?.r ?? 1, m.color?.g ?? 1, m.color?.b ?? 1, m.opacity ?? 1]);
    u(m.isMeshBasicMaterial ? 1 : m.isMeshStandardMaterial ? 2 : 0);
    u(m.vertexColors ? 1 : 0);
    floats([m.metalness || 0, m.roughness ?? 0.7, m.emissive?.r || 0, m.emissive?.g || 0, m.emissive?.b || 0]);
    u(m.side === T.DoubleSide ? 1 : 0);
  }
  u(geometries.length);
  for (const g of geometries) {
    floats(Array.from(g.attributes.position.array));
    floats(g.attributes.normal ? Array.from(g.attributes.normal.array) : []);
    floats(g.attributes.color ? Array.from(g.attributes.color.array) : []);
    u(g.index?.count || 0);
    if (g.index) for (const n of g.index.array) u(n);
  }
  u(instances.length);
  for (const i of instances) {
    str(i.name);
    u(i.geometry);
    u(i.material);
    floats(i.matrix);
  }
  const b = Buffer.concat(chunks);
  fs.writeFileSync(out + '/' + name + '.bytes', b);
  manifest.models[name] = { bytes: b.length, triangles, instances: instances.length, geometries: geometries.length };
  console.log(name, b.length, triangles);
}
// Preserve moving subgraphs rather than freezing their world transforms into the static Hub.
const motion = api.hubMotion.map((m, i) => ({
  name: 'hub-motion-' + i,
  parent: api.hubMotion.findIndex(n => n.o === m.o.parent),
  speed: m.speed || 0,
  lift: m.lift ?? null,
  angle: m.o.userData.angle || 0,
}));
for (let i = api.hubMotion.length - 1; i >= 0; i--) {
  const m = api.hubMotion[i];
  save('hub-motion-' + i, m.o);
  m.o.removeFromParent();
}
save('hub', api.havenGroup);
manifest.hubMotion = motion;
for (const kind of ['guardian', 'dreadnought']) save(kind, api.buildCapital(kind));
save('whale', api.whaleModel().body); // Keep the existing flat source export byte-identical.
// Export the same original model a second time, preserving pivot-local meshes for
// the native articulated view. The original flat whale and all other art stay intact.
const articulated = api.whaleModel(),
  moving = {
    jaw: articulated.jaw,
    tail: articulated.tail,
    leftFin: articulated.leftFin,
    rightFin: articulated.rightFin,
  };
manifest.whale = { parts: {}, glints: [] };
for (const glint of articulated.body.children.filter(o => o.isSprite))
  manifest.whale.glints.push({
    p: glint.position.toArray(),
    size: glint.scale.x,
    color: '#' + glint.material.color.getHexString(),
  });
for (const [part, object] of Object.entries(moving)) {
  manifest.whale.parts[part] = { pivot: object.position.toArray(), scale: object.scale.toArray() };
  object.removeFromParent();
  object.position.set(0, 0, 0); // Mesh vertices remain in original pivot-local coordinates.
  save('whale-' + part, object);
}
save('whale-trunk', articulated.body); // Includes the source socket, iris and pupil meshes.
// Execute the original seeded Sprite placement; never approximate a cloud by
// inventing placements in the native client. The 17 source puffs share three tints.
vm.runInContext(
  `{const cloud=new T.Group();${section(whale, '  const mists =', '  scene.add(root);')}
this.whalePuffs=cloud.children.map(p=>({p:p.position.toArray(),size:p.scale.x,color:'#'+p.material.color.getHexString()}));}`,
  ctx,
);
manifest.whale.puffs = ctx.whalePuffs;

vm.runInContext('this.materials={body:MAT_BODY,glow:MAT_GLOW};', ctx);
for (const hull of Object.keys(S.HULLS)) {
  const lo = S.cleanLo({ hull });
  for (const skin of hull === 'fighter' ? ['', ...Object.keys(api.GARDEN_DATA)] : ['']) {
    lo.skin = skin;
    const sg = api.shipGeo(lo, '#3ee8d2', 0),
      model = new T.Group();
    model.scale.setScalar(S.HULLS[hull].size);
    model.add(new T.Mesh(sg.body, ctx.materials.body), new T.Mesh(sg.glow, ctx.materials.glow));
    save(hull + (skin ? '--' + skin : ''), model);
  }
}
for (const [sector, file] of Object.entries({
  hub: 'qub3-skybox-4-b9d05f58.jpg',
  haven: 'qub3-skybox-1-starless-d0aab598.jpg',
  drift: 'qub3-skybox-3-unsmooth-315aa31f.jpg',
  rim: 'qub3-skybox-5-starless-5722bc71.jpg',
})) {
  fs.copyFileSync(root + '/public/media/' + file, out + '/' + sector + '-sky.jpg');
  manifest.panoramas[sector] = file;
}
fs.writeFileSync(out + '/manifest.json', JSON.stringify(manifest, null, 2));

fs.copyFileSync(root + '/public/media/qub3-starbox-v1.png', out + '/stars.png');
const catalog = {
  voxelSize: S.VOX,
  hulls: S.HULLS,
  paints: S.PAINTS,
  engines: S.ENGINES,
  finishes: S.FINISHES,
  weapons: S.WEAPONS,
  ships: {},
  garden: api.GARDEN_DATA,
};
for (const h of Object.keys(S.HULLS)) catalog.ships[h] = { vox: api.shipVox(h), cuts: api.cutOrder(h) };
fs.writeFileSync(out + '/catalog.json', JSON.stringify(catalog));
const crypto = require('node:crypto');
manifest.sourceHashes = {};
for (const file of ['shared.js', 'public/_partA.js', 'public/_world.js', 'public/_garden.js', 'public/_whale.js'])
  manifest.sourceHashes[file] = crypto
    .createHash('sha256')
    .update(fs.readFileSync(root + '/' + file))
    .digest('hex');
for (const [name, entry] of Object.entries(manifest.models))
  entry.sha256 = crypto
    .createHash('sha256')
    .update(fs.readFileSync(out + '/' + name + '.bytes'))
    .digest('hex');
fs.writeFileSync(out + '/manifest.json', JSON.stringify(manifest, null, 2));

// Draw-order samples from the ORIGINAL shipGeo, not the C# port. Full default meshes are checked separately.
const references = [];
function reference(lo, stage) {
  const sg = api.shipGeo(lo, '#3ee8d2', stage),
    samples = [];
  let count = 0;
  for (const g of [sg.body, sg.glow]) {
    if (!g) continue;
    const pos = g.attributes.position.array,
      col = g.attributes.color.array;
    const indices = g.index ? Array.from(g.index.array) : Array.from({ length: pos.length / 3 }, (_, i) => i);
    // Unity reverses each triangle on handedness conversion.
    for (let i = 0; i < indices.length; i += 3) {
      const swap = indices[i + 1];
      indices[i + 1] = indices[i + 2];
      indices[i + 2] = swap;
    }
    const step = Math.max(1, Math.floor(indices.length / 64));
    for (let j = 0; j < indices.length; j += step) {
      const i = indices[j];
      samples.push({
        index: count + j,
        p: [
          pos[i * 3] * S.HULLS[lo.hull].size,
          pos[i * 3 + 1] * S.HULLS[lo.hull].size,
          -pos[i * 3 + 2] * S.HULLS[lo.hull].size,
        ],
        c: [col[i * 3], col[i * 3 + 1], col[i * 3 + 2]],
      });
    }
    count += indices.length;
  }
  references.push({ lo: { ...lo }, stage, vertices: count, samples });
}
for (const hull of Object.keys(S.HULLS)) for (let stage = 0; stage < 4; stage++) reference(S.cleanLo({ hull }), stage);
for (const hull of Object.keys(S.HULLS))
  for (const skin of Object.keys(api.GARDEN_DATA)) reference({ ...S.cleanLo({ hull }), skin }, 0);
for (let paint = 0; paint < S.PAINTS.length; paint++)
  reference(S.cleanLo({ hull: 'fighter', paint, trim: (paint + 17) % S.PAINTS.length }), 0);
for (let eng = 0; eng < S.ENGINES.length; eng++) reference(S.cleanLo({ eng }), 0);
for (const wep of Object.keys(S.WEAPONS)) reference(S.cleanLo({ wep }), 0);
fs.writeFileSync(
  root + '/native/Unity/Assets/QUB3/Editor/VisualReference.json',
  JSON.stringify({ sourceHashes: manifest.sourceHashes, cases: references }),
);
