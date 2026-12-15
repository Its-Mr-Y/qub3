'use strict';
// Run immutable reviewed browser generators, not a copied shipping approximation.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const T = require(root + '/node_modules/three');
const S = require(root + '/shared.js')(T);
T.ColorManagement.enabled = false; // source art exporter convention
const catalog = JSON.parse(fs.readFileSync(root + '/native/Unity/Assets/Resources/OriginalArt/catalog.json'));
const a = fs.readFileSync(root + '/public/_partA.js', 'utf8');
const w = fs.readFileSync(root + '/public/_world.js', 'utf8');
const b = fs.readFileSync(root + '/public/_partB.js', 'utf8');
const c = fs.readFileSync(root + '/public/_partC.js', 'utf8');
const section = (src, start, end) => {
  const i = src.indexOf(start),
    j = src.indexOf(end, i);
  assert(i >= 0 && j > i, `source section missing: ${start}`);
  return src.slice(i, j);
};
// Import the real functions while replacing ONLY geometry construction with an inert
// mesh collector; ez, cuts, palette and radius still run in the original function.
const ctx = vm.createContext({ T, S, catalog, Math });
vm.runInContext(
  `
 const HULLS=S.HULLS, PAINTS=S.PAINTS, WEAPONS=S.WEAPONS, VOX=S.VOX;
 const GARDEN_DATA=catalog.garden, SHIPGEO=new Map(), GARDEN_GEO=new Map();
 const CUTS=Object.fromEntries(Object.entries(catalog.ships).map(([h,s])=>[h,s.cuts]));
 const key=(x,y,z)=>x+','+y+','+z, hsh=(x,y,z)=>((x*73856093)^(y*19349663)^(z*83492791))>>>0;
 const shipVox=h=>catalog.ships[h].vox;
 const voxGeo=()=>null, geoOf=()=>null;
 const SHIP_OFF=new T.Matrix4().makeTranslation(-VOX/2,-VOX/2,-VOX/2);
 ${section(a, 'function cutSet(h, stage) {', 'const SHIPGEO =')}
 ${section(w, 'function gardenGeo(lo) {', 'function renderGardenOptions()')}
 ${section(a, 'function shipGeo(lo, teamHex, stage) {', '// meshes share cached geometry')}
 globalThis.socket=(lo,stage)=>shipGeo(lo,'#3ee8d2',stage).ez;
 `,
  ctx,
);
const sockets = [];
for (const hull of Object.keys(catalog.hulls)) {
  for (let stage = 0; stage <= 3; stage++) {
    const lo = { hull, paint: 0, trim: 6, eng: 0, wep: 'laser' };
    const ez = vm.runInContext('socket(' + JSON.stringify(lo) + ',' + stage + ')', ctx);
    sockets.push({ lo, stage, socket: (ez + 1) * S.VOX * catalog.hulls[hull].size });
  }
  for (const skin of Object.keys(catalog.garden)) {
    const lo = { hull, skin, paint: 0, trim: 6, eng: 0, wep: 'laser' };
    const ez = vm.runInContext('socket(' + JSON.stringify(lo) + ',0)', ctx);
    sockets.push({ lo, stage: 0, socket: (ez + 1) * S.VOX * catalog.hulls[hull].size });
  }
}
const numbers = [];
// Execute the actual per-frame fragments, including Math.random and browser's
// one-shift trail clock. Controlled flicker changes visuals only.
const scale = section(b, 'e.scale.setScalar(\n', 'updateAchievementPlume(s, e);');
const clock = section(b, 'tr.t -= dt;', 'tr.pos.set([');
for (const r of [3.1, 4.2, 190])
  for (const thr of [-1, 0, 0.35, 1])
    for (const boosting of [false, true])
      for (const flicker of [0, 0.5, 0.99]) {
        const ec = vm.createContext({
          s: { def: { r }, thr, boosting },
          tr: { time: { value: Math.asin(2 * flicker - 1) / 22 } },
          me: { set: { quality: 'high' } },
          e: {
            scale: {
              setScalar(v) {
                this.value = v;
              },
            },
          },
          Math: Object.assign(Object.create(Math), { random: () => flicker }),
        });
        vm.runInContext(scale, ec);
        const hullSize = catalog.hulls[r === 3.1 ? 'interceptor' : r === 4.2 ? 'engineer' : 'fighter'].size;
        // buildShip() from the same original source scales the whole group by this hull size.
        assert(a.includes('g.scale.setScalar(HULLS[lo.hull].size)'));
        numbers.push({
          r,
          thr,
          boosting,
          flicker,
          expected: ec.e.scale.value,
          hullSize,
          worldScale: ec.e.scale.value * hullSize,
        });
      }
