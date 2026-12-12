'use strict';
// Invoke unchanged browser drawHUD, bracket, edgeArrow, navOn, labelSlot.
// Only passive DOM/canvas/Three fixtures are mocked; never copy the shipping functions.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
const root = path.resolve(__dirname, '../../..');
const pins = {
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'shared.js': '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa',
};
for (const [file, pin] of Object.entries(pins))
  assert.equal(
    crypto
      .createHash('sha256')
      .update(fs.readFileSync(path.join(root, file)))
      .digest('hex'),
    pin,
    file,
  );
const text = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
function slice(a, b) {
  assert.equal(text.split(a).length, 2, a);
  const i = text.indexOf(a),
    j = text.indexOf(b, i + a.length);
  assert(j > i, b);
  return text.slice(i, j);
}
const T = require(path.join(root, 'node_modules/three/build/three.cjs'));
const S = require(path.join(root, 'shared.js'))(T);
let paths, arrows, labels, fills, current, angle, x0, y0;
const ctx = {
  setTransform() {},
  clearRect() {},
  save() {},
  restore() {},
  beginPath() {
    current = [];
  },
  moveTo(x, y) {
    current.push([x, y]);
  },
  lineTo(x, y) {
    current.push([x, y]);
  },
  closePath() {},
  stroke() {
    paths.push({ points: current.slice(), width: this.lineWidth, color: this.strokeStyle });
  },
  fill() {
    if (current.length === 3) arrows.push({ x: x0, y: y0, angle, color: this.fillStyle, alpha: this.globalAlpha });
  },
  arc() {},
  fillRect(x, y, w, h) {
    fills.push({ x, y, w, h, color: this.fillStyle });
  },
  fillText(text, x, y) {
    labels.push({ text: String(text), x, y, color: this.fillStyle });
  },
  translate(x, y) {
    x0 = x;
    y0 = y;
  },
  rotate(a) {
    angle = a;
  },
  measureText(label) {
    return { width: label.length * 6 };
  },
  globalAlpha: 1,
};
const cam = new T.PerspectiveCamera(70, 1280 / 720, 0.5, 12000);
cam.position.set(0, 0, 0);
cam.updateProjectionMatrix();
cam.updateMatrixWorld();
const G = {
  state: 'match',
  sector: 'hub',
  mode: 'hub',
  freecam: false,
  ships: [],
  bc: [],
  dn: [],
  lockSet: new Set(),
  t: 1.25,
  mineHit: null,
  tool: false,
  fish: false,
  wrecks: new Map(),
  hitT: 0,
  hurtT: 0,
  cur: { x: 0, y: 0 },
};
const context = vm.createContext({
  T,
  S,
  ctx,
  cam,
  W: 1280,
  H: 720,
  HDPR: 1,
  G,
  P: null,
  ENEMYC: '#ff5a4c',
  ALLYC: '#3ee8d2',
  LOCKC: '#ff2e2e',
  _c: new T.Vector3(),
  _s: new T.Vector3(),
  _v: new T.Vector3(),
  _l: new T.Vector3(),
  _f: new T.Vector3(),
  clamp: (v, a, b) => Math.max(a, Math.min(b, v)),
  lerp: (a, b, t) => a + (b - a) * t,
  drawTurrets() {},
  radar() {},
  overlayOn() {
    return false;
  },
  fwdOf(_p, f) {
    f.set(0, 0, -1);
  },
  cursorR() {
    return 10;
  },
  peachFieldMarkers() {},
  dockingGuidance() {
    return null;
  },
  firstOuting() {
    return { destination: null };
  },
  raceHud() {},
});
vm.runInContext(slice('const SP = { x: 0, y: 0 };', '// radar: ship-relative disc'), context);
vm.runInContext(slice('function drawHUD() {', 'const el = {};'), context);
const fixtures = [],
  negative = [];
