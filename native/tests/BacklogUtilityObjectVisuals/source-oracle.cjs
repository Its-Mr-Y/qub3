'use strict';
// Execute only the audited original objSnap method in a pure VM; no server/fixture or account.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm');
const assert = require('node:assert/strict');
const repo = path.resolve(__dirname, '../../..');
const server = fs.readFileSync(path.join(repo, 'server.js'), 'utf8');
const start = server.indexOf('  objSnap(t) {');
const end = server.indexOf('  // ---------- Engineer turrets', start);
assert(start > 0 && end > start);
const original = server
  .slice(start, end)
  .trim()
  .replace(/^objSnap\(t\)/, 'function objSnap(t)');
const S = { WL_HP: 1200, RC_HP: 150, MN_VIS: 80 };
const source = vm.runInNewContext(`(${original})`, {
  S,
  v3: p => [p.x, p.y, p.z],
  r2: n => Math.round(n * 100) / 100,
  r4: n => Math.round(n * 10000) / 10000,
});
const p = (x, y = 0, z = 0) => ({
  x,
  y,
  z,
  distanceTo(v) {
    return Math.hypot(x - v.x, y - v.y, z - v.z);
  },
});
const ships = [
  { id: 11, alive: true, decoy: false, team: 2, lo: { hull: 'sapper' }, pos: p(0), thTo: { id: 12 } },
  { id: 12, alive: true, decoy: false, team: 4, lo: { hull: 'fighter' }, pos: p(1000) },
];
const objects = [
  { k: 'w', id: 7, p: p(1, 2, 3), n: p(0, 0, 1), u: p(0, 1, 0), team: 4, hp: 600 },
  { k: 'b', id: 7, p: p(4, 5, 6), team: 2, hp: 90 },
  { k: 'm', id: 7, p: p(400), team: 4, rev: { 2: 0, 4: 0 }, arm: 0 },
  { k: 'm', id: 8, p: p(50), team: 4, rev: { 2: 0, 4: 0 }, arm: 9 },
  { k: 'm', id: 9, p: p(500), team: 2, rev: { 2: 0, 4: 0 }, arm: 0 },
];
const state = { ships, objs: objects, t: 100 };
const ally = JSON.parse(JSON.stringify(source.call(state, 2)));
assert.deepEqual(ally, [
  ['t', 11, 12],
  ['w', 7, 1, 2, 3, 0, 0, 1, 0, 1, 0, 4, 0.5],
  ['b', 7, 4, 5, 6, 2, 0.6],
  ['m', 8, 50, 0, 0, 4, 0],
  ['m', 9, 500, 0, 0, 2, 1],
]);
const enemy = JSON.parse(JSON.stringify(source.call(state, 4)));
assert(enemy.some(row => row[0] === 'm' && row[1] === 7));
assert(!enemy.some(row => row[0] === 'm' && row[1] === 9));
objects[2].rev[2] = 101;
assert(source.call(state, 2).some(row => row[0] === 'm' && row[1] === 7));
ships[0].alive = false;
assert(!source.call(state, 2).some(row => row[0] === 't'));
const native = require(path.join(repo, 'native-protocol.cjs'));
const ob = ally;
const snap = { t: 's', ts: 123456, s: [[11, 0, 0, 0]], ob };
const encoded = native.actorSnapshot(
  snap,
  [{ id: 11, mount: {}, st: { hp: 300, sh: 100 } }],
  { minor: 3, features: ['sector-travel'] },
  {},
);
assert(encoded !== snap && encoded.ob === ob && JSON.stringify(encoded.ob) === JSON.stringify(ally));
assert.equal(encoded.s[0].length, 5);
console.log('PASS source-executed objSnap team/proximity/reveal/tether and native actorSnapshot ob preservation');