const clocks = [];
for (const dt of [0, 0.01, 0.03, 0.1, 0.25]) {
  const tr = { t: 0.025, n: 28, pos: new Float32Array(84), l: { geometry: { attributes: { position: {} } } } };
  const tc = vm.createContext({
    tr,
    dt,
    _v: new T.Vector3(),
    s: { r: 3.1, q: new T.Quaternion(), pos: new T.Vector3(), engineOff: false, hid: false, ckT: 0 },
    P: null,
    me: { set: { quality: 'high' } },
  });
  vm.runInContext(clock, tc);
  clocks.push({ dt, clock: tr.t, shifted: tr.t === 0.03 });
}
const colors = [];
const colorSource = section(b, 'function updateTrailColors(s) {', '// Local and observed ships share the same effect');
for (const trail of ['', ...Object.keys(S.TRAILS)]) {
  const output = new Float32Array(28 * 3);
  const attr = {
    count: 28,
    setXYZ(i, x, y, z) {
      output.set([x, y, z], i * 3);
    },
  };
  const cc = vm.createContext({
    T,
    S,
    teamCol: () => '#3ee8d2',
    s: { lo: { trail }, trail: { l: { geometry: { attributes: { color: attr } } } } },
  });
  vm.runInContext(colorSource + 'updateTrailColors(s);', cc);
  colors.push({ trail, values: Array.from(output) });
}
const particles = [];
const plumeSource = section(b, 'function updateAchievementPlume(s, engine) {', 'function makeTrail()');
for (const [trail, def] of Object.entries(S.TRAILS).filter(([, def]) => def.shape))
  for (const time of [0, 0.45, 7.2])
    for (const [thr, boosting] of [
      [-0.25, false],
      [0.5, false],
      [1, true],
    ]) {
      const captured = [];
      const batch = {
        count: { cinder: 24, shoal: 21, bits: 39, rings: 8, stitch: 4, aurora: 16 }[def.shape],
        setMatrixAt(i, m) {
          captured[i] = m.clone();
        },
        setColorAt() {},
        instanceMatrix: {},
        instanceColor: {},
      };
      const plume = {
        visible: true,
        userData: {
          particles: batch,
          ribbons: [],
          core: new T.Color(def.core),
          edge: new T.Color(def.edge),
          shape: def.shape,
        },
      };
      const s = {
        lo: { trail },
        trail: { time: { value: time } },
        mesh: { visible: true, userData: { achievementPlume: plume } },
        boosting,
        thr,
      };
      const ec = vm.createContext({
        T,
        S,
        G: { t: time },
        s,
        engine: { visible: true },
        plumeTransform: new T.Object3D(),
        plumeColor: new T.Color(),
      });
      vm.runInContext(plumeSource + 'updateAchievementPlume(s, engine);', ec);
      assert.equal(captured.length, batch.count);
      for (let i = 0; i < captured.length; i++) {
        const pos = new T.Vector3(),
          quat = new T.Quaternion(),
          scale = new T.Vector3();
        captured[i].decompose(pos, quat, scale);
        const e = captured[i].elements;
        scale.set(Math.hypot(e[0], e[1], e[2]), Math.hypot(e[4], e[5], e[6]), Math.hypot(e[8], e[9], e[10]));
        particles.push({
          shape: def.shape,
          time,
          thr,
          boosting,
          count: batch.count,
          index: i,
          xyz: [pos.x, pos.y, pos.z],
          scale: [scale.x, scale.y, scale.z],
        });
      }
    }
