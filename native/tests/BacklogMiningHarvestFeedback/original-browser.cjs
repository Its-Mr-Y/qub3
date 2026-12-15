'use strict';
// Execute the *installed original* vx branch and original ore palette in a
// synthetic in-memory VM. No WebAudio/device, player, server, fixture or save.
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const vm = require('node:vm');
const root = join(__dirname, '../../..');
const partA = readFileSync(join(root, 'public/_partA.js'), 'utf8');
const partB = readFileSync(join(root, 'public/_partB.js'), 'utf8');
const shared = readFileSync(join(root, 'shared.js'), 'utf8');
const color = partA.match(/ORE_HEX = (\{[^}]+\})/);
assert(color && shared.includes('const AST_V = 1.5'), 'original voxel size/palette present');
const begin = partB.indexOf("} else if (k === 'vx') {");
const end = partB.indexOf("} else if (k === 'wk') {", begin);
assert(begin > 0 && end > begin, 'original accepted vx branch present');
const vector = (x = 0, y = 0, z = 0) => ({
  x,
  y,
  z,
  set(a, b, c) {
    this.x = a;
    this.y = b;
    this.z = c;
    return this;
  },
  multiplyScalar(s) {
    this.x *= s;
    this.y *= s;
    this.z *= s;
    return this;
  },
  add(other) {
    this.x += other.x;
    this.y += other.y;
    this.z += other.z;
    return this;
  },
});
const frames = [],
  sounds = [];
const ctx = vm.createContext({
  G: { mined: new Map(), field: [], myId: 44 },
  me: { set: { quality: 'high' } },
  S: { AST_V: 1.5, astRadius() {} },
  astTouch() {},
  _v2: vector(),
  _d: vector(),
  rnd: (a, b) => a + (b - a) * 0.25,
  spawnP: (point, vel, life, size, col, drag) =>
    frames.push({
      point: [point.x, point.y, point.z],
      vel: [vel.x, vel.y, vel.z],
      life,
      size,
      col,
      drag,
    }),
  sfx: cue => sounds.push(cue),
});
vm.runInContext('const ORE_HEX = ' + color[1] + ';', ctx);
vm.runInContext('function cut(e) { const k=e[0]; if (false) {' + partB.slice(begin, end) + '} }', ctx);
function sample(lum, miner, quality = 'high') {
  frames.length = sounds.length = 0;
  ctx.G.mined = new Map();
  ctx.G.field = [{ id: 7, c: vector(11, 22, 33), vox: [2, -2, 1, lum] }];
  ctx.me.set.quality = quality;
  ctx.cut(['vx', 0, 0, miner]);
  return [frames.slice(), sounds.slice()];
}
let [debris, cue] = sample(0, 44);
assert.equal(debris.length, 7);
assert.deepEqual(cue, ['mine']);
assert.deepEqual(debris[0].point, [14, 19, 34.5]);
assert.equal(debris[0].col, 0x9a8f84);
assert.equal(debris[0].drag, 1.5);
for (const p of debris) {
  assert(p.vel.every(n => n >= -9 && n <= 9));
  assert(p.life >= 0.5 && p.life <= 1);
  assert(p.size >= 0.5 && p.size <= 0.9);
}
[debris, cue] = sample(1, 88, 'low');
assert.equal(debris.length, 3);
assert.equal(debris[0].col, 0x5ff7e6);
assert.equal(cue.length, 0, 'remote miner never makes own sound');
[debris, cue] = sample(2, 44);
assert.equal(debris[0].col, 0xff8c33);
assert.deepEqual(cue, ['mineL']);
[debris, cue] = sample(3, 44);
assert.equal(debris[0].col, 0xb45cff);
[debris, cue] = sample(4, 44);
assert.equal(debris[0].col, 0x5ff7e6, 'source fallback for valid hulk material4');
console.log('PASS actual browser vx preimage position/palette/3-7 particles/own mine sound');
