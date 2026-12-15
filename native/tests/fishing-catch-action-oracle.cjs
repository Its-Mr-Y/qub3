'use strict';
// Execute the original browser catch presenter and Node peachDecision, with
// synthetic controlled ports. No server or generated browser bundle is started.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const browser = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const field = fs.readFileSync(path.join(root, 'public/_fishart.js'), 'utf8');
function slice(src, a, b) {
  const start = src.indexOf(a),
    end = src.indexOf(b, start);
  assert(start >= 0 && end > start, `original source boundary: ${a}`);
  return src.slice(start, end);
}
const fishCatch = slice(browser, 'function fishCatch(m) {', 'function fishCardTick()');
const decision = slice(server, '  peachDecision(s, tag, release) {', '  peachFollows() {');
const receipts = [
  { t: 'fcatch', id: 'haven_peachskip', xp: 20, kept: true, junk: false, first: true, lvl: 6, n: 1, tag: 7 },
  { t: 'fcatch', id: 'haven_peachskip', xp: 20, kept: false, junk: false, first: false, lvl: 0, n: 2, tag: 8 },
  { t: 'fcatch', id: 'haven_peachskip', xp: 20, kept: false, junk: false, first: false, lvl: 0, n: 3 },
  { t: 'fcatch', id: 'junk_cargo_tab', xp: 1, kept: false, junk: true, first: true, lvl: 0, n: 1 },
];
const cards = receipts.map(m => {
  const centers = [],
    notes = [];
  const context = {
    G: { peach: { offer: null }, fish: { ph: 'reel' }, fcardT: 0 },
    P: { fl: {} },
    S: {
      FISH: {
        haven_peachskip: { n: 'Peachskip', r: 'common', s: 'haven', l: 6, f: 'Peach flavor', x: 'Peach fact' },
        junk_cargo_tab: { n: 'Cargo Tab', r: 'junk', s: 'haven', l: 1, f: 'Tab flavor', x: 'Tab fact' },
      },
      SECTORS: { haven: { name: 'Haven' } },
      fishPrice: () => 40,
    },
    RARNAME: { common: 'Common', junk: 'Junk' },
    RARCOL: { common: '#ffffff', junk: '#aaaaaa' },
    performance: { now: () => 1000 },
    sfx() {},
    fishSprite: () => 'sprite',
    esc: x => x,
    centerMsg: (title, message) => centers.push([title, message]),
    bigNote: x => notes.push(x),
    fishLine: (ship, point) => {
      if (point === null) ship.fl = null;
    },
    $: () => ({ innerHTML: '', classList: { add() {} } }),
  };
  vm.runInNewContext(fishCatch + '\nfishCatch(m)', { ...context, m }, { filename: 'original _partB.js fishCatch' });
  assert.equal(centers.length, 1);
  return {
    receipt: m,
    title: centers[0][0],
    message: centers[0][1],
    offer: context.G.peach.offer ? { tag: context.G.peach.offer.tag, kept: context.G.peach.offer.kept } : null,
    fullNote: notes.includes('Cargo hold full'),
  };
});
let notes = [];
const scope = {
  DB: { players: { synthetic: {} } },
  S: { fishAnchor: () => ({ distanceTo: () => 999 }), FISH_SNAP: 1.3 },
  T: {
    Vector3: class {
      constructor(...v) {
        this.v = v;
      }
    },
  },
};
const original = vm.runInNewContext('({' + decision + '})', scope).peachDecision;
const ship = () => ({
  alive: true,
  human: {},
  tok: 'synthetic',
  peachOffer: {
    tag: 7,
    site: { aim: [0, 0, 0] },
    kept: true,
    retryAt: 0,
  },
  fb: { fish: { range: 30 } },
});
let s = ship();
original.call({ t: 0, note: (_, text) => notes.push(text) }, s, 7, false);
assert.equal(s.peachOffer, null, 'fishKeep only clears the offer');
s = ship();
original.call({ t: 0, note: (_, text) => notes.push(text) }, s, 8, false);
assert.ok(s.peachOffer, 'wrong tag does not cancel offer');
s = ship();
original.call({ t: 0, note: (_, text) => notes.push(text) }, s, 7, true);
assert.ok(s.peachOffer, 'tag denied away from catch site');
assert.ok(notes.includes('Return to the catch site to tag this Peachskip.'));
// Execute the original field-action gate: one offer wins over a pocket; dead,
// released input and overlays cannot send either request. These are browser
// request shapes, NOT accepted server outcomes.
const fieldAction = slice(field, 'function peachFieldAction() {', 'function peachFieldMarkers(');
const fieldActions = [
  { name: 'offer', state: { offer: { tag: 7 }, pocket: { tag: 8 } }, expected: 'fishTag' },
  { name: 'pocket', state: { offer: null, pocket: { tag: 8 } }, expected: 'fishMark' },
  { name: 'no-fact', state: { offer: null, pocket: null } },
  { name: 'dead', state: { offer: { tag: 7 } }, dead: true },
  { name: 'released', state: { offer: { tag: 7 } }, released: true },
  { name: 'freecam', state: { offer: { tag: 7 } }, freecam: true },
  { name: 'hack', state: { pocket: { tag: 8 } }, hack: true },
  { name: 'overlay', state: { pocket: { tag: 8 } }, overlay: true },
  { name: 'top-overlay', state: { offer: { tag: 7 } }, topOverlay: true },
].map(row => {
  const messages = [];
  const context = {
    G: { peach: row.state, released: !!row.released, freecam: !!row.freecam, hack: !!row.hack },
    P: { alive: !row.dead },
    topOverlay: () => !!row.topOverlay,
    overlayOn: () => !!row.overlay,
    send: m => messages.push(m),
  };
  const admitted = vm.runInNewContext(fieldAction + '\npeachFieldAction()', context, {
    filename: 'original _fishart.js peachFieldAction',
  });
  assert.equal(admitted, !!row.expected, row.name);
  assert.equal(messages.length, row.expected ? 1 : 0, row.name);
  if (row.expected) assert.equal(messages[0].t, row.expected, row.name);
  return { name: row.name, admitted, type: messages[0]?.t || null, tag: messages[0]?.tag || null };
});
// The original accepted peachTrail clears the fishcard at receipt, before
// presentation of the pocket/marker; run the exact functions with synthetic
// geometry/UI ports rather than assuming a tag click is an accepted release.
const trailSource = slice(field, 'function peachTrailClear() {', 'function peachFieldTick() {');
class Vector {
  constructor(x, y, z) {
    this.x = x;
    this.y = y;
    this.z = z;
  }
  copy(other) {
    Object.assign(this, other);
  }
}
let removedCard = false;
const trailState = { peach: { offer: { tag: 7, kept: true }, trail: null, pocket: null }, fcardT: 7500 };
const trailContext = {
  G: trailState,
  P: { alive: true },
  T: { Vector3: Vector },
  scene: { add() {}, remove() {} },
  fishArtMesh: () => ({ scale: { setScalar() {} }, position: new Vector(0, 0, 0) }),
  QUB3_FISHVOX: { model: () => ({ min: [0, 0, 0], max: [1, 1, 1] }) },
  S: { fishRopeLength: () => 8 },
  performance: { now: () => 1000 },
  centerMsg() {},
  $: () => ({
    classList: {
      remove: name => {
        if (name === 'on') removedCard = true;
      },
    },
  }),
};
vm.runInNewContext(
  trailSource + '\npeachTrailStart(message)',
  {
    ...trailContext,
    message: {
      tag: 7,
      path: [
        [0, 0, 0],
        [2, 3, 4],
      ],
      speed: 16,
    },
  },
  { filename: 'original _fishart.js peachTrailStart' },
);
assert.equal(trailState.fcardT, 0);
assert.ok(removedCard && trailState.peach.trail?.tag === 7 && trailState.peach.offer === null);
process.stdout.write(
  JSON.stringify({
    cards,
    fieldActions,
    trailDismissesCard: removedCard,
    keepClearsOffer: true,
    wrongTagRetainsOffer: true,
    remoteTagRetainsOffer: true,
  }) + '\n',
);
