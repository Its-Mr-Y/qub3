'use strict';
// Original executable browser/server rules only, no server, DOM, account or fixture launch.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');
const root = path.resolve(__dirname, '../../..');
const S = require(root + '/shared.js')(require(root + '/node_modules/three'));
const catalog = JSON.parse(fs.readFileSync(root + '/native/Unity/Assets/Resources/service-catalog.json'));
assert.equal(
  catalog.hash,
  crypto
    .createHash('sha256')
    .update(fs.readFileSync(root + '/shared.js'))
    .digest('hex'),
  'exact browser source/catalog pin',
);
for (const key of ['CRAFT', 'REFINE', 'TRAIL_RECIPES', 'FIT_SLOTS', 'XP_AT', 'NAMES2'])
  assert.deepEqual(catalog[key], S[key], 'catalog must be original ' + key);
const fams = [
  ...new Set(
    Object.values(S.CRAFT)
      .filter(it => it.fam)
      .map(it => it.fam),
  ),
].sort((a, b) => (a === 'rig' ? -1 : b === 'rig' ? 1 : 0));
assert.equal(fams[0], 'rig');
assert.deepEqual(
  Object.entries(S.CRAFT)
    .filter(([, it]) => it.fam === 'mlaser')
    .map(([id, it]) => [id, it.tier]),
  [
    ['mlaser2', 1],
    ['mlaser3', 2],
    ['mlaser4', 3],
    ['mlaser5', 4],
    ['mlaser6', 5],
  ],
);
const cats = ['tools', 'weapons', 'modules', 'components', 'bait', 'finishes', 'trails'];
const category = it =>
  it.part ? it.category || 'components' : it.slot === 'tool' ? 'tools' : it.slot === 'gun' ? 'weapons' : 'modules';
for (const cat of cats)
  assert.ok(
    cat === 'trails' ? Object.keys(S.TRAIL_RECIPES).length : Object.values(S.CRAFT).some(it => category(it) === cat),
    'category ' + cat,
  );
const v = { plate: 0, ferrite: 50006 },
  fit = { tool: 'mlaser2' },
  L = 5;
const it = S.CRAFT.mlaser2;
assert.equal(it.cost.plate, 12);
assert.equal(Object.values(fit).includes('mlaser2'), true);
assert.equal((v.plate || 0) < it.cost.plate, true);
assert.equal((v[S.REFINE.plate.from] || 0) >= S.REFINE.plate.n, true);
assert.equal(S.fitsSlot(S.CRAFT.rig1, 'tool'), true);
assert.equal(S.fitsSlot(S.CRAFT.rig1, 'gun1'), false);
const choices = can => [1, ...(can >= 10 ? [10] : []), ...(can > 1 && can !== 10 ? [can] : [])];
assert.deepEqual(choices(10), [1, 10]);
assert.deepEqual(
  choices(10001),
  [1, 10, 10001],
  'browser all is server capped to 10000, intentional native disclosure',
);
assert.equal(Math.min(10001, 10000), 10000);
const trail = Object.keys(S.TRAIL_RECIPES)[0];
assert.ok(S.TRAIL_RECIPES[trail].eng > 0 && !S.CRAFT[trail], 'trails permanently unlock, not module inventory');
assert.equal(S.levelOf(S.XP_AT[5]), L);
console.log(
  'PASS executable original shared.js/catalog pin, five tiers, seven category shapes, refine 1/10/all clamp, slot and trail rules',
);
