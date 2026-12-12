'use strict';
// Execute original _partB.js functions, not a rewritten fishing model. Renderer/DOM are
// controlled interfaces; the phases/catch lifecycle are the immutable source functions.
const fs = require('fs');
const path = require('path');
const vm = require('vm');
const crypto = require('crypto');
const assert = require('assert');
const source = fs.readFileSync(path.join(__dirname, '../../../public/_partB.js'), 'utf8');
const slice = (a, b) => source.slice(source.indexOf(a), source.indexOf(b));
assert(source.includes('function fishMsg(m)') && source.includes('function fishCatch(m)'));
const fn =
  slice('function fishMsg(m) {', '// canvas gauges under the reticle') +
  '\n' +
  slice('function fishCatch(m) {', 'function fishCardTick()');
class Vector3 {
  constructor(x, y, z) {
    this.x = x;
    this.y = y;
    this.z = z;
  }
}
const G = { fish: null, peach: { offer: null }, shake: 0 };
const P = { fl: { path: null } };
const S = {
  FISH: { haven_peachskip: { n: 'Peachskip', r: 'common', s: 'haven', l: 6, f: 'flavor', x: 'extra' } },
  SECTORS: { haven: { name: 'Haven' } },
  fishPrice: () => 40,
};
const card = { innerHTML: '', classList: { add() {} } };
const context = {
  T: { Vector3 },
  G,
  P,
  S,
  RARNAME: { common: 'Common' },
  RARCOL: { common: '#d9e4ea' },
  performance: { now: () => 1000 },
  sfx() {},
  centerMsg() {},
  bigNote() {},
  fishSprite: () => 'sprite',
  esc: x => x,
  $: () => card,
  fishLine: (ship, point, path) => {
    if (point === null) {
      ship.fl = null;
      return;
    }
    if (!ship.fl) ship.fl = { path: null };
    if (path?.length > 1) ship.fl.path = path;
  },
};
vm.createContext(context);
vm.runInContext(fn, context, { filename: 'actual _partB.js fishMsg/fishCatch' });
const cases = [
  {
    t: 'fs',
    ph: 'wait',
    tracked: false,
    firstCatchHelp: false,
    b: [12, 3, 4],
    line: [
      [0, 0, 0],
      [12, 3, 4],
    ],
    snag: false,
    len: 14,
    gas: false,
    drag: false,
    r: null,
    tn: 0,
    pg: 0,
    p: 0,
    w: 0,
  },
  {
    t: 'fs',
    ph: 'bite',
    tracked: false,
    firstCatchHelp: true,
    b: [13, 3, 4],
    line: [
      [0, 0, 0],
      [13, 3, 4],
    ],
    snag: false,
    len: 15,
    gas: true,
    drag: true,
    r: 'common',
    tn: 0.1,
    pg: 0.2,
    p: 0.3,
    w: 1.8,
  },
  {
    t: 'fs',
    ph: 'reel',
    tracked: true,
    firstCatchHelp: false,
    id: 'haven_peachskip',
    b: [14, 3, 4],
    line: [
      [0, 0, 0],
      [5, 1, 1],
      [14, 3, 4],
    ],
    snag: true,
    len: 17,
    gas: true,
    drag: true,
    r: 'common',
    tn: 0.55,
    pg: 0.4,
    p: 0.8,
    w: 0,
  },
  { t: 'fs', ph: null, why: 'reel' },
  {
    t: 'fs',
    ph: 'wait',
    tracked: false,
    firstCatchHelp: false,
    b: [12, 3, 4],
    line: [
      [0, 0, 0],
      [12, 3, 4],
    ],
    snag: false,
    len: 14,
    gas: false,
    drag: false,
    r: null,
    tn: 0,
    pg: 0,
    p: 0,
    w: 0,
  },
  { t: 'fs', ph: 'wait', why: 'miss', b: [15, 1, 4], gas: true, drag: false },
  { t: 'fs', ph: null, why: 'late' },
  { t: 'fcatch', id: 'haven_peachskip', xp: 20, kept: false, junk: false, first: true, lvl: 0, n: 1, tag: 7 },
];
let result = [];
for (const m of cases) {
  if (m.t === 'fs') context.fishMsg(m);
  else context.fishCatch(m);
  const f = G.fish;
  result.push({
    phase: f?.ph || null,
    hook: f?.b ? [f.b.x, f.b.y, f.b.z] : null,
    tension: f && f.tn !== undefined ? f.tn : null,
    progress: f && f.pg !== undefined ? f.pg : null,
    pathLength: P.fl?.path?.length || null,
    catchTag: m.t === 'fcatch' ? m.tag : null,
  });
}
const payload = {
  sourceSha256: crypto.createHash('sha256').update(source).digest('hex'),
  note: 'Original fishMsg/fishCatch executed with controlled DOM/fishLine; not full game or server authority',
  cases,
  result,
};
if (process.argv.includes('--write'))
  fs.writeFileSync(path.join(__dirname, 'original-trace.json'), JSON.stringify(payload, null, 2) + '\n');
else {
  assert.deepStrictEqual(JSON.parse(fs.readFileSync(path.join(__dirname, 'original-trace.json'))), payload);
  console.log('PASS original JS lifecycle', cases.length, 'packets, SHA', payload.sourceSha256);
}
