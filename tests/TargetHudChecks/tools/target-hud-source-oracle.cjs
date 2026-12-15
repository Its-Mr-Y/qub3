'use strict';
// Execute unchanged current browser drawHUD/bracket/targetHUD and original shared catalog.
// The VM supplies only DOM/canvas/Three inputs, never copies a shipping function into tests.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm');
const assert = require('node:assert/strict'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../../..');
for (const [file, pin] of Object.entries({
  'shared.js': '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa',
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
}))
  assert.equal(
    crypto
      .createHash('sha256')
      .update(fs.readFileSync(path.join(root, file)))
      .digest('hex'),
    pin,
    file + ' source changed',
  );
const T = require(path.join(root, 'node_modules/three/build/three.cjs'));
const S = require(path.join(root, 'shared.js'))(T);
const text = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
function source(a, b) {
  assert.equal(text.split(a).length, 2, a);
  const start = text.indexOf(a),
    end = text.indexOf(b, start + a.length);
  assert(end > start, a);
  return text.slice(start, end);
}
const cam = new T.PerspectiveCamera(70, 1280 / 720, 0.5, 12000);
cam.position.set(0, 0, 0);
cam.updateMatrixWorld();
cam.updateProjectionMatrix();
const rows = [];
const screen = {
  W: 1280,
  H: 720,
  HDPR: 1,
  cam,
  S,
  T,
  ENEMYC: '#ff5a4c',
  ALLYC: '#3ee8d2',
  LOCKC: '#ff2e2e',
  _c: new T.Vector3(),
  _s: new T.Vector3(),
  _v: new T.Vector3(),
  _l: new T.Vector3(),
  _f: new T.Vector3(),
  clamp: (n, a, b) => Math.max(a, Math.min(b, n)),
  lerp: (a, b, t) => a + (b - a) * t,
  drawTurrets() {},
  radar() {},
  edgeArrow() {},
  overlayOn() {
    return false;
  },
  esc: s => String(s),
  G: {
    freecam: false,
    mode: 'hub',
    state: 'match',
    sector: null,
    ships: [],
    lockSet: new Set(),
    bc: [],
    dn: [],
    t: 1,
    released: false,
  },
  $: () => screen.card,
  card: { classList: { toggle() {} }, innerHTML: '', _s: null },
};
let moves = [],
  paths = [],
  bars = [],
  texts = [];
const ctx = {
  setTransform() {},
  clearRect() {},
  beginPath() {
    moves = [];
  },
  moveTo(x, y) {
    moves.push([x, y]);
  },
  lineTo(x, y) {
    moves.push([x, y]);
  },
  closePath() {},
  stroke() {
    paths.push({ style: this.strokeStyle, width: this.lineWidth, points: moves.slice() });
  },
  fillRect(x, y, w, h) {
    bars.push([x, y, w, h]);
  },
  fillText(value, x, y) {
    texts.push({ value, x, y });
  },
  arc() {},
  save() {},
  restore() {},
  globalAlpha: 1,
};
screen.ctx = ctx;
const context = vm.createContext(screen);
vm.runInContext(source('const SP = { x: 0, y: 0 };', 'function edgeArrow('), context);
vm.runInContext(source('function drawHUD() {', '\nconst el = {};'), context);
vm.runInContext(source('function targetHUD() {', 'function stationTab('), context);
const shields = Object.keys(S.SHIELDS),
  weapons = Object.keys(S.WEAPONS);
const fixtures = [];
for (const hull of Object.keys(S.HULLS)) {
  const def = S.HULLS[hull];
  for (const shield of shields)
    for (const primary of weapons)
      for (const secondary of weapons) {
        const kind = fixtures.length % 5;
        const human = kind % 2 === 0;
        const npc = [null, 'guardian', 'dreadnought', 'civilian', null][kind];
        const x = [0, 5, -5, 30, -30][kind],
          z = [-80, -800, -200, 0.5, -150][kind];
        const ship = {
          id: 9,
          team: 1,
          name: 'Original target',
          alive: true,
          hid: false,
          engineOff: false,
          human,
          npcKind: npc,
          scM: kind === 2,
          lo: { hull, shd: shield },
          r: def.r * def.size,
          st: { hp: 777.25, sh: 453.5 },
          hp: Math.max(0, 777 - kind * 177),
          sh: Math.max(0, 453 - kind * 109),
          pos: new T.Vector3(x, kind === 1 ? 80 : 0, z),
        };
        const P = {
          team: 0,
          tgt: ship,
          lkTo: ship,
          lk: kind === 2 ? ship : null,
          lkT: 0.45,
          alive: false,
          lo: { hull: kind === 2 ? 'prism' : 'fighter', wep: primary, wep2: secondary },
        };
        screen.P = P;
        screen.G.ships = [ship];
        screen.card.innerHTML = '';
        screen.card._s = null;
        bars = [];
        paths = [];
        texts = [];
        vm.runInContext('drawHUD();targetHUD()', context);
        const p = ship.pos.clone().project(cam),
          px = (p.x * 0.5 + 0.5) * 1280,
          py = (-p.y * 0.5 + 0.5) * 720;
        const bracket = paths.find(p => p.width === 2.4 && p.points.length === 12);
        const diamond = paths.find(p => p.points.length === 4 && (p.width === 1.4 || p.width === 2.2));
        const card = screen.card.innerHTML;
        fixtures.push({
          hull,
          shield,
          primary,
          secondary,
          npc,
          human,
          bright: !!ship.scM,
          radius: ship.r,
          hp: ship.hp,
          sh: ship.sh,
          maxHp: ship.st.hp,
          maxSh: ship.st.sh,
          radiusLabel: Math.round(ship.pos.distanceTo(cam.position)),
          depth: -ship.pos.clone().applyMatrix4(cam.matrixWorldInverse).z,
          x: px,
          y: py,
          width: 1280,
          height: 720,
          distance: ship.pos.distanceTo(cam.position),
          bracket: !!bracket,
          bracketColor: bracket?.style || null,
          sz: bracket ? px - bracket.points[0][0] : null,
          corner: bracket ? Math.abs(bracket.points[1][1] - bracket.points[0][1]) : null,
          shieldFill: bracket ? bars[1][2] / bars[0][2] : null,
          hullFill: bracket ? bars[2][2] / bars[0][2] : null,
          diamondRadius: diamond ? py - diamond.points[0][1] : null,
          label: texts.find(t => String(t.value).startsWith('Original target'))?.value || null,
          classification: card.match(/ · (Capital ship|Hub patrol|Civilian|Pilot|AI)<\/b>/)?.[1] || null,
          shieldName: card.match(/<span>(.*?)<\/span>/)?.[1] || null,
          throughPrimary: Number(card.match(/shield: (\d+)% primary/)?.[1]),
          throughSecondary: Number(card.match(/primary · (\d+)% secondary/)?.[1]),
          card,
          locked: kind === 2,
        });
      }
}
// Exact browser negative boundaries: hidden, engine-off enemy, dead, behind, strict 16px clip.
const special = [
  { kind: 'hidden', hid: true },
  { kind: 'engine-off', engineOff: true },
  { kind: 'dead', alive: false },
  { kind: 'behind', z: 0.5 },
  { kind: 'outside-x', x: 1000 },
  { kind: 'outside-y', y: 1000 },
];
for (const input of special) {
  const ship = {
    id: 9,
    name: 'Sentinel',
    team: 1,
    alive: true,
    hid: false,
    engineOff: false,
    scM: false,
    human: false,
    lo: { hull: 'fighter', shd: 'adaptive' },
    r: S.HULLS.fighter.r,
    st: { hp: 700, sh: 450 },
    hp: 350,
    sh: 225,
    pos: new T.Vector3(input.x || 0, input.y || 0, input.z === undefined ? -100 : input.z),
    ...input,
  };
  screen.P = {
    team: 0,
    alive: false,
    tgt: ship,
    lkTo: ship,
    lk: null,
    lkT: 0,
    lo: { hull: 'fighter', wep: 'laser', wep2: 'rocket' },
  };
  screen.G.ships = [ship];
  paths = [];
  bars = [];
  texts = [];
  vm.runInContext('drawHUD()', context);
  const p = ship.pos.clone().project(cam);
  rows.push({
    kind: input.kind,
    x: (p.x * 0.5 + 0.5) * 1280,
    y: (-p.y * 0.5 + 0.5) * 720,
    distance: ship.pos.distanceTo(cam.position),
    depth: -ship.pos.clone().applyMatrix4(cam.matrixWorldInverse).z,
    drawn: paths.some(p => p.width === 2.4 && p.points.length === 12),
    label: texts.some(t => String(t.value).startsWith('Sentinel')),
  });
}
// Named cards are deliberately synthetic content, not a received remote actor.
// The real browser targetHUD generates each row (including shield through).
const chosen = [];
for (const name of ['Black Fen AI', 'The Long-Named Patrol Pilot Of Haven And Beyond The Rim']) {
  screen.P.tgt.name = name;
  screen.P.tgt.npcKind = null;
  screen.P.tgt.human = false;
  screen.P.tgt.alive = true;
  screen.P.tgt.lo.shd = 'adaptive';
  screen.P.lo.wep = 'laser';
  screen.P.lo.wep2 = 'rocket';
  screen.card._s = null;
  vm.runInContext('targetHUD()', context);
  chosen.push({ name, card: screen.card.innerHTML });
}
const output = process.argv[2];
if (!output) throw Error('Provide disposable output file');
fs.writeFileSync(
  output,
  JSON.stringify({
    source: 'unchanged browser drawHUD/bracket/targetHUD + shared.js',
    fixtures,
    negatives: rows,
    chosen,
  }),
);
console.log(
  'PASS browser target source execution:',
  fixtures.length,
  'drawHUD+targetHUD positives,',
  rows.length,
  'visibility negatives',
);
