'use strict';
// Execute unchanged current browser draw sources and shared rules, never a
// reimplemented standalone Game or fixture-supplied 'expected' palette.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const pins = {
  'shared.js': '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa',
  'public/_partA.js': 'cc485f4a25172857217afe51dfe6128cb166851c00c098d5e9b97967c9223ece',
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
};
for (const [file, hash] of Object.entries(pins))
  assert.equal(
    crypto
      .createHash('sha256')
      .update(fs.readFileSync(path.join(root, file)))
      .digest('hex'),
    hash,
    file,
  );
const T = require(path.join(root, 'node_modules/three/build/three.cjs'));
const S = require(path.join(root, 'shared.js'))(T);
const A = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const B = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
function slice(text, begin, end) {
  assert.equal(text.split(begin).length, 2, begin);
  const a = text.indexOf(begin),
    b = text.indexOf(end, a + begin.length);
  assert(b > a, end);
  return text.slice(a, b);
}
const skyContext = {
  LIGHT_SCALE: Math.PI,
  scene: {
    fog: {
      color: {
        setHex(value) {
          skyContext.fog = value;
        },
      },
    },
  },
  sun: {
    color: {
      setHex(value) {
        skyContext.sunHex = value;
      },
    },
    intensity: null,
  },
  selectPanorama(file) {
    skyContext.panorama = file;
  },
};
vm.createContext(skyContext);
vm.runInContext(
  slice(A, 'const PANORAMAS = {', 'let requestedPanorama = null;') +
    '\n' +
    slice(A, 'function sectorLook(name) {', 'const FACES = ['),
  skyContext,
);
vm.runInContext('sectorLook(null)', skyContext);
const sky = {
  fog: '#' + skyContext.fog.toString(16).padStart(6, '0'),
  sun: '#' + skyContext.sunHex.toString(16).padStart(6, '0'),
  intensity: skyContext.sun.intensity / Math.PI,
  panorama: skyContext.panorama,
};
vm.runInContext('sectorLook("hub")', skyContext);
assert.notEqual(
  sky.sun,
  '#' + skyContext.sunHex.toString(16).padStart(6, '0'),
  'arena fallback must NOT reuse Hub light',
);
const rockRows = [];
const rockContext = {
  T,
  S,
  hulkBuild() {
    throw new Error('no fixture hulk');
  },
  scene: { add() {}, remove() {} },
  quads(cells) {
    rockContext.sample = cells[0];
    return [];
  },
  addQuads() {
    return new T.Group();
  },
  bodySolid() {
    return () => false;
  },
};
vm.createContext(rockContext);
vm.runInContext(
  slice(A, 'const hsh = (x, y, z)', '\n{\n  const V = 1.5,') +
    '\n' +
    slice(A, 'const TINT = [', '// ---------- sectors:'),
  rockContext,
);
for (let i = 0; i < 160; i++) {
  const x = (i % 31) - 15,
    y = ((i * 13) % 27) - 13,
    z = ((i * 7) % 29) - 14,
    tint = i % 4;
  S.genArena = () => [{ tint, n: 1, c: new T.Vector3(), vox: [x, y, z, 0] }];
  vm.runInContext('buildRocks(0)', rockContext);
  rockRows.push({ tint, x, y, z, rgb: rockContext.sample.slice(3, 6) });
}
const G = { myTeam: 0, bc: [], ships: [] };
let labels;
const context = {
  G,
  T,
  S,
  ALLYC: '#3ee8d2',
  ENEMYC: '#ff5a4c',
  BEACONS: S.BEACONS,
  ctx: {
    save() {},
    restore() {},
    beginPath() {},
    ellipse() {},
    fill() {},
    stroke() {},
    moveTo() {},
    lineTo() {},
    fillRect() {},
    fillText(text, x, y) {
      labels.push({ text, x, y, color: this.fillStyle });
    },
  },
  W: 1280,
  H: 720,
  P: { alive: true, q: new T.Quaternion(), pos: new T.Vector3(), tgt: null },
  cam: { position: new T.Vector3(), quaternion: new T.Quaternion() },
  _qi: new T.Quaternion(),
  _v: new T.Vector3(),
  _c: new T.Vector3(),
  cockpitOn: () => false,
  clamp: (x, a, b) => Math.max(a, Math.min(b, x)),
};
vm.createContext(context);
vm.runInContext(
  slice(B, 'function beaconCol(own) {', 'function turRem(id, boom) {') +
    '\n' +
    slice(B, 'function radar() {', '// turret markers:'),
  context,
);
// hudDOM source executes the original score/timer and capture-progress branches
// as separate verbatim statement segments with passive DOM inputs.
const scoreStatements = slice(B, '  const my = G.myTeam,\n    t = Math.max(0, G.time | 0);', '  if (G.sector) {');
const beaconStatements = slice(B, '  const bsig = G.bc.map(', '  setW(el.bsh,');
const beacons = [],
  scores = [],
  radar = [];
