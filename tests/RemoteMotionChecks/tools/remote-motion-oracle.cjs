'use strict';
// Execute the immutable browser interpolator; never translate its arithmetic into JS test code.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const root = process.env.QUB3_SOURCE || path.resolve(__dirname, '../../..');
const pinned = {
  'shared.js': '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa',
  'public/_client.js': 'be66a7f0329675db58060c17a810684ff9f2b1ea7f36320dee4f9257648e11e5',
  'node_modules/three/package.json': '87f2c99a8718e5fdd6f5e51427fde52c6075f2f698ddf8f7b4e162882df93940',
};
const { current, admit, unchanged } = require('../../../native/tools/source-admission.cjs');
for (const [name, hash] of Object.entries(pinned)) admit(root, name, hash);
const T = require(path.join(root, 'node_modules/three'));
const browser = fs.readFileSync(path.join(root, 'public/_client.js'), 'utf8');
const start = browser.indexOf('function interp(s, rt) {');
const end = browser.indexOf('function update(dt) {', start);
assert(start >= 0 && end > start, 'Original interp source boundaries changed');
unchanged('remote interpolation', browser.slice(start, end));
const interp = vm.runInNewContext('(' + browser.slice(start, end).trim() + ')', {
  clamp: (n, lo, hi) => Math.max(lo, Math.min(hi, n)),
  lerp: (a, b, t) => a + (b - a) * t,
  _qa: new T.Quaternion(),
  _qb: new T.Quaternion(),
});
const q = (x, y, z, w) => [x, y, z, w];
const row = (ts, x, v, rot = q(0, 0, 0, 1)) => ({ ts, p: [x, x / 7, -200 + x / 11], v: [v, -v / 4, v / 3], q: rot });
const A = row(200000.37, 100, 20);
const B = row(200200.37, 140, 40, q(0, 0, Math.SQRT1_2, Math.SQRT1_2));
const C = row(200400.37, 180, 60, q(0, 0, -Math.SQRT1_2, -Math.SQRT1_2));
// Arrival-order timestamp disorder, duplicate times, unnormalized and near-r187 cutoff quaternions.
const scenarios = [
  ['before-first', [A, B], 199000.37],
  ['at-first', [A, B], 200000.37],
  ['interior-unrounded', [A, B], 200100.37],
  ['at-last', [A, B], 200200.37],
  ['extrapolate-100ms', [A, B], 200300.37],
  ['extrapolate-cap-250ms', [A, B], 201200.37],
  ['one-sample', [A], 200150.37],
  ['arrival-disorder', [A, row(200300.37, 155, 55), row(200100.37, 125, 25), B], 200160.37],
  ['duplicate-timestamp', [A, row(200200.37, 150, 10), B], 200100.37],
  ['antipodal', [A, C], 200200.37],
  ['r187-cutoff-equal', [row(1, 2, 3, q(0, 0, 0, 1)), row(101, 5, 6, q(Math.sqrt(1 - 0.9995 ** 2), 0, 0, 0.9995))], 51],
  ['r187-cutoff-below', [row(1, 2, 3), row(101, 5, 6, q(Math.sqrt(1 - 0.999499 ** 2), 0, 0, 0.999499))], 51],
  ['r187-nonunit-lerp', [row(1, 2, 3, q(0, 0, 0, 2)), row(101, 5, 6, q(0, 0, 0, 2))], 51],
  ['r187-nonunit-endpoint', [row(1, 2, 3, q(0, 0, 0, 2)), row(101, 5, 6, q(0, 0, 0, 2))], 1],
  ['long-buffer-arrival-order', Array.from({ length: 16 }, (_, i) => row(1000 + i * 70, i * 5, i * 2)), 1500],
];
const cases = scenarios.map(([name, buf, rt]) => {
  const ship = { buf, pos: new T.Vector3(), vel: new T.Vector3(), q: new T.Quaternion() };
  interp(ship, rt);
  return { name, rt, buf, expected: { p: ship.pos.toArray(), v: ship.vel.toArray(), q: ship.q.toArray() } };
});
// Original fly/collision/skill implementation and original browser command/replay ordering.
const S = require(path.join(root, 'shared.js'))(T);
const applyStart = browser.indexOf('function applyCmd(s, c, replay) {');
const applyEnd = browser.indexOf('// authoritative state from the server:', applyStart);
assert(applyStart >= 0 && applyEnd > applyStart, 'Original applyCmd source boundaries changed');
const applyCmd = vm.runInNewContext('(' + browser.slice(applyStart, applyEnd).trim() + ')', {
  S,
  STEP: S.STEP,
  rocks: [],
  G: { sector: null, bound: S.ARENA },
  ARENA: S.ARENA,
});
const skill = [0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 9];
function create() {
  const s = S.newShip({ lo: { ...S.DEFLO, hull: 'fighter' }, up: {}, human: {}, alive: true, hub: true, free: 0 });
  s.pos.set(0, 50, 0);
  s.vel.set(0, 0, 0);
  s.av.set(0, 0, 0);
  s.boostE = 0.8;
  s.boostCooldown = 0;
  s.thr = 0;
  s.gearDown = false;
  s.engineOff = false;
  S.skillReset(s);
  S.setSkillState(s, skill);
  return s;
}
const actor = {
  id: 9,
  pos: new T.Vector3(),
  vel: new T.Vector3(),
  q: new T.Quaternion(),
  buf: [
    { ts: 200000.37, p: [100, 50, -100], v: [20, 0, 0], q: [0, 0, 0, 1] },
    { ts: 200200.37, p: [140, 50, -100], v: [40, 0, 0], q: [0, 0, 0, 1] },
  ],
};
const byId = new Map([[9, actor]]);
const lookupStart = browser.indexOf('P.thBy = P.thById ? G.byId.get(P.thById) || null : null;');
const lookupEnd = browser.indexOf('G.lockedBy = m.lk || [];', lookupStart);
assert(lookupStart >= 0 && lookupEnd > lookupStart, 'Original owner lookup source boundaries changed');
const lookup = vm.runInNewContext('(function(P,G){' + browser.slice(lookupStart, lookupEnd) + '})');
let player = create();
const initial = {
  p: player.pos.toArray(),
  v: player.vel.toArray(),
  av: player.av.toArray(),
  q: player.q.toArray(),
  speed: player.st.spd,
  turn: player.st.turn,
  radius: player.r,
  landing: S.landingHeight(player.lo),
  be: player.boostE,
  sk: skill,
};
const outputs = [];
function step(tag, n) {
  applyCmd(player, [n, 0, 0, 0, 0, 0, 0.6, false, 0], true);
  outputs.push({ tag, p: player.pos.toArray(), v: player.vel.toArray() });
}
interp(actor, 200100.37);
lookup(player, { byId });
step('forward1', 1);
step('forward2', 2);
player = create();
lookup(player, { byId });
step('replay1', 1);
step('replay2', 2);
actor.buf.push({ ts: 200400.37, p: [180, 50, -100], v: [60, 0, 0], q: [0, 0, 0, 1] });
interp(actor, 200300.37);
lookup(player, { byId });
step('moving3', 3);
const tether = { initial, outputs, firstOwner: [120, 50, -100], movingOwner: [160, 50, -100] };
const result = {
  note: 'Original immutable browser interp, lookup, applyCmd and shared.js + Three r187',
  source: pinned,
  cases,
  tether,
};
const fixture = path.resolve(__dirname, '../../../native/fixtures/remote-motion-parity.json');
if (process.argv.some((arg, i) => i > 1 && arg !== '--current'))
  throw Error('No write/update switch: review a new oracle stdout explicitly');
const expected = JSON.parse(fs.readFileSync(fixture, 'utf8'));
if (current) {
  // Historical attribution is immutable metadata, not a claim that current bytes are old.
  assert.deepEqual(expected.source, pinned);
  assert.deepEqual(
    { cases: expected.cases, tether: expected.tether },
    JSON.parse(JSON.stringify({ cases, tether })),
    'Current execution differs from frozen historical motion outputs',
  );
} else {
  assert.deepEqual(
    expected,
    JSON.parse(JSON.stringify(result)),
    'Recorded fixture differs from executed original source',
  );
}
console.log(
  `PASS ${current ? 'current source vs frozen' : 'original source'} oracle: ${cases.length} cases; recorded fixture unchanged`,
);
