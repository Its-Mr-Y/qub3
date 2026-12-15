'use strict';
// Execute the installed original fishMsg/fishCatch and fishing SFX bodies in an
// offline VM. Stubs observe calls only: no audio output/browser/display/server.
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const vm = require('node:vm');
const source = readFileSync(join(__dirname, '../../../public/_partB.js'), 'utf8');
function section(start, end) {
  const a = source.indexOf(start),
    b = source.indexOf(end, a);
  assert(a >= 0 && b > a, `${start} must be present in original`);
  return source.slice(a, b);
}
const sounds = [];
const musicParts = [];
const card = { innerHTML: '', classList: { add() {} } };
const box = vm.createContext({
  S: {
    FISH: {
      common: { r: 'common', n: 'Common', s: 'haven', l: 1, f: '', x: '' },
      rare: { r: 'rare', n: 'Rare', s: 'haven', l: 1, f: '', x: '' },
      legendary: { r: 'legendary', n: 'Legendary', s: 'haven', l: 1, f: '', x: '' },
      junk: { r: 'junk', n: 'Junk', s: 'haven', l: 1, f: '', x: '' },
    },
    SECTORS: { haven: { name: 'Haven' } },
    fishPrice() {
      return 1;
    },
  },
  RARNAME: { common: 'Common', rare: 'Rare', legendary: 'Legendary', junk: 'Junk' },
  RARCOL: { common: '#fff', rare: '#fff', legendary: '#fff', junk: '#fff' },
  G: { fish: null, fcardT: 0 },
  P: null,
  T: {
    Vector3: class {
      constructor(...values) {
        this.values = values;
      }
    },
  },
  performance: { now: () => 1234 },
  sfx: key => sounds.push(key),
  voice: (...args) => musicParts.push(['voice', ...args]),
  noise: (...args) => musicParts.push(['noise', ...args]),
  centerMsg() {},
  bigNote() {},
  fishLine() {},
  fishSprite: () => '',
  esc: s => s,
  $: () => card,
});
vm.runInContext(section('function fishMsg(m) {', '// canvas gauges under the reticle'), box);
vm.runInContext(section('function fishCatch(m) {', 'function fishCardTick()'), box);
vm.runInContext(section('const SFX = {', 'function sfx(k, pos, range = 700)'), box);
const state = (ph, why) => ({ ph, why, b: [0, 0, 0], tn: 0, pg: 0, p: 0, line: null, w: 1 });
box.fishMsg(state('wait'));
box.fishMsg(state('wait'));
box.fishMsg(state('bite'));
box.fishMsg(state('bite'));
box.fishMsg(state('reel'));
box.fishMsg(state('reel'));
box.fishMsg(state(null, 'reel'));
assert.deepEqual(sounds, ['cast', 'bite', 'locked']);
box.fishMsg(state('wait'));
box.fishMsg(state(null, 'snap'));
box.fishMsg(state('wait', 'miss'));
assert.deepEqual(sounds, ['cast', 'bite', 'locked', 'cast', 'snap']);
for (const [id, junk] of [
  ['junk', true],
  ['rare', false],
  ['legendary', false],
  ['common', false],
])
  box.fishCatch({ id, junk, xp: 1, lvl: 0, kept: false, tag: null, first: false });
assert.deepEqual(sounds.slice(-4), ['ui', 'cap', 'cap', 'kill']);
vm.runInContext('SFX.cast(1);SFX.bite(1);SFX.snap(1)', box);
assert.equal(musicParts.length, 6);
assert.equal(musicParts[0][0], 'noise');
assert.deepEqual(musicParts[0].slice(1, 6), [0.3, 0.12, 'bandpass', 900, 2600]);
assert.equal(musicParts[3][6].at, 0.09); // staggered second bite oscillator
assert.deepEqual(musicParts[4].slice(1, 6), [0.12, 0.3, 'highpass', 2500, 6000]);
console.log('PASS original fishMsg/fishCatch transitions, common results and three sound graphs');
