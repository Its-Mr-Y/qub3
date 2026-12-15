'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const T = require('three');
const liveries = fs.readFileSync(root + '/public/_liveries.js', 'utf8');
const partA = fs.readFileSync(root + '/public/_partA.js', 'utf8');
const visualfx = fs.readFileSync(root + '/public/_visualfx.js', 'utf8');
const catalog = JSON.parse(fs.readFileSync(root + '/native/Unity/Assets/Resources/OriginalArt/catalog.json', 'utf8'));
const part = (text, from, until) => {
  const a = text.indexOf(from),
    b = text.indexOf(until, a);
  assert(a >= 0 && b > a, 'missing reviewed source ' + from);
  return text.slice(a, b);
};
// Execute the ACTUAL original voxel generator and original livery layout/face code.
const liveryCode = part(liveries, 'const LIVERY_LAYOUTS =', '// Approved level-60 finish patterns');
const faceCode = part(partA, 'const FACES =', 'function geoOf(');
const liveryCtx = vm.createContext({ T, VOX: catalog.voxelSize, shipVox: hull => catalog.ships[hull].vox });
vm.runInContext(
  faceCode +
    liveryCode +
    '\nglobalThis.liveryTest={voxGeo,geoOf:l=>{const g=new T.BufferGeometry();g.setAttribute("position",new T.BufferAttribute(l.P,3));g.setAttribute("normal",new T.BufferAttribute(l.N,3));g.setAttribute("color",new T.BufferAttribute(l.C,3));return g},liveryLayout,liveryBody,key};',
  liveryCtx,
);
const surface = [];
for (const hull of ['fighter', 'breacher', 'recon']) {
  const vox = catalog.ships[hull].vox,
    set = new Set(vox.map(v => v.slice(0, 3).join(',')));
  const picked = [],
    chosen = new Map();
  for (const v of vox) {
    if ((chosen.get(v[3]) || 0) >= 2) continue;
    if (
      [
        [1, 0, 0],
        [-1, 0, 0],
        [0, 1, 0],
        [0, -1, 0],
        [0, 0, 1],
        [0, 0, -1],
      ].some(n => !set.has([v[0] + n[0], v[1] + n[1], v[2] + n[2]].join(',')))
    ) {
      picked.push([v[0], v[1], v[2], 0.23, 0.56, 0.71]);
      chosen.set(v[3], (chosen.get(v[3]) || 0) + 1);
    }
  }
  const mat = new T.Matrix4().makeTranslation(-catalog.voxelSize / 2, -catalog.voxelSize / 2, -catalog.voxelSize / 2);
  const raw = liveryCtx.liveryTest.voxGeo(picked, catalog.voxelSize, set, mat);
  const sg = { body: liveryCtx.liveryTest.geoOf(raw) };
  const layout = liveryCtx.liveryTest.liveryLayout({ hull }, sg);
  const body = liveryCtx.liveryTest.liveryBody(sg, layout);
  const position = sg.body.getAttribute('position'),
    normal = sg.body.getAttribute('normal'),
    color = sg.body.getAttribute('color');
  const uv = body.getAttribute('uv'),
    coord = body.getAttribute('liveryCoord'),
    finishColor = body.getAttribute('color');
  assert(position.count > 0 && position.count % 6 === 0);
  for (let f = 0; f < position.count; f += 6) {
    const cell = axis =>
      Math.round(
        (position.array[f * 3 + axis] + position.array[(f + 2) * 3 + axis]) / (2 * catalog.voxelSize) +
          0.5 -
          normal.array[f * 3 + axis] / 2,
      );
    const shade = layout.shades.get(liveryCtx.liveryTest.key(cell(0), cell(1), cell(2)));
    for (let j = f; j < f + 6; j++)
      surface.push({
        hull,
        voxel: catalog.voxelSize,
        first: Array.from(position.array.slice(f * 3, f * 3 + 3)),
        opposite: Array.from(position.array.slice((f + 2) * 3, (f + 2) * 3 + 3)),
        normal: Array.from(normal.array.slice(f * 3, f * 3 + 3)),
        point: Array.from(position.array.slice(j * 3, j * 3 + 3)),
        before: Array.from(color.array.slice(j * 3, j * 3 + 3)),
        shade,
        box: { min: layout.box.min.toArray(), max: layout.box.max.toArray() },
        uv: [uv.getX(j), uv.getY(j)],
        coord: [coord.getX(j), coord.getY(j), coord.getZ(j), coord.getW(j)],
        color: [finishColor.getX(j), finishColor.getY(j), finishColor.getZ(j)],
      });
  }
}
assert(
  surface.some(f => f.shade === 'w') && surface.some(f => f.shade === 'k') && surface.some(f => f.shade === 'm'),
  'bare/source shades exercised',
);
// Execute the original enhanced shield sync; only stub Three scene and GPU resource
// creation, NOT original hit/drop/age/on predicates or their timing.
const shieldCode = part(visualfx, 'function visualCombatSync()', 'function visualExtrasSync()');
const viewCtx = vm.createContext({
  T,
  VIS: { active: true, features: { combat: true } },
  MAT_CLOAK: { cloak: true },
  cam: { position: new T.Vector3() },
  G: { t: 0, ships: [], ghIds: new Set() },
  scene: { traverse() {} },
  clamp: (x, a, b) => Math.max(a, Math.min(b, x)),
});
vm.runInContext(
  `globalThis.visualShipEffects=function(root){
 if(root.userData.visualEffects) return root.userData.visualEffects;
 const fx={group:{visible:false},shield:{visible:false,material:{uniforms:{age:{value:1},localized:{value:0}}}},
   plume:{visible:false,scale:{set(){}},material:{uniforms:{color:{value:new T.Color()},boost:{value:0},time:{value:0}}}},
   size:new T.Vector3(10,10,10),hitAt:-1000};
 root.userData.visualEffects=fx;return fx;
};globalThis.visualImpact=function(s,point){const fx=visualShipEffects(s.mesh);fx.hitAt=G.t;fx.shield.material.uniforms.localized.value=point?1:0;};
${shieldCode}globalThis.runShield=visualCombatSync;`,
  viewCtx,
);
const originalMaterial = {};
const rootMesh = () => ({
  visible: true,
  position: new T.Vector3(),
  children: [{ material: originalMaterial }],
  userData: { eng: { visible: true }, ecIdle: new T.Color(), ecBoost: new T.Color() },
});
let mesh = rootMesh(),
  ship = {
    mesh,
    alive: true,
    hid: false,
    ckT: 0,
    sh: 100,
    thr: 0,
    boosting: false,
    engineOff: false,
    trail: { time: { value: 0 } },
    id: 2,
  };
