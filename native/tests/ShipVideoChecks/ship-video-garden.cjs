'use strict';
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '../../..');
const T = require('three');
T.ColorManagement.enabled = false;
const S = require(root + '/shared.js')(T);
const read = file => fs.readFileSync(path.join(root, 'public', file), 'utf8');
const a = read('_partA.js');
const section = (text, from, to) => {
  const start = text.indexOf(from),
    end = text.indexOf(to, start);
  assert(start >= 0 && end > start, 'missing original source section ' + from);
  return text.slice(start, end);
};
// Same original garden + hull generators used by export-original-art.cjs. No art
// export or browser runtime is started; source full skin geometry is built in VM.
const ctx = vm.createContext({ THREE: T, QUB3: S });
vm.runInContext(
  'const T=THREE,S=QUB3; const {clamp,lerp,HULLS,PAINTS,WEAPONS,VOX}=S;' +
    'const hsh=(x,y,z)=>((x*73856093)^(y*19349663)^(z*83492791))>>>0;' +
    'const GLOW=new T.Texture(),hubResources=[],havenGroup=new T.Group();const VIS={active:false,features:{}};' +
    read('_garden.js') +
    '\n' +
    section(a, 'const FACES =', 'const MAT_CLOAK =') +
    section(a, 'function fine(fn, R)', '// meshes share cached geometry') +
    section(read('_world.js'), '// Living-world visuals.', 'function livingFrame(dt)') +
    section(read('_liveries.js'), 'const LIVERY_LAYOUTS =', '// Approved level-60 finish patterns') +
    '\nglobalThis.api={shipGeo,liveryLayout,liveryBody,GARDEN_DATA};',
  ctx,
);
const art = path.join(root, 'native/Unity/Assets/Resources/OriginalArt');
const manifest = JSON.parse(fs.readFileSync(path.join(art, 'manifest.json')));
function verifyExport(skin, sg) {
  const name = 'fighter--' + skin;
  const bin = fs.readFileSync(path.join(art, name + '.bytes'));
  assert.equal(crypto.createHash('sha256').update(bin).digest('hex'), manifest.models[name].sha256);
  let at = 0;
  const u = () => {
    const v = bin.readUInt32LE(at);
    at += 4;
    return v;
  };
  const text = () => {
    const n = u(),
      v = bin.toString('utf8', at, at + n);
    at += n;
    return v;
  };
  const floats = () => {
    const n = u(),
      v = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      v[i] = bin.readFloatLE(at);
      at += 4;
    }
    return v;
  };
  assert.equal(text(), 'QUB3-ART-2');
  for (let i = 0, n = u(); i < n; i++) {
    text();
    floats();
    u();
    u();
    floats();
    u();
  }
  assert.equal(u(), manifest.models[name].geometries);
  for (const source of [sg.body, sg.glow]) {
    for (const field of ['position', 'normal', 'color']) {
      const binary = floats(),
        actual = source.getAttribute(field)?.array || [];
      assert.equal(binary.length, actual.length, `${name} ${field} binary count`);
      for (let i = 0; i < binary.length; i++) assert.equal(binary[i], actual[i], `${name} ${field} source/export ${i}`);
    }
    const count = u();
    assert.equal(count, source.index?.count || 0, `${name} indexed faces`);
    for (let i = 0; i < count; i++) assert.equal(u(), source.index.array[i]);
  }
  assert.equal(u(), 2, `${name} two original body/glow batches`);
  for (let i = 0; i < 2; i++) {
    text();
    assert.equal(u(), i, `${name} geometry batch`);
    u();
    const transform = floats();
    assert.equal(transform.length, 16);
    for (const axis of [0, 5, 10]) assert.equal(transform[axis], S.HULLS.fighter.size, `${name} source root scale`);
    for (const axis of [12, 13, 14]) assert.equal(transform[axis], 0, `${name} no translation`);
  }
  assert.equal(at, bin.length, `${name} complete immutable binary`);
}
const out = [];
for (const skin of Object.keys(ctx.api.GARDEN_DATA)) {
  const lo = S.cleanLo({ hull: 'fighter', skin });
  const sg = ctx.api.shipGeo(lo, '#3ee8d2', 0);
  verifyExport(skin, sg);
  const box = ctx.api.liveryLayout(lo, sg).box;
  const result = ctx.api.liveryBody(sg, ctx.api.liveryLayout(lo, sg));
  const pos = sg.body.getAttribute('position');
  const normal = sg.body.getAttribute('normal');
  const before = sg.body.getAttribute('color');
  const uv = result.getAttribute('uv');
  const coord = result.getAttribute('liveryCoord');
  const finish = result.getAttribute('color');
  assert(pos.count > 150 && pos.count % 6 === 0 && before.count === pos.count, skin);
  assert(sg.body.index === null, 'original Garden body is unindexed ' + skin);
  const selected = new Set([0, 1, pos.count - 1]);
  for (let i = 0; i < pos.count; i += Math.max(1, Math.floor(pos.count / 130))) selected.add(i);
  for (const i of [...selected].sort((x, y) => x - y))
    out.push({
      skin,
      count: pos.count,
      indexed: sg.body.index ? sg.body.index.count : 0,
      box: { min: box.min.toArray(), max: box.max.toArray() },
      point: [pos.getX(i), pos.getY(i), pos.getZ(i)],
      normal: [normal.getX(i), normal.getY(i), normal.getZ(i)],
      before: [before.getX(i), before.getY(i), before.getZ(i)],
      uv: [uv.getX(i), uv.getY(i)],
      coord: [coord.getX(i), coord.getY(i), coord.getZ(i), coord.getW(i)],
      color: [finish.getX(i), finish.getY(i), finish.getZ(i)],
    });
}
assert(Object.keys(ctx.api.GARDEN_DATA).length === 6 && out.length > 500);
fs.writeFileSync(process.argv[2], JSON.stringify({ skins: Object.keys(ctx.api.GARDEN_DATA), vertices: out }));
console.log(
  `PASS original source + immutable binary gardenGeo/shipGeo/liveryBody ${out.length} sampled unindexed vertices in 6 skins`,
);
