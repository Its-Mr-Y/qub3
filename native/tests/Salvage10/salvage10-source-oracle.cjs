'use strict';
// Execute the checked-out original shared.js puzzle and browser action functions.
// No authored puzzle fixture, invented success, or copied Game class is an oracle.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.join(__dirname, '../../..');
const T = require(path.join(root, 'node_modules/three/build/three.cjs'));
const S = require(path.join(root, 'shared.js'))(T);
const source = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const peach = fs.readFileSync(path.join(root, 'public/_fishart.js'), 'utf8');
function extract(code, begin, end) {
  const a = code.indexOf(begin),
    b = code.indexOf(end, a);
  assert(a >= 0 && b > a, `${begin} exists in original source`);
  return code.slice(a, b);
}
const cases = [];
for (const seed of [1, 2, 42, 12345, 987654321, 2147483645])
  for (const cont of [false, true])
    for (const lvl of [1, 2, 15, 60])
      for (const stacks of [1, 3, 12]) {
        const p = S.hackGen(seed, cont, lvl, stacks);
        const clickSets = [Array(p.w * p.h).fill(0), p.rot.map(x => (4 - x) & 3), p.rot.map((x, i) => (i * 3 + x) & 3)];
        const views = clickSets.map(clicks => {
          const seen = new Array(p.w * p.h).fill(false);
          return {
            clicks,
            powered: S.hackEval(p, clicks, seen),
            seen,
            effective: p.m.map((mask, i) => S.rot4(mask, p.rot[i] + clicks[i])),
          };
        });
        cases.push({
          seed,
          cont,
          lvl,
          stacks,
          pz: p,
          nodeOf: Array.from({ length: stacks }, (_, i) => S.hackNodeOf(p, i)),
          views,
        });
      }
const context = {
  S,
  T,
  G: { sector: 'drift', wrecks: new Map(), peach: null },
  P: { pos: new T.Vector3(), alive: true },
  N: { pid: 'mine' },
  me: { fit: {} },
  PAD: { active: false },
  BK: { hack: 'KeyH', mode: 'KeyT' },
  keyName: v => v,
  padName: v => v,
  BP: {},
  Gcalls: [],
  send: m => context.Gcalls.push(m),
  centerMsg: (title, text) => context.Gcalls.push({ title, text }),
  setT: (node, value) => {
    node.text = value;
  },
  $: id => context.dom[id] || (context.dom[id] = { text: '', className: '' }),
  dom: {},
  topOverlay: () => false,
  overlayOn: () => false,
};
vm.runInNewContext(
  extract(peach, 'function peachFieldAction() {', '\nfunction peachFieldMarkers(') +
    '\n' +
    extract(source, 'function hackTarget() {', '\nfunction myRig()'),
  context,
);
const layout = [
  { id: 3, p: [30, 0, 0], n: 7, own: false, cont: false },
  { id: 4, p: [10, 0, 0], n: 3, own: true, cont: false },
  { id: 5, p: [65, 0, 0], n: 1, own: false, cont: true },
];
context.G.wrecks = new Map(
  layout.map(w => [w.id, { id: w.id, p: new T.Vector3(...w.p), n: w.n, own: w.own, cont: w.cont }]),
);
const browser = [];
for (const row of [
  { x: 0 },
  { x: 0, offer: 22 },
  { x: 0, pocket: 23 },
  { x: 35 },
  { x: 95 },
  { x: 170 },
  { x: 0, dead: true },
]) {
  context.P.pos.set(row.x, 0, 0);
  context.P.alive = !row.dead;
  context.G.peach = row.offer ? { offer: { tag: row.offer } } : row.pocket ? { pocket: { tag: row.pocket } } : null;
  context.Gcalls = [];
  const target = context.hackTarget();
  context.tryHack();
  context.hudMode();
  browser.push({
    row,
    target: target && { id: target.w.id, d: target.d },
    action: JSON.parse(JSON.stringify(context.Gcalls)),
    hint: context.dom['#hackhint'].text,
  });
}
process.stdout.write(
  JSON.stringify({ source: 'shared.js + public/_partB.js + public/_fishart.js executed', cases, browser }) + '\n',
);