const HULL = S.HULLS.fighter;
for (const sector of ['hub', 'haven']) {
  for (let i = 0; i < 180; i++) {
    const pos = new T.Vector3(((i % 15) - 7) * 155, ((i % 17) - 8) * 75, i % 11 === 0 ? 200 : -60 - i * 7);
    const enemy = {
      id: 9,
      team: 1,
      pos,
      alive: true,
      hid: false,
      engineOff: false,
      name: 'Enemy',
      r: HULL.r * HULL.size,
      st: { hp: 700, sh: 300 },
      hp: 350,
      sh: 150,
      scM: i % 7 === 0,
      lo: { hull: 'fighter', shd: 'adaptive' },
      human: false,
    };
    const ally = {
      ...enemy,
      id: 10,
      team: 0,
      pos: pos.clone().add(new T.Vector3(70, 5, -40)),
      name: 'Ally',
      human: true,
      scM: false,
    };
    const P = {
      id: 1,
      pos: new T.Vector3(),
      vpos: new T.Vector3(),
      q: new T.Quaternion(),
      team: 0,
      alive: true,
      tgt: null,
      heat: 0,
      heat2: 0,
      oh: false,
      oh2: false,
      lo: { hull: 'fighter', shd: 'adaptive' },
    };
    context.P = P;
    G.ships = [enemy, ally];
    G.sector = sector;
    G.lockSet.clear();
    // Non-Hub has real source gates too; use only the original sector's catalog.
    const expectedGates = S.SECTORS[sector].gates;
    paths = [];
    arrows = [];
    labels = [];
    fills = [];
    vm.runInContext('drawHUD()', context);
    const projected = ship => {
      const p = ship.pos.clone().project(cam);
      return {
        x: (p.x * 0.5 + 0.5) * 1280,
        y: (-p.y * 0.5 + 0.5) * 720,
        depth: -ship.pos.clone().applyMatrix4(cam.matrixWorldInverse).z,
        distance: ship.pos.distanceTo(cam.position),
        cameraX: ship.pos.x,
        cameraY: ship.pos.y,
      };
    };
    const enemyPaths = paths.filter(p => p.width === 1.4 && p.points.length === 12);
    const actualEnemyBracket = enemyPaths.some(p => p.color === (enemy.scM ? '#ffd23d' : '#ff5a4c'));
    const onEnemy =
      !enemy.hid &&
      !enemy.engineOff &&
      enemy.alive &&
      projected(enemy).depth >= 1 &&
      projected(enemy).x > 16 &&
      projected(enemy).x < 1264 &&
      projected(enemy).y > 16 &&
      projected(enemy).y < 704;
    assert.equal(actualEnemyBracket, onEnemy);
    const allyProjected = projected(ally);
    const onAlly =
      allyProjected.depth >= 1 &&
      allyProjected.x > 16 &&
      allyProjected.x < 1264 &&
      allyProjected.y > 16 &&
      allyProjected.y < 704;
    assert.equal(
      enemyPaths.some(p => p.color === '#3ee8d2'),
      onAlly,
    );
    fixtures.push({
      kind: 'enemy',
      ...projected(enemy),
      bracket: onEnemy,
      radius: enemy.r,
      color: enemy.scM ? '#ffd23d' : '#ff5a4c',
      arrow: arrows.some(a => a.color === (enemy.scM ? '#ffd23d' : '#ff5a4c')),
      arrowData: arrows.find(a => a.color === (enemy.scM ? '#ffd23d' : '#ff5a4c')) ?? null,
    });
    fixtures.push({
      kind: 'ally',
      ...allyProjected,
      bracket: onAlly,
      radius: ally.r,
      color: '#3ee8d2',
      arrow: arrows.some(a => a.color === '#3ee8d2'),
      arrowData: arrows.find(a => a.color === '#3ee8d2') ?? null,
    });
    for (const gate of expectedGates) {
      const wp = new T.Vector3(...gate.p),
        v = wp.clone().project(cam),
        sx = (v.x * 0.5 + 0.5) * 1280,
        sy = (-v.y * 0.5 + 0.5) * 720,
        label = `Gate to ${S.SECTORS[gate.to].name}${S.SECTORS[gate.to].pvp ? ' · cargo at risk' : ''} · ${Math.round(P.vpos.distanceTo(wp))} m`,
        lbl = labels.find(l => l.text === label),
        color = S.SECTORS[gate.to].pvp ? '#ff5a4a' : '#9fd8ff';
      const behind = wp.clone().applyMatrix4(cam.matrixWorldInverse).z > -1;
      const on = !behind && sx > 28 && sx < 1252 && sy > 40 && sy < 692;
      const arrow = arrows.find(a => a.color === color && labels.some(l => l.text === label));
      // Every source gate appears as either projected marker label or edge label.
      assert(lbl, label);
      fixtures.push({
        kind: 'gate',
        to: gate.to,
        x: sx,
        y: sy,
        depth: -wp.z,
        cameraX: wp.x,
        cameraY: wp.y,
        distance: P.vpos.distanceTo(wp),
        on,
        label,
        color: lbl.color,
        labelX: lbl.x,
        labelY: lbl.y,
        arrow: !on ? arrow || arrows.find(a => a.color === color) : null,
      });
    }
  }
}
// Browser retains engine-off friendly actor and nearby admitted human ◆ label.
G.sector = null;
G.ships = [
  {
    id: 10,
    team: 0,
    name: 'Nearby',
    human: true,
    pos: new T.Vector3(0, 0, -100),
    r: HULL.r * HULL.size,
    alive: true,
    hid: false,
    engineOff: true,
    scM: false,
  },
];
context.P = { id: 1, team: 0, alive: false, tgt: null };
paths = [];
arrows = [];
labels = [];
fills = [];
vm.runInContext('drawHUD()', context);
assert(paths.some(p => p.width === 1.4 && p.points.length === 12 && p.color === '#3ee8d2'));
assert(labels.some(l => l.text === 'Nearby ◆' && l.color === '#3ee8d2'));
fixtures.push({
  kind: 'ally',
  x: 640,
  y: 360,
  depth: 100,
  distance: 100,
  cameraX: 0,
  cameraY: 0,
  bracket: true,
  radius: HULL.r * HULL.size,
  color: '#3ee8d2',
  arrow: false,
  arrowData: null,
  nearby: 'Nearby ◆',
});
for (const flags of [
  { kind: 'hidden', hid: true },
  { kind: 'engine', engineOff: true },
  { kind: 'dead', alive: false },
]) {
  const ship = {
    id: 4,
    team: 1,
    alive: true,
    engineOff: false,
    hid: false,
    name: 'Withheld',
    pos: new T.Vector3(0, 0, -300),
    r: HULL.r,
    st: { hp: 200, sh: 100 },
    hp: 100,
    sh: 60,
    lo: { hull: 'fighter' },
    ...flags,
  };
  context.P = { id: 1, team: 0, alive: false, tgt: null };
  G.ships = [ship];
  G.sector = null;
  paths = [];
  arrows = [];
  labels = [];
  fills = [];
  vm.runInContext('drawHUD()', context);
  negative.push({ kind: flags.kind, drawn: paths.some(p => p.points.length === 12), arrow: arrows.length > 0 });
}
if (process.argv.length !== 3) throw Error('Provide own disposable output file');
fs.writeFileSync(process.argv[2], JSON.stringify({ fixtures, negative, source: 'unchanged current browser drawHUD' }));
console.log('PASS unchanged drawHUD projected cues:', fixtures.length, 'records', negative.length, 'negative');
