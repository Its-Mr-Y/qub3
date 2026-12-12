'use strict';
// Executes the live source function itself. All surrounding objects are synthetic local stubs.
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const source = path.resolve(__dirname, '../..');
const browser = fs.readFileSync(path.join(source, 'public/_partB.js'), 'utf8');
const start = browser.indexOf('const THROTTLE_STOP_HOLD_MS = 250;\nfunction setFlightThrottle(s, dt) {');
const end = browser.indexOf('\nfunction playerCtl(s, dt) {', start);
if (start < 0 || end < 0) throw Error('Original throttle source layout changed: review extraction');
const shared = fs.readFileSync(path.join(source, 'shared.js'), 'utf8');
if (!/THR_MIN = -0\.45\b/.test(shared) || !/const THROTTLE_STOP_SPEED = 10\b/.test(shared))
  throw Error('Original shared throttle bounds changed: review fixture constants');
let clock = 0,
  speed = 0;
const K = { throttleUpPress: false, throttleDownPress: false };
const G = { engineOff: false };
const PAD = { ly: 0 };
const held = { thrUp: false, thrDown: false, brake: false };
const context = {
  K,
  G,
  PAD,
  S: { THR_MIN: -0.45, THROTTLE_STOP_SPEED: 10 },
  performance: { now: () => clock },
  act: k => held[k],
  clamp: (x, lo, hi) => Math.max(lo, Math.min(hi, x)),
  fwdOf: (_s, f) => f,
  _f: {},
};
vm.createContext(context);
vm.runInContext(browser.slice(start, end) + '\nthis.originalThrottle = setFlightThrottle;', context, {
  filename: 'public/_partB.js:2737-2776',
});
const lines = [
  'case\tstep\tdt\tms\tspeed\tinitialThr\tup\tdown\tupPress\tdownPress\tly\tengineOff\tbrake\tthr\tstopDir\tstopUntilMs\tstopReturn\tpressCleared',
];
function run(name, initialThr, steps) {
  const s = { thr: initialThr, vel: { dot: () => speed }, throttleStopDir: 0, throttleStopUntil: 0 };
  steps.forEach((a, i) => {
    const [dt, ms, v, up, down, upPress, downPress, ly, engineOff, brake] = a;
    clock = ms;
    speed = v;
    held.thrUp = !!up;
    held.thrDown = !!down;
    held.brake = !!brake;
    K.throttleUpPress = !!upPress;
    K.throttleDownPress = !!downPress;
    PAD.ly = ly;
    G.engineOff = !!engineOff;
    const ret = context.originalThrottle(s, dt);
    const fields = [
      name,
      i,
      dt,
      ms,
      v,
      initialThr,
      +!!up,
      +!!down,
      +!!upPress,
      +!!downPress,
      ly,
      +!!engineOff,
      +!!brake,
      s.thr,
      s.throttleStopDir,
      s.throttleStopUntil,
      +ret,
      +(!K.throttleUpPress && !K.throttleDownPress),
    ];
    lines.push(fields.join('\t'));
  });
}
const sequence = (n, make) => Array.from({ length: n }, (_, i) => make(i));
run('forward-and-reverse-cross', 0.08, [
  [0.1, 0, 14, 0, 1, 0, 1, 0, 0, 0],
  [0.04, 40, 14, 0, 1, 0, 0, 0, 0, 0],
  [0.04, 200, 14, 0, 1, 0, 0, 0, 0, 0],
  [0.04, 250, 14, 0, 1, 0, 0, 0, 0, 0],
  [0.3, 260, 14, 0, 1, 0, 0, 0, 0, 0],
  [0.5, 560, 14, 1, 0, 1, 0, 0, 0, 0],
  [0.02, 600, 14, 1, 0, 0, 0, 0, 0, 0],
  [0.02, 850, 14, 1, 0, 0, 0, 0, 0, 0],
]);
run('low-speed-motion-press-v-hold', 0, [
  [0.016, 0, -2, 1, 0, 0, 0, 0, 0, 0],
  [0.016, 10, -2, 0, 0, 0, 0, 0, 0, 0],
  [0.016, 20, -2, 1, 0, 1, 0, 0, 0, 0],
  [0.016, 100, -2, 1, 0, 0, 0, 0, 0, 0],
  [0.016, 270, -2, 1, 0, 0, 0, 0, 0, 0],
]);
run('low-speed-opposed-throttle', -0.2, [
  [0.016, 0, -9.99, 1, 0, 0, 0, 0, 0, 0],
  [0.016, 240, -9.99, 1, 0, 0, 0, 0, 0, 0],
  [0.016, 251, -9.99, 1, 0, 0, 0, 0, 0, 0],
]);
run('engine-brake-neutral', -0.3, [
  [0.016, 0, 1, 1, 0, 1, 0, 0, 1, 0],
  [0.016, 20, 1, 1, 0, 0, 0, 0, 0, 0],
  [0.016, 50, 1, 1, 0, 0, 0, 0, 0, 1],
  [0.016, 70, 1, 0, 0, 0, 0, 0, 0, 0],
  [0.016, 90, 1, 0, 1, 0, 1, 0, 0, 0],
  [0.016, 100, 1, 0, 1, 0, 0, 0, 0, 0],
]);
run('stick-and-key-combination', 0, [
  [0.1, 0, 12, 0, 0, 0, 0, -0.7, 0, 0],
  [0.1, 100, 12, 1, 0, 0, 0, -0.7, 0, 0],
  [0.1, 200, 12, 1, 1, 0, 0, 0.4, 0, 0],
  [0.1, 300, 12, 0, 0, 0, 0, 1, 0, 0],
  [0.1, 400, 12, 0, 0, 0, 0, -1, 0, 0],
  [0.2, 500, 12, 0, 0, 0, 0, 0, 0, 0],
]);
run('repeat-press-and-direction-switch', -0.1, [
  [0.016, 0, 20, 1, 0, 1, 0, 0, 0, 0],
  [0.016, 50, 20, 1, 0, 1, 0, 0, 0, 0],
  [0.016, 100, 20, 0, 1, 0, 1, 0, 0, 0],
  [0.016, 120, 20, 1, 0, 0, 0, 0, 0, 0],
  [0.016, 370, 20, 1, 0, 0, 0, 0, 0, 0],
  [0.016, 390, 20, 1, 0, 1, 0, 0, 0, 0],
]);
run('boundaries', 0, [
  [0.1, 0, -10, 1, 0, 0, 0, 0, 0, 0],
  [0.1, 100, -9.999, 0, 1, 0, 0, 0, 0, 0],
  [0.1, 350, -9.999, 0, 1, 0, 0, 0, 0, 0],
  [0.01, 360, 1e-9, 1, 0, 0, 0, 0, 0, 0],
  [0.01, 370, -1e-7, 0, 1, 0, 0, 0, 0, 0],
  [0.01, 380, 0, 0, 0, 1, 1, 0, 0, 0],
]);
let rng = 0xfeed0101;
function rnd() {
  rng = (Math.imul(rng, 1664525) + 1013904223) >>> 0;
  return rng / 4294967296;
}
for (let group = 0; group < 8; group++)
  run(
    'seeded-' + group,
    [-0.45, -0.2, 0, 0.08, 0.5, 1][group % 6],
    sequence(120, i => [
      [0.016, 0.033, 0.1, 0.3][i % 4],
      i * 19,
      [-15, -9, 0, 5, 10, 20][Math.floor(rnd() * 6)],
      +(rnd() < 0.28),
      +(rnd() < 0.29),
      +(rnd() < 0.08),
      +(rnd() < 0.08),
      [-1, -0.4, 0, 0.7, 1][Math.floor(rnd() * 5)],
      +(rnd() < 0.015),
      +(rnd() < 0.035),
    ]),
  );
const out = path.join(source, 'native/fixtures/throttle.tsv'),
  text = lines.join('\n') + '\n';
if (process.argv.includes('--verify')) {
  if (fs.readFileSync(out, 'utf8') !== text)
    throw Error('Throttle oracle drift: review original source and regenerate');
  console.log('Verified ' + (lines.length - 1) + ' actual-original-JS throttle samples');
} else {
  fs.writeFileSync(out, text);
  console.log('Recorded ' + (lines.length - 1) + ' actual-original-JS throttle samples');
}