for (let team = 0; team < 2; team++) {
  G.myTeam = team;
  for (let phase = 0; phase < 5; phase++) {
    G.bc = [
      [-1, 0, 0],
      [team, 0.27 * (phase - 2), 1],
      [1 - team, -0.5, phase % 3],
    ];
    const el = { sa: {}, se: {}, tm: {}, ping: {}, bcs: { _s: null, innerHTML: '' } };
    G.score = [4 + phase, 9 + phase];
    G.time = phase * 97 + 4;
    vm.runInContext(
      `(function(el,setT,N){${scoreStatements}\n${beaconStatements}})(el,setT,N)`,
      Object.assign(context, { el, N: { ping: 0 }, setT: (o, t) => (o.value = String(t)) }),
    );
    scores.push({
      team,
      score0: G.score[0],
      score1: G.score[1],
      time: G.time,
      own: el.sa.value,
      enemy: el.se.value,
      timer: el.tm.value,
    });
    beacons.push(
      ...G.bc.map((b, i) => ({
        team,
        owner: b[0],
        progress: b[1],
        state: b[2],
        name: S.BEACONS[i].n,
        pos: S.BEACONS[i].p,
        look: vm.runInContext('bcLook(G.bc[' + i + '])', context),
        progressCss: el.bcs.innerHTML.match(/--c:(#[0-9a-f]{6});width:[^%]*%/g)?.[i] || '',
      })),
    );
    context.P.pos.set((phase - 2) * 145, phase * 37, (phase - 2) * 290);
    context.P.q.setFromAxisAngle(new T.Vector3(0, 1, 0), (phase - 2) * 0.52);
    labels = [];
    vm.runInContext('radar()', context);
    assert.equal(labels.length, 3);
    radar.push({
      team,
      phase,
      origin: context.P.pos.toArray(),
      q: context.P.q.toArray(),
      labels: labels.map(l => ({ x: l.x, y: l.y, color: l.color, text: l.text })),
    });
  }
}
const carry = [];
const carrySource = slice(B, '      if (s.carryV > 0 && (s === P.tgt || s.carryV >= 150)) {', '      if (lkr) {');
for (const value of [null, -1, 0, 1, 149, 150, 175, 2000])
  for (const selected of [false, true]) {
    const actor = { carryV: value };
    let recorded = null;
    const drawContext = {
      s: actor,
      P: { tgt: selected ? actor : null },
      SP: { x: 640, y: 360 },
      sz: 22,
      ctx: {
        fillText: (text, x, y) => {
          recorded = { text, x, y };
        },
      },
    };
    vm.createContext(drawContext);
    vm.runInContext(`(function(){${carrySource}})()`, drawContext);
    carry.push({ value, selected, recorded });
  }
const tiers = Array.from({ length: 23 }, (_, i) => i * 125).map(r => ({ rating: r, name: S.tier(r)[1] }));
const out = { rockRows, beacons, scores, radar, tiers, carry, sky };
assert(process.argv[2], 'Provide owned disposable oracle path');
fs.writeFileSync(process.argv[2], JSON.stringify(out));
console.log(
  'PASS unchanged original source: ' +
    rockRows.length +
    ' rock cases, ' +
    beacons.length +
    ' beacons, ' +
    radar.length +
    ' radar frames',
);
