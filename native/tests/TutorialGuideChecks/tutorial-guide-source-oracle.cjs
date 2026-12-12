'use strict';
// Execute the exact original firstOuting and havenGuidance function bodies, never a rewritten oracle.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../../..');
const THREE = require(process.env.QUB3_THREE || path.join(process.env.C, 'node_modules/three'));
const S = require(path.join(root, 'shared.js'))(THREE);
const text = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const first = text.slice(text.indexOf('function firstOuting() {'), text.indexOf('\nfunction renderJourney()'));
if (!first.startsWith('function firstOuting() {') || !first.endsWith('}'))
  throw Error('Original firstOuting extraction failed');
const route = text.slice(text.indexOf('function havenGuidance() {'), text.indexOf('\n// radar:'));
if (!route.startsWith('function havenGuidance() {') || !route.endsWith('}'))
  throw Error('Original havenGuidance extraction failed');
function evaluate(profile, sector) {
  const ctx = { S, me: profile, G: { sector }, keyName: key => key, BK: { thrUp: 'W', boost: 'Shift', mode: 'T' } };
  return vm.runInNewContext(first + '\nfirstOuting()', ctx);
}
const basic = {
  cargo: {},
  vault: {},
  fit: { tool: null },
  flog: {},
  project: { selected: null, done: false, count: {} },
  tutDone: false,
  named: true,
  tutOffer: false,
};
const cases = [
  ['start-hub', {}, 'hub'],
  ['start-haven', {}, 'haven'],
  ['ore-partial', { cargo: { ferrite: 4 } }, 'haven'],
  ['home-gate', { cargo: { ferrite: 10 } }, 'haven'],
  ['home-hub', { vault: { ferrite: 7 }, cargo: { ferrite: 3 } }, 'hub'],
  ['refine-two', { vault: { ferrite: 10 } }, 'hub'],
  ['refine-one', { vault: { plate: 1, ferrite: 5 } }, 'hub'],
  ['craft', { vault: { plate: 2 } }, 'hub'],
  ['fit', { vault: { rig1: 1 } }, 'hub'],
  ['fish-route', { fit: { tool: 'rig1' } }, 'hub'],
  ['fish-haven', { fit: { tool: 'rig5' } }, 'haven'],
  ['caught-license', { flog: { haven_crumbpod: 1 } }, 'hub'],
  ['caught-done', { flog: { rim_farwake: 2 }, project: { selected: null, done: true, count: {} } }, 'rim'],
  [
    'pinned-collector',
    { project: { selected: 'collector', done: false, count: { crafted: 1, fitted: 0, fish: 2 } } },
    'haven',
  ],
  ['pinned-salvager', { project: { selected: 'salvager', done: false, count: { hacks: 1, salvage: 4 } } }, 'drift'],
  ['pinned-arena', { project: { selected: 'arena', done: false, count: { arena: 1 } } }, 'hub'],
  ['fish-junk-only', { flog: { junk_rim_canister: 2 } }, 'haven'],
];
const results = cases.map(([name, overrides, sector]) => {
  const profile = { ...basic, ...overrides };
  return { name, profile, sector, expected: evaluate(profile, sector) };
});
const routeCases = [];
for (const x of [-100, 100]) {
  const G = { sector: 'hub', havenRouteSide: null, havenRouteStep: 0 };
  const P = { alive: true, pos: new THREE.Vector3(x, 60, 400) };
  const ctx = { S, G, P, T: THREE, firstOuting: () => ({ destination: 'haven' }) };
  vm.runInNewContext(route + '\nthis.run=havenGuidance', ctx);
  for (const [name, pos] of [
    ['start', [x, 60, 400]],
    ['outer', [x < 0 ? -850 : 850, 180, 400]],
    ['along', [x < 0 ? -850 : 850, 180, -850]],
    ['gate', [0, 160, -2450]],
  ]) {
    P.pos.set(...pos);
    const h = ctx.run();
    routeCases.push({
      name: (x < 0 ? 'left-' : 'right-') + name,
      pos,
      expected: { p: h.p.toArray(), step: h.step, distance: h.distance, label: h.label },
      side: x,
    });
  }
}
const out = {
  source: 'public/_partB.js original functions + shared.js runtime',
  species: S.FISH_KEYS,
  cases: results,
  routeCases,
};
const dest = process.argv[2];
if (!dest) throw Error('Expected output JSON');
fs.writeFileSync(dest, JSON.stringify(out, null, 2) + '\n');
console.log(
  `Executed original firstOuting: ${results.length} scenarios; havenGuidance: ${routeCases.length} states; species ${S.FISH_KEYS.length}`,
);
