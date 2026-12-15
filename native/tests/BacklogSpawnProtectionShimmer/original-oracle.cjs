'use strict';
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const source = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
function extract(start, end) {
  const a = source.indexOf(start);
  const b = source.indexOf(end, a + start.length);
  assert.ok(a >= 0 && b > a, `missing original source seam ${start}`);
  return source.slice(a, b);
}
const full = extract('  s.prot = info.prot || 0;', '\n  s.mesh = s.capital');
const spawn = extract('    s.prot = e[10] === undefined ? 2.5 : e[10];', '\n    s.alive = true;');
const frame =
  '{' + extract('    const prot = s === P ? P.prot > 0 || P.srvProt : s.prot > 0;', '\n    {\n      const ck =') + '}';
const s = {
  prot: 0,
  protLeft: 0,
  protSpan: 0,
  srvProt: false,
  r: 3,
  hid: false,
  mesh: { visible: true, position: 7 },
  shimmer: {
    visible: false,
    position: { copy: () => {} },
    scale: {
      setScalar(v) {
        s.scale = v;
      },
    },
    material: { opacity: 0 },
  },
};
let ctx = {
  s,
  info: { prot: 10 },
  e: [],
  P: {},
  dt: 0.016,
  G: { t: 0.016 },
  cockpitOn: () => false,
  clamp: (v, low, high) => Math.max(low, Math.min(high, v)),
};
vm.runInNewContext(full, ctx);
assert.equal(s.protLeft, 10);
assert.equal(s.protSpan, 10);
vm.runInNewContext(frame, ctx);
assert.equal(s.shimmer.visible, true);
assert.ok(Math.abs(s.scale - 3 * (4 + 0.25 * Math.sin(0.016 * 9))) < 1e-12);
assert.ok(Math.abs(s.shimmer.material.opacity - ((10 - 0.016) / 10) * (0.3 + 0.12 * Math.sin(0.016 * 13))) < 1e-12);
s.prot = 0;
vm.runInNewContext(frame, ctx);
assert.equal(s.shimmer.visible, false);
ctx.P = s;
s.srvProt = true;
vm.runInNewContext(frame, ctx);
assert.equal(s.shimmer.visible, true);
s.hid = true;
s.mesh.visible = true;
vm.runInNewContext(frame, ctx);
assert.equal(s.shimmer.visible, false);
console.log('PASS actual browser frame formula, independent remote/own flag and hidden geometry');
s.hid = false;
s.mesh.visible = true;
ctx.e = ['sp', 1, 0, 0, 0, 0, 0, 0, 1, 2];
vm.runInNewContext(spawn, ctx);
assert.equal(s.protSpan, 2.5);
ctx.e[10] = 0;
vm.runInNewContext(spawn, ctx);
assert.equal(s.protSpan, 0);
ctx.e[10] = 7;
vm.runInNewContext(spawn, ctx);
assert.equal(s.protLeft, 7);
console.log('PASS actual browser omitted-sp duration defaults2.5; explicit0 and7 retained');
