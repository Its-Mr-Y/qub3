'use strict';
// Execute original shared cargoCap/mountHandling/fitBonus and browser baitControls.
// No server/player/display/socket or generated client modification.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../../..');
const T = require(process.env.QUB3_THREE_PATH || path.join(root, 'node_modules/three'));
const S = require(path.join(root, 'shared.js'))(T);
const catalog = JSON.parse(
  fs.readFileSync(path.join(root, 'native/Unity/Assets/Resources/service-catalog.json'), 'utf8'),
);
assert.deepEqual(catalog.XP_AT, S.XP_AT, 'source/Unity XP_AT equality');
assert.equal(catalog.BAIT_CAP, S.BAIT_CAP, 'source/Unity bait cap equality');
assert.deepEqual(catalog.BAITS, S.BAITS, 'source/Unity bait effects equality');
const mountCases = [];
const fits = [{}, { util: 'cargo1' }, { util: 'cargo5', mod: 'sboost1' }];
const xp = [0, S.XP_AT[10] - 1, S.XP_AT[10], S.XP_AT[25] - 1, S.XP_AT[25], S.XP_AT[40] - 1, S.XP_AT[40], S.XP_AT[60]];
for (const [hull, base] of Object.entries(S.CARGO))
  for (const haulingXp of xp)
    for (const hold of ['center', 'racks'])
      for (const winch of ['center', 'port', 'starboard'])
        for (const fit of fits) {
          const layout = { hold, winch };
          const capacity = S.cargoCap(hull, haulingXp, fit, layout);
          const handling = S.mountHandling(hull, layout, capacity);
          mountCases.push({
            hull,
            base,
            haulingXp,
            hold,
            winch,
            fit,
            capacity,
            turn: handling.turn,
            brake: handling.brake,
            turnPercent: Math.round(handling.turn * 100),
            brakePercent: Math.round(handling.brake * 100),
            cargoFactor: S.fitBonus(fit).cargo,
            shieldFactor: S.fitBonus(fit, layout).sh / S.fitBonus(fit).sh,
          });
        }
const market = fs.readFileSync(path.join(root, 'public/_market.js'), 'utf8');
const start = market.indexOf('function baitControls() {');
const end = market.indexOf('function renderPostInventory() {', start);
assert.ok(start >= 0 && end > start, 'original browser baitControls retained');
const elements = {};
let me = {};
let docked = true;
const context = { S, me, $: key => elements[key], postName: key => key, dockedAtHub: () => docked };
const baitControls = vm.runInNewContext(`${market.slice(start, end)}\nbaitControls`, context);
const baitCases = [];
for (const rig of [false, true])
  for (const loaded of [0, 1, 50])
    for (const n of [0, 1, 49, 50, 51, 1.5])
      for (const stock of [0, 1, 50])
        for (const mixed of [false, true])
          for (const atHub of [false, true]) {
            me = {
              fit: { tool: rig ? 'rig1' : null },
              vault: { softBait: stock },
              bait: loaded ? { item: mixed ? 'prismBait' : 'softBait', n: loaded } : null,
            };
            context.me = me;
            docked = atHub;
            for (const key of ['#bait-item', '#bait-n', '#bait-state', '#bait-effect', '#bait-load', '#bait-unload'])
              elements[key] = {};
            elements['#bait-item'].value = 'softBait';
            elements['#bait-n'].valueAsNumber = n;
            baitControls();
            baitCases.push({
              rig,
              loaded,
              n,
              stock,
              mixed,
              atHub,
              load: !elements['#bait-load'].disabled,
              unload: !elements['#bait-unload'].disabled,
            });
          }
process.stdout.write(
  JSON.stringify({
    source: 'shared.js cargoCap/mountHandling/fitBonus and public/_market.js baitControls',
    baseCargo: S.CARGO,
    xpAt: S.XP_AT,
    baitCap: S.BAIT_CAP,
    baitEffects: Object.fromEntries(Object.entries(S.BAITS).map(([k, v]) => [k, v.effect])),
    mountCases,
    baitCases,
  }) + '\n',
);
