'use strict';
// Execute the installed original nearbyEngineUpd/stopNearbyEngine, not a rewritten
// specification. Mock WebAudio nodes only; no browser/display/audio device/network.
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const source = readFileSync(join(__dirname, '../../../public/_partB.js'), 'utf8');
const begin = source.indexOf('const nearbyEngines = new Map();');
const end = source.indexOf('function engineOn()', begin);
assert(begin >= 0 && end > begin, 'original browser engine functions present');
const makeParam = () => ({
  value: 0,
  targets: [],
  setTargetAtTime(value, time, tau) {
    this.targets.push([value, time, tau]);
  },
});
const makeNode = () => ({
  gain: makeParam(),
  frequency: makeParam(),
  pan: makeParam(),
  type: '',
  connect() {},
  disconnect() {},
  start() {},
  stop(time) {
    this.stoppedAt = time;
  },
});
const vec = (x, y = 0, z = 0) => ({
  x,
  y,
  z,
  distanceTo(other) {
    return Math.hypot(x - other.x, y - other.y, z - other.z);
  },
  distanceToSquared(other) {
    return (x - other.x) ** 2 + (y - other.y) ** 2 + (z - other.z) ** 2;
  },
  length() {
    return Math.hypot(x, y, z);
  },
});
const trans = {
  x: 0,
  y: 0,
  z: 0,
  subVectors(a, b) {
    this.x = a.x - b.x;
    this.y = a.y - b.y;
    this.z = a.z - b.z;
    return this;
  },
  applyQuaternion() {
    return this;
  },
};
const context = vm.createContext({
  AC: {
    currentTime: 100,
    createOscillator: makeNode,
    createBiquadFilter: makeNode,
    createGain: makeNode,
    createStereoPanner: makeNode,
  },
  ENGB: {},
  G: { ships: [] },
  _v: trans,
  _qa: {
    copy() {
      return this;
    },
    invert() {
      return this;
    },
  },
  clamp: (n, lo, hi) => Math.max(lo, Math.min(hi, n)),
});
vm.runInContext(source.slice(begin, end), context, { filename: 'public/_partB.js:nearby' });
const player = { id: 99, pos: vec(0), q: {} };
context.P = player;
const craft = (id, x, extra = {}) => ({
  id,
  pos: vec(x),
  vel: vec(50),
  alive: true,
  hid: false,
  engineOff: false,
  ckT: 0,
  boosting: false,
  ...extra,
});
context.G.ships = [
  player,
  ...Array.from({ length: 10 }, (_, i) => craft(10 - i, (10 - i) * 10)),
  craft(11, 220),
  craft(12, -100, { hid: true }),
  craft(13, 1, { ckT: 1 }),
  craft(14, 1, { alive: false }),
  craft(15, 1, { engineOff: true }),
];
vm.runInContext('nearbyEngineUpd()', context);
const keys = Array.from(vm.runInContext('nearbyEngines.keys()', context));
assert.deepEqual(keys, [1, 2, 3, 4, 5, 6, 7, 8], 'strict 220m and eight nearest');
const entry = vm.runInContext('nearbyEngines.get(1)', context);
assert.equal(entry.o.type, 'sawtooth');
assert.equal(entry.f.type, 'lowpass');
assert.deepEqual(entry.o.frequency.targets[0], [56, 100, 0.1]);
assert.deepEqual(entry.f.frequency.targets[0], [300, 100, 0.1]);
assert(Math.abs(entry.g.gain.targets[0][0] - 0.028 * (1 - 10 / 220) ** 2) < 1e-12);
assert.deepEqual(entry.pan.pan.targets[0], [1, 100, 0.1]);
context.G.ships = [player, craft(21, -110, { boosting: true })];
vm.runInContext('nearbyEngineUpd()', context);
const boosted = vm.runInContext('nearbyEngines.get(21)', context);
assert.deepEqual(boosted.o.frequency.targets[0], [86, 100, 0.1]);
assert.deepEqual(boosted.f.frequency.targets[0], [700, 100, 0.1]);
assert.equal(boosted.pan.pan.targets[0][0], -1);
assert.equal(entry.g.gain.targets.at(-1)[0], 0, 'original engine retires removed voice');
assert.equal(entry.g.gain.targets.at(-1)[2], 0.025);
assert.equal(entry.o.stoppedAt, 100.12);
console.log('PASS original browser nearby voice cap/cutoff/boost/pan/retire controls');
