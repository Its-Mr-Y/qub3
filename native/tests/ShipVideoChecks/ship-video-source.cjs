'use strict';
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const T = require('three');
const partA = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const visuals = fs.readFileSync(path.join(root, 'public/_visuals.js'), 'utf8');
const visualfx = fs.readFileSync(path.join(root, 'public/_visualfx.js'), 'utf8');
const section = (s, a, b) => {
  const start = s.indexOf(a),
    end = s.indexOf(b, start);
  assert(start >= 0 && end > start, a);
  return s.slice(start, end);
};
assert(
  partA.includes('visuals: true,') && visuals.includes('if (me.set.visuals) setVisualMode(true, false);'),
  'original enabled by default even for missing preference',
);
assert(
  visuals.includes('const shadows = visualSupported() && VIS.features.shadows;') ||
    visuals.includes('shadows = visualSupported() && VIS.features.shadows;'),
  'source shadows are independent of enhanced master',
);
const ctx = vm.createContext({
  T,
  performance: { now: () => 0 },
  MAT_CLOAK: { cloak: true },
  MAT_BODY: { body: true },
  VIS: {
    active: true,
    ready: true,
    features: { combat: true, materials: true, shadows: true },
    envs: new Map(),
    stats: { before: null, after: null },
    times: [],
    cpu: [],
    skipUntil: 0,
  },
  VIS_SHADOW: { last: 0 },
  VIS_BASE: {},
  cam: { position: new T.Vector3() },
  scene: { traverse() {} },
  sun: { castShadow: false, position: { copy() {} }, target: { position: { copy() {} }, updateMatrixWorld() {} } },
  G: { t: 0, ships: [], ghIds: new Set() },
  visualSupported: () => true,
  visualSync() {},
  visualShadow() {},
  visualResize() {},
  clamp: (v, a, b) => Math.max(a, Math.min(b, v)),
});
const code = section(visualfx, 'function visualCombatSync()', 'function visualExtrasSync()');
const mode = section(
  visuals,
  'function setVisualMode(enabled, persist = true)',
  'function setVisualFeature(key, enabled)',
);
const finish = section(visuals, 'function applyShipFinish(ship, enhanced)', 'const VIS_DARK =');
vm.runInContext(
  `function visualShipEffects(root){if(root.userData.visualEffects)return root.userData.visualEffects;
const fx={lastShield:undefined,hitAt:-1000,group:{visible:false},shield:{visible:false,material:{uniforms:{age:{value:1},localized:{value:0}}}},
plume:{visible:false,scale:{set(){}},material:{uniforms:{color:{value:new T.Color()},boost:{value:0},time:{value:0}}}},size:new T.Vector3(8,8,10)};
root.userData.visualEffects=fx;return fx;}
function visualImpact(s){const fx=visualShipEffects(s.mesh);fx.hitAt=G.t;fx.shield.material.uniforms.localized.value=0;}
function shipFinishMaterials(){throw Error('source should retain admitted livery');}
function visualFinish(){throw Error('source should retain admitted livery geometry');}
${code}${mode}${finish}
globalThis.videoApi={combat:visualCombatSync,mode:setVisualMode,finish:applyShipFinish};`,
  ctx,
);
const sourceMaterial = { livery: true },
  liveryBody = { uv: true },
  body = { material: sourceMaterial, geometry: liveryBody },
  rootShip = {
    visible: true,
    position: new T.Vector3(),
    children: [body],
    userData: {
      visualShip: { liveryBody },
      liveryMaterial: sourceMaterial,
      eng: { visible: true },
      ecIdle: new T.Color(),
      ecBoost: new T.Color(),
    },
  };
let ship = {
  mesh: rootShip,
  id: 2,
  alive: true,
  hid: false,
  ckT: 0,
  sh: 100,
  thr: 0,
  boosting: false,
  engineOff: false,
  trail: { time: { value: 0 } },
};
ctx.G.ships = [ship];
const rows = [];
const step = (t, sh, enabled, cloaked = false) => {
  ctx.G.t = t;
  ship.sh = sh;
  rootShip.children[0].material = cloaked ? ctx.MAT_CLOAK : sourceMaterial;
  ctx.videoApi.mode(enabled, false);
  ctx.videoApi.combat();
  ctx.videoApi.finish(rootShip, enabled);
  const fx = rootShip.userData.visualEffects;
  rows.push({
    t,
    sh,
    enhanced: enabled,
    cloaked,
    visible: fx?.group.visible ?? false,
    hitAt: fx?.hitAt ?? -1000,
    shield: fx?.shield.visible ?? false,
    sameLivery: rootShip.userData.visualMaterial === sourceMaterial,
    sameGeometry: body.geometry === liveryBody,
    sameCloak: !cloaked || body.material === ctx.MAT_CLOAK,
  });
};
step(0, 100, true);
step(0.2, 90, true);
step(0.3, 80, false);
step(0.4, 70, false);
step(0.5, 70, true);
step(0.6, 60, true, true);
step(0.8, 50, true);
step(1.1, 50, false);
step(1.3, 40, true);
assert(rows.every(r => r.sameLivery && r.sameGeometry && r.sameCloak));
assert(rows[1].shield && !rows[2].visible && !rows[4].shield && !rows[5].visible && rows[6].shield);
fs.writeFileSync(process.argv[2], JSON.stringify({ defaultOn: true, rows }));
console.log('PASS source setVisualMode/visualCombatSync/applyShipFinish 9 on/off/cloak/livery timelines');
