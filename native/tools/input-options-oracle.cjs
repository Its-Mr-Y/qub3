'use strict';
// Execute actual original ACTIONS and source pad curves in isolated JS; no browser, Unity or service.
const fs = require('node:fs'),
  vm = require('node:vm'),
  path = require('node:path'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const a = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8'),
  c = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
console.log('original _partA sha256 ' + crypto.createHash('sha256').update(a).digest('hex'));
console.log('original _partC sha256 ' + crypto.createHash('sha256').update(c).digest('hex'));
const cut = (s, x, y) => {
  let i = s.indexOf(x),
    j = s.indexOf(y, i + x.length);
  assert(i >= 0 && j > i, x);
  return s.slice(i, j);
};
const actions = vm.runInNewContext(
  cut(c, 'const ACTIONS = [', 'const PADNAMES = [') + '\nACTIONS',
  {},
  { timeout: 1000 },
);
assert.equal(actions.length, 26);
const block = cut(a, 'me.set = Object.assign(', '\n  me.set || {},');
const defaults = vm.runInNewContext(
  '(' + block.slice(block.indexOf('{'), block.lastIndexOf('},') + 1) + ')',
  { me: { set: null } },
  { timeout: 1000 },
);
assert.deepEqual(
  [
    defaults.sens,
    defaults.inv,
    defaults.padSens,
    defaults.padDead,
    defaults.padInv,
    defaults.padSwap,
    defaults.showControls,
  ],
  [1, false, 1, 0.15, false, false, true],
);
const source = vm.runInNewContext(
  cut(c, 'function dead(x, y) {', 'function pollPad(dt) {') + '\ndead',
  { me: { set: { padDead: 0.25 } } },
  { timeout: 1000 },
);
const [x, y] = source(0.6, 0.4);
const m = Math.hypot(0.6, 0.4),
  scale = Math.min(1, (m - 0.25) / 0.75) ** 1.5 / m;
assert(Math.abs(x - 0.6 * scale) < 1e-14 && Math.abs(y - 0.4 * scale) < 1e-14);
const pad = vm.runInNewContext(
  cut(c, 'function padDown(binding, buttons) {', 'const moveStick =') + '\n({padDown,padHeld,padBindingEdge})',
  { PAD: { b: Array(17).fill(false), prev: Array(17).fill(false), used: new Set() } },
  { timeout: 1000 },
);
assert.equal(
  pad.padDown(
    [8, 12],
    Array.from({ length: 17 }, (_, i) => i === 8 || i === 12),
  ),
  true,
);
// Failed semantic variants must be rejected by source-derived assertions.
assert.throws(() =>
  assert.deepEqual(
    actions.map(x => x[2]).map((v, i) => (i === 19 ? 'KeyY' : v)),
    actions.map(x => x[2]),
  ),
);
assert.throws(() => assert.equal(0.35, defaults.padDead));
assert.throws(() => assert.equal(-y, y));
const raw = actions.map(x => x[2]).join('|');
const buttons = actions.map(x => (x[3] == null ? '' : Array.isArray(x[3]) ? x[3].join('+') : String(x[3]))).join('|');
const dotnet = process.env.QUB3_DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet';
const [aimX, aimY] = source(0.6, 0.4),
  [strafe, throttle] = source(-0.8, 0.2);
let px = aimX * 1.7,
  py = aimY * -1.7;
let mag = Math.hypot(px, py);
if (mag > 1) {
  px /= mag;
  py /= mag;
}
const run = spawnSync(
  dotnet,
  [
    'run',
    '--project',
    path.join(root, 'native/tests/InputOptionsChecks/InputOptionsChecks.csproj'),
    '--',
    raw,
    buttons,
    px.toString(),
    py.toString(),
    strafe.toString(),
    throttle.toString(),
  ],
  { encoding: 'utf8', timeout: 60000 },
);
assert.equal(run.status, 0, run.stderr + '\n' + run.stdout);
process.stdout.write(run.stdout);
console.log('original browser ACTIONS/defaults/dead function executed; compiled native model PASS');