viewCtx.G.ships = [ship];
const steps = [
  [0, 100, 'start'],
  [0.05, 90, 'drop'],
  [0.1, 70, 'cooldown'],
  [0.19, 60, 'second drop'],
  [0.9, 60, 'fade'],
  [1.05, 60, 'expired'],
  [1.2, 60, 'cloak'],
  [1.3, 50, 'cloaked drop'],
  [1.45, 40, 'reveal drop'],
  [1.6, 40, 'hidden'],
  [1.9, 40, 'new mesh'],
  [1.95, 35, 'new life drop'],
  [2.1, 35, 'far'],
  [2.15, 30, 'far drop'],
  [2.3, 20, 'near drop'],
];
const shield = [];
for (const [t, value, caseId] of steps) {
  if (caseId === 'new mesh') {
    mesh = rootMesh();
    ship.mesh = mesh;
    ship.hid = false;
  }
  if (caseId === 'cloak') ((ship.ckT = 5), (mesh.children[0].material = viewCtx.MAT_CLOAK));
  if (caseId === 'reveal drop') ((ship.ckT = 0), (mesh.children[0].material = originalMaterial));
  if (caseId === 'hidden') ship.hid = true;
  if (caseId === 'far') mesh.position.set(1201, 0, 0);
  if (caseId === 'near drop') mesh.position.set(0, 0, 0);
  ship.sh = value;
  viewCtx.G.t = t;
  viewCtx.runShield();
  const fx = mesh.userData.visualEffects;
  shield.push({
    caseId,
    t,
    value,
    on: !!(fx && fx.group.visible),
    hitAt: fx?.hitAt ?? -1000,
    visible: !!(fx && fx.shield.visible),
    age: fx?.shield.material.uniforms.age.value ?? 1,
  });
}
fs.writeFileSync(
  process.argv[2],
  JSON.stringify({ surface, shield, source: ['public/_partA.js', 'public/_liveries.js', 'public/_visualfx.js'] }),
);
console.log(
  `PASS source-executed ${surface.length} original livery vertices and ${shield.length} enhanced shield frames`,
);
