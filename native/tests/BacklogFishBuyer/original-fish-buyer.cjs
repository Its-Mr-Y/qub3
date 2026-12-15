'use strict';
// Original browser renderer and shared fishPrice on synthetic local profiles only.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const S = require(path.join(root, 'shared.js'))(require('three'));
const source = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const body = source.slice(
  source.indexOf('function renderFishMarket(v, esc) {'),
  source.indexOf('// the fish log,', source.indexOf('function renderFishMarket(v, esc) {')),
);
const box = { innerHTML: '' };
const context = {
  S,
  me: { credits: 445 },
  RARCOL: { common: '#d9e4ea', uncommon: '#69ed9b', rare: '#5fb8ff', legendary: '#ffb84d' },
  fishSprite: () => '<sprite>',
  $: () => box,
  Math,
};
vm.runInNewContext(body, context);
assert.equal(S.FISH_KEYS.length, 36);
const have = { [S.FISH_KEYS[0]]: 2, [S.FISH_KEYS[1]]: 3, junk_split_shroud: 12, unknown_key: 500 };
vm.runInNewContext('renderFishMarket(v, esc)', { ...context, v: have, esc: s => s });
let markup = box.innerHTML;
assert.match(markup, /Buyer pays 40% of reference value · 445 credits/);
assert.ok(
  markup.indexOf('data-sell="' + S.FISH_KEYS[0]) < markup.indexOf('data-sell="' + S.FISH_KEYS[1]),
  'source FISH_KEYS order',
);
assert.match(markup, new RegExp('data-sell="' + S.FISH_KEYS[0] + '" data-n="1"'));
assert.match(markup, new RegExp('data-sell="' + S.FISH_KEYS[0] + '" data-n="2"'));
assert.match(
  markup,
  new RegExp('Everything.*' + (2 * S.fishPrice(S.FISH_KEYS[0]) + 3 * S.fishPrice(S.FISH_KEYS[1])) + ' cr'),
);
assert.match(markup, /data-sell="all"/);
assert.doesNotMatch(markup, /data-sell="junk_|data-sell="unknown_key"/);
vm.runInNewContext('renderFishMarket(v, esc)', { ...context, v: { junk_split_shroud: 3 }, esc: s => s });
assert.match(box.innerHTML, /Fit a Fishing Rig from the Craft tab.*unload your catch here/);
const all = Object.fromEntries(S.FISH_KEYS.map(key => [key, 1]));
vm.runInNewContext('renderFishMarket(v, esc)', { ...context, v: all, esc: s => s });
assert.equal((box.innerHTML.match(/data-n="1"/g) || []).length, 72, '36 sell1 + 36 all(1)');
assert.equal(S.fishPrice('junk_split_shroud'), 0);
console.log('ORIGINAL FISH BUYER: 36 species, source order/price, Sell1/All/SellAll, junk/empty PASS');
