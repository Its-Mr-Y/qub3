'use strict';
// Execute the actual original browser renderManifest and dock-receipt click logic
// with synthetic DOM facts. No browser, server, account, pointer or external API.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../../..');
const src = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
function segment(start, end) {
  const from = src.indexOf(start);
  const to = src.indexOf(end, from);
  assert.ok(from >= 0 && to > from, `Missing original ${start}`);
  return src.slice(from, to);
}
const elems = new Map();
const $ = key => {
  if (!elems.has(key)) elems.set(key, { textContent: '', hidden: false });
  return elems.get(key);
};
const G = { sector: 'drift', state: 'match', dockReceipt: null };
const P = { alive: true, lo: { hull: 'fighter', wep: 'laser', wep2: 'kinetic', shd: 'adaptive' } };
const me = {
  fit: { gun1: null, gun2: null, tool: 'mlaser2', util: 'armor1', mod: null },
  bait: { item: 'scrap', n: 2 },
  cargo: { scrap: 3, plate: 2 },
  vault: { wreckLead: 1, mineralCase: 1 },
  wreckTrip: false,
};
const actions = [];
const S = require(path.join(root, 'shared.js'))(require(path.join(root, 'node_modules/three')));
const ctx = {
  $,
  G,
  P,
  me,
  S,
  HULLS: S.HULLS,
  WEAPONS: S.WEAPONS,
  SHIELDS: S.SHIELDS,
  inSector: () => G.state === 'match' && !!G.sector,
  dockedAtHub: () => G.sector === 'hub' && P.alive,
  nmItem: k => S.NAMES2[k] || (S.CRAFT[k] && S.CRAFT[k].name) || k,
  show: tab => actions.push('open:' + tab),
  workshopAction: (t, payload) => actions.push(t + ':' + JSON.stringify(payload)),
};
vm.runInNewContext(segment('function renderManifest() {', '\nfunction renderRimReceipt() {'), ctx);
ctx.renderManifest();
assert.equal($('#ship-manifest').hidden, false);
assert.equal($('#manifest-hull').textContent, 'Fighter');
assert.equal(
  $('#manifest-fit').textContent,
  'Pulse Laser · Autocannon · Adaptive Shield · Mining Laser Mk II · Armor Plating I · Scrap × 2',
);
assert.equal($('#manifest-cargo').textContent, 'Scrap × 3 · Ferrite plate × 2');
P.alive = false;
ctx.renderManifest();
assert.equal($('#ship-manifest').hidden, true);
P.alive = true;
me.cargo = {};
ctx.renderManifest();
assert.equal($('#manifest-cargo').textContent, 'Empty');
assert.equal($('#plot-wreck').hidden, false);
me.wreckTrip = true;
ctx.renderManifest();
assert.equal($('#plot-wreck').hidden, true);
console.log(
  'PASS original browser renderManifest active hull, fitted/base, bait, catalog order, Empty, alive and plot',
);
vm.runInNewContext(segment('function renderDockReceipt() {', '\nfunction refreshDockServices() {'), ctx);
G.dockReceipt = { items: { scrap: 3, mineralCase: 1 }, xp: 7, canister: 'mineralCase' };
G.sector = 'hub';
ctx.renderDockReceipt();
assert.equal($('#dock-receipt').hidden, false);
assert.equal($('#receipt-action').textContent, 'Identify Mineral canister');
$('#receipt-action').onclick();
$('#receipt-action').onclick();
assert.deepEqual(actions, ['open:station', 'workshopItem:{"action":"identify","item":"mineralCase"}', 'open:station']);
G.sector = 'drift';
ctx.renderDockReceipt();
assert.equal($('#dock-receipt').hidden, true);
console.log('PASS original dock-only receipt action identifies once then navigates storage, never retries identify');
