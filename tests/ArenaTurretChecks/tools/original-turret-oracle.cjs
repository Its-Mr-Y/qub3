'use strict';
// Executes pinned unchanged browser builders/ingress/draw/phase writers.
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
function slice(src, begin, end) {
  assert.equal(src.split(begin).length, 2, 'ambiguous original source ' + begin);
  let i = src.indexOf(begin),
    j = src.indexOf(end, i + begin.length);
  assert(j > i, 'missing original delimiter ' + end);
  return src.slice(i, j);
}
const camera = new T.PerspectiveCamera(70, 1280 / 720, 0.5, 12000);
camera.position.set(0, 0, 50);
camera.lookAt(0, 0, 0);
camera.updateMatrixWorld();
camera.updateProjectionMatrix();
const scene = new T.Scene(),
  screen = [],
  center = [];
const ctx = {
  T,
  S,
  scene,
  cam: camera,
  G: { byId: new Map(), myTeam: 0, over: 17 },
  P: { id: 7, turT: -1 },
  ALLYC: '#3ee8d2',
  ENEMYC: '#ff5a4c',
  W: 1280,
  H: 720,
  SP: { x: 0, y: 0 },
  _c: new T.Vector3(),
  clamp: S.clamp,
  toScreen(point) {
    const v = point.clone().project(camera);
    ctx.SP.x = (v.x + 1) * 640;
    ctx.SP.y = (1 - v.y) * 360;
  },
  ctx: {
    strokeRect(x, y, w, h) {
      screen.push({ shape: 'square', x, y, w, h, color: this.strokeStyle, lineWidth: this.lineWidth });
    },
    fillRect(x, y, w, h) {
      screen.push({ shape: 'health', x, y, w, h, color: this.fillStyle });
    },
    fillText(text, x, y) {
      screen.push({ shape: 'label', text, x, y, color: this.fillStyle });
    },
  },
  centerMsg(heading, detail, seconds) {
    center.push({ heading, detail, seconds });
  },
};
vm.createContext(ctx);
vm.runInContext(slice(A, 'function turretMesh(teamHex, ally) {', 'const hsh = '), ctx);
vm.runInContext(slice(B, 'const teamCol =', 'function '), ctx); // requires exact next function after teamCol
vm.runInContext(slice(B, 'function turRem(id, boom) {', '// world objects from the newer hulls'), ctx);
vm.runInContext(slice(B, 'function onTur(tu) {', 'function onSnap(m) {'), ctx);
vm.runInContext(slice(B, 'function drawTurrets() {', 'function drawHUD() {'), ctx);
const over = slice(B, "  } else if (k === 'over') {", '\n}\nfunction killLocal');
vm.runInContext('function acceptOver(e) { const k = e[0]; if(false){' + over + '\n}', ctx);
const start = slice(B, 'function startMatch(m) {', 'function onTur(tu) {');
assert.equal((start.match(/G\.over = null;/g) || []).length, 1, 'proven only original accepted start writer');
vm.runInContext(start.match(/G\.over = null;/)[0], ctx);
assert.equal(ctx.G.over, null);
const actors = [
  { id: 7, team: 0 },
  { id: 9, team: 1 },
];
for (const o of actors) ctx.G.byId.set(o.id, o);
vm.runInContext('turAdd(21,7,[0,0,0])', ctx);
const original = ctx.G.tur.get(21).m;
const base = original.children[0],
  head = original.children[1],
  barrel = head.children[1];
const geometry = {
  base: base.geometry.parameters,
  core: head.children[0].geometry.parameters,
  barrel: barrel.geometry.parameters,
  barrelZ: barrel.position.z,
  headY: head.position.y,
  legs: original.children.slice(2, 6).map(o => ({ dimensions: o.geometry.parameters, position: o.position.toArray() })),
  repair: original.children[6].geometry.parameters,
  repairOpacity: original.children[6].material.opacity,
  repairOnlyAllies: true,
  teamColor: head.children[0].material.color.getHexString(),
};
assert.equal(original.children.length, 7);
vm.runInContext('onTur([[21,0,0,0,0,0.375,8.2,7],[22,8,0,0,1,0.75,12.1,9]])', ctx);
assert.equal(ctx.P.turT, 8.2);
vm.runInContext('drawTurrets()', ctx);
const markers = screen.slice();
vm.runInContext('onTur(undefined)', ctx);
assert.equal(ctx.G.tur.size, 0);
assert.equal(ctx.P.turT, 0);
vm.runInContext('acceptOver(["over", 1])', ctx);
const overTeam0 = { over: ctx.G.over, center: center[0] };
ctx.G.myTeam = 1;
vm.runInContext('acceptOver(["over", 1])', ctx);
const overTeam1 = { over: ctx.G.over, center: center[1] };
vm.runInContext('acceptOver(["over", 0.5])', ctx);
const draw = { over: ctx.G.over, center: center[2] };
const output = {
  pins,
  sourceConstants: { turT: S.TUR_T, turHp: S.TUR_HP, turHr: S.TUR_HR },
  geometry,
  markers,
  team0: overTeam0,
  team1: overTeam1,
  draw,
};
fs.writeFileSync(process.argv[2], JSON.stringify(output, null, 2) + '\n');
console.log('PASS original browser turret mesh, admitted tu snapshot/draw and start/over phase');
