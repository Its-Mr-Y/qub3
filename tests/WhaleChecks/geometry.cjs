'use strict';
// Run the original unmodified voxel builders; compare their actual mesh topology,
// pivot-local vertices, material groups, seed-derived mist, and old flat asset.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '../..');
const dir = path.join(root, 'native/Unity/Assets/Resources/OriginalArt');
const manifest = JSON.parse(fs.readFileSync(path.join(dir, 'manifest.json'), 'utf8'));
const T = require('three');
const S = require(path.join(root, 'shared.js'))(T);
T.ColorManagement.enabled = false;
const read = file => fs.readFileSync(path.join(root, 'public', file), 'utf8');
const section = (s, from, to) => {
  const i = s.indexOf(from),
    j = s.indexOf(to, i + from.length);
  assert.ok(i >= 0 && j > i && s.indexOf(from, i + 1) < 0, 'unique original source ' + from);
  return s.slice(i, j);
};
const a = read('_partA.js'),
  w = read('_world.js'),
  whale = read('_whale.js');
const context = vm.createContext({ THREE: T, QUB3: S });
vm.runInContext(
  `const T=THREE,S=QUB3;const {clamp,lerp,HULLS,PAINTS,WEAPONS,VOX}=S;const hsh=(x,y,z)=>((x*73856093)^(y*19349663)^(z*83492791))>>>0;const GLOW=new T.Texture();const hubResources=[],havenGroup=new T.Group();const VIS={active:false,features:{}};` +
    read('_garden.js') +
    '\n' +
    section(a, 'const FACES =', 'const MAT_CLOAK =') +
    section(a, 'function fine(fn, R)', '// meshes share cached geometry') +
    section(w, '// Living-world visuals.', 'function livingFrame(dt)') +
    section(whale, 'const whaleProfile =', 'function whalePortalTexture()') +
    ';this.whaleModel=whaleModel;',
  context,
);
const model = context.whaleModel();
let checks = 0;
const ok = (v, label) => {
  assert.ok(v, label);
  checks++;
};
function parse(name) {
  const b = fs.readFileSync(path.join(dir, name + '.bytes'));
  ok(crypto.createHash('sha256').update(b).digest('hex') === manifest.models[name].sha256, `${name} manifest SHA`);
  let at = 0;
  const uint = () => {
    const n = b.readUInt32LE(at);
    at += 4;
    return n;
  };
  const str = () => {
    const length = uint();
    const s = b.toString('utf8', at, at + length);
    at += length;
    return s;
  };
  const floats = () => {
    const length = uint();
    const v = new Float32Array(length);
    for (let i = 0; i < length; i++) {
      v[i] = b.readFloatLE(at);
      at += 4;
    }
    return v;
  };
  ok(str() === 'QUB3-ART-2', `${name} original binary format`);
  let count = uint();
  const materials = [];
  for (let i = 0; i < count; i++)
    materials.push({ name: str(), color: floats(), kind: uint(), vertex: uint(), params: floats(), side: uint() });
  count = uint();
  const geometries = [];
  for (let i = 0; i < count; i++) {
    const p = floats(),
      n = floats(),
      color = floats();
    const ni = uint();
    const indices = [];
    for (let j = 0; j < ni; j++) indices.push(uint());
    geometries.push({ p, n, color, indices });
  }
  count = uint();
  const instances = [];
  for (let i = 0; i < count; i++) instances.push({ name: str(), geo: uint(), material: uint(), matrix: floats() });
  ok(at === b.length && count === manifest.models[name].instances, `${name} no trailing art`);
  return { materials, geometries, instances };
}
const full = parse('whale');
ok(
  full.instances.length === 12 && manifest.models.whale.triangles === 23114,
  'installed original whale base preserved',
);
const original = require('node:child_process').execFileSync(
  'git',
  ['show', 'e4c179e97961386e814ec8e62c333bc145ff2450:native/Unity/Assets/Resources/OriginalArt/whale.bytes'],
  { cwd: root, maxBuffer: 8 * 1024 * 1024 },
);
ok(fs.readFileSync(path.join(dir, 'whale.bytes')).equals(original), 'old flat whale is byte-identical');
const parts = { jaw: model.jaw, tail: model.tail, leftFin: model.leftFin, rightFin: model.rightFin };
const components = [];
for (const [name, group] of Object.entries(parts)) {
  const entry = manifest.whale.parts[name];
  ok(
    entry.pivot.every((n, i) => n === group.position.toArray()[i]),
    `${name} exact source pivot`,
  );
  ok(
    entry.scale.every((n, i) => n === group.scale.toArray()[i]),
    `${name} mirror scale`,
  );
  group.removeFromParent();
  group.position.set(0, 0, 0);
  components.push({ name: 'whale-' + name, group });
}
components.push({ name: 'whale-trunk', group: model.body });
let triangleSum = 0;
for (const { name, group } of components) {
  group.updateMatrixWorld(true);
  const asset = parse(name);
  const source = [];
  group.traverse(node => {
    if (node.isMesh && node.visible) source.push(node);
  });
  ok(asset.instances.length === source.length, `${name} source instance count`);
  for (let i = 0; i < asset.instances.length; i++) {
    const e = asset.instances[i],
      mesh = source[i],
      geom = asset.geometries[e.geo],
      pos = mesh.geometry.attributes.position;
    ok(e.name === mesh.name && geom.p.length / 3 === pos.count, `${name} source primitive`);
    ok(
      Array.from(e.matrix).every((v, j) => Math.abs(v - Math.fround(mesh.matrixWorld.elements[j])) < 1e-5),
      `${name} exact local pivot/mirror matrix`,
    );
    ok(geom.indices.length === (mesh.geometry.index?.count || 0), `${name} original topology`);
    for (const j of [0, Math.floor(pos.count / 2), pos.count - 1])
      for (let k = 0; k < 3; k++)
        ok(
          Math.abs(geom.p[j * 3 + k] - Math.fround([pos.getX(j), pos.getY(j), pos.getZ(j)][k])) < 1e-5,
          `${name} source vertex`,
        );
    triangleSum += (geom.indices.length || pos.count) / 3;
  }
}
ok(triangleSum === manifest.models.whale.triangles, 'articulated original triangles sum to flat original');
const glints = model.body.children.filter(obj => obj.isSprite);
ok(
  glints.length === 2 &&
    glints.every(
      (g, i) =>
        manifest.whale.glints[i].size === g.scale.x &&
        manifest.whale.glints[i].p.every((v, j) => v === g.position.toArray()[j]),
    ),
  'both source eye sprite anchors',
);
vm.runInContext(
  `{const cloud=new T.Group();${section(whale, '  const mists =', '  scene.add(root);')}\nthis.whalePuffs=cloud.children.map(p=>({p:p.position.toArray(),size:p.scale.x,color:'#'+p.material.color.getHexString()}));}`,
  context,
);
ok(
  JSON.stringify(context.whalePuffs) === JSON.stringify(manifest.whale.puffs),
  '17 original seeded mist puffs exactly preserved',
);
console.log('PASS', checks, 'source-executed whale geometry, mirrors, glints, mist and immutable base asset');