// Source RAF delta, not the unrelated 250ms remote-extrapolation clamp.
const frameExpression = 'dt = Math.min(0.05, raw / 1000) || 0.016;';
assert(c.includes(frameExpression), 'source RAF clock drift');
const sourceGear = section(b, 'gear.scale.y = lerp(', 'const e = s.mesh.userData.eng,');
const sourceEmission =
  section(b, 'e.visible = !s.engineOff', 'e.scale.setScalar(') +
  section(b, 'tr.l.visible = !s.engineOff', 'tr.t -= dt;');
const frameClocks = [];
for (const rawMilliseconds of [0, 10, 50, 80, 250]) {
  const dt = vm.runInNewContext(`const raw=${rawMilliseconds};let dt;${frameExpression} dt`);
  const gear = { scale: { y: 0.001 }, visible: false };
  vm.runInNewContext('if (gear) { ' + sourceGear, { gear, s: { gearDown: true }, dt, Math, lerp: S.lerp });
  const tr = { t: 0.025, n: 28, pos: new Float32Array(84), l: { geometry: { attributes: { position: {} } } } };
  vm.runInNewContext(clock, {
    tr,
    dt,
    _v: new T.Vector3(),
    P: null,
    s: { r: 3.1, q: new T.Quaternion(), pos: new T.Vector3() },
    me: { set: { quality: 'high' } },
  });
  frameClocks.push({ rawMilliseconds, dt, gearExtension: gear.scale.y, trailClock: tr.t });
}
// Actual onSnap allied/enemy cloak branch: same-team cloaks retain pose and
// set ckT=1; enemies with bit128 blank pose and set hid=true.
const flagSection = section(b, 'const ck = !!(fl & 128);', 's.sgT = fl & 256 ? 1 : 0;');
const cloakCases = [];
for (const team of [7, 8])
  for (const flags of [1, 129]) {
    const s = { team, ckT: 0, hid: false, buf: [], engineOff: false };
    const G = { myTeam: 7 },
      P = { tgt: null };
    vm.runInNewContext(`for (const fl of [${flags}]) { ${flagSection} }`, {
      s,
      G,
      P,
      m: { ts: 1 },
      a: new Array(23).fill(0),
    });
    const e = {},
      tr = { l: {} };
    vm.runInNewContext(sourceEmission, { s, e, tr, G, me: { set: { quality: 'high' } } });
    cloakCases.push({
      team,
      flags,
      hidden: s.hid,
      cloaked: s.ckT > 0,
      sampledPose: !s.hid && s.buf.length > 0,
      velocity: !s.hid && s.buf.length > 0,
      trailVisible: tr.l.visible,
      engineVisible: e.visible,
    });
  }
// Own cloak is predicted by original shared.useSkill/skillTick rather than
// onSnap's own row (which continues before the remote flags branch).
const own = S.newShip({ lo: S.cleanLo({ hull: 'recon' }) });
own.alive = true;
assert.equal(S.useSkill(own, 2), 'cloak');
for (const seconds of [own.ckT, (S.skillTick(own, 0.05), own.ckT), (S.skillTick(own, 6), own.ckT)]) {
  const s = { ckT: seconds, engineOff: false, hid: false },
    G = {},
    e = {},
    tr = { l: {} };
  vm.runInNewContext(sourceEmission, { s, G, e, tr, me: { set: { quality: 'high' } } });
  cloakCases.push({
    own: true,
    cloakSeconds: seconds,
    cloaked: seconds > 0,
    trailVisible: tr.l.visible,
    engineVisible: e.visible,
  });
}
const result = {
  particles,
  colors,
  frameClocks,
  cloakCases,
  source: 'public/_partA.js + public/_world.js + public/_partB.js',
  sockets,
  numbers,
  clocks,
};
fs.writeFileSync(process.argv[2], JSON.stringify(result));
console.log(
  `PASS executed browser shipGeo/gardenGeo ${sockets.length} sockets, ${numbers.length} exhaust scales, ${clocks.length} clocks, ${colors.length} palettes, ${particles.length} particles, ${frameClocks.length} RAF clocks, ${cloakCases.length} cloak cases`,
);
