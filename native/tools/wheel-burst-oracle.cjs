'use strict';
// Run pinned original listener and setter as source, never reimplement either oracle.
const fs = require('node:fs'),
  crypto = require('node:crypto'),
  vm = require('node:vm'),
  path = require('node:path');
// Resolve from explicit caller checkout when OneDrive layout differs.
const repo = process.env.QUB3_REPO || process.cwd();
const pins = [
  ['public/_partC.js', '7788879635121674a217fc6fcf5298be6b06864a286bff7e09efbd22b041da9a'],
  ['public/_partB.js', 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31'],
  ['shared.js', '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa'],
];
const [c, b, shared] = pins.map(([f, pin]) => {
  const bytes = fs.readFileSync(path.join(repo, f));
  const digest = crypto.createHash('sha256').update(bytes).digest('hex');
  if (digest !== pin) throw Error('source drift ' + f + ' ' + digest);
  return bytes.toString();
});
const slice = (s, a, z) => {
  let i = s.indexOf(a),
    j = s.indexOf(z, i + a.length);
  if (i < 0 || j < 0) throw Error('boundary ' + a);
  return s.slice(i, j);
};
const wheel = slice(c, "addEventListener(\n  'wheel',", "addEventListener('mousemove', e => {");
const setter = slice(b, 'const THROTTLE_STOP_HOLD_MS = 250;', 'function playerCtl(s, dt) {');
const clamp = shared
  .slice(shared.indexOf('  const clamp ='), shared.indexOf('\n', shared.indexOf('  const clamp =')))
  .replace(/,\s*$/, ';');
const run = vm.runInNewContext(
  `'use strict'; ${clamp}
const listeners={}; function addEventListener(k,fn){listeners[k]=fn;}
const S={THR_MIN:-.45,THROTTLE_STOP_SPEED:10}, _f={}; let G={state:'match',released:false,engineOff:false},PAD={active:true,ly:0},P,K={},ms=1000;
const performance={now:()=>ms}; function fwdOf(){return _f;} function act(k){return k==='thrUp'?!!K.up:k==='thrDown'?!!K.down:k==='brake'?!!K.brake:false;}
${wheel}\n${setter}
function run(thr,events,update,hold){P={thr,vel:{dot:()=>hold?-2:30},throttleStopDir:0,throttleStopUntil:0}; PAD.active=true;
K={up:false,down:false,brake:false,throttleUpPress:false,throttleDownPress:false};
if(hold){K.up=true;K.throttleUpPress=true;ms=1000;setFlightThrottle(P,.016);K.up=false;K.throttleUpPress=false;ms=1100;}
for(let i=0;i<events.length;i++)listeners.wheel({deltaY:events[i]});
let before=P.thr, active=PAD.active;
let stopped=update?setFlightThrottle(P,.016):false;
return [before,P.thr,P.throttleStopDir,P.throttleStopUntil,stopped,active];} run`,
  {},
  { timeout: 5000 },
);
const patterns = [
  ['at-high-65-lost', 1, Array(64).fill(-1).concat([1])],
  ['at-low-65-lost', -0.45, Array(64).fill(1).concat([-1])],
  ['at-high-66-exact', 1, Array(64).fill(-1).concat([1, -1])],
  ['at-low-66-exact', -0.45, Array(64).fill(1).concat([-1, 1])],
  ['fractional-reversible', 0.37, Array.from({ length: 107 }, (_, i) => (i % 3 === 0 ? -12 : 12))],
  ['zero-must-clamp', 2.5, [0]],
  ['out-of-domain', -2, [1, -1, 1]],
  ['nan-first', 0.25, [NaN, ...Array(40).fill(-1)]],
  ['nan-middle', 0.4, [1, NaN, ...Array(40).fill(1)]],
  ['nan-initial', NaN, [...Array(70).fill(-1), 1]],
  ['nan-after-constant', 1, [...Array(64).fill(-1), NaN, 1]],
  ['infinity-sign', 0.3, [-Infinity, Infinity, 0]],
  ['hold-wheels', 0, [...Array(67).fill(-1), 1]],
  ['reset-discard', 0.42, [-1, 1, 0]],
];
let random = 123456789;
const burst = Array.from({ length: 100123 }, () => {
  random = (Math.imul(random, 1664525) + 1013904223) >>> 0;
  return (random >>> 25) & 1 ? -120 : 120;
});
patterns.push(['long-random', 0.375, burst]);
patterns.push(['long-saturated', -0.45, Array(100000).fill(-1).concat(Array(100000).fill(1))]);
patterns.push(['long-alternating', 0.73, Array.from({ length: 100001 }, (_, i) => (i % 2 ? -1 : 1))]);
let rows = [];
for (const [name, thr, events] of patterns) {
  const update = true;
  const hold = name === 'hold-wheels';
  const result = run(thr, events, update, hold);
  const fmt = x => (typeof x === 'boolean' ? String(+x) : Number.isNaN(x) ? 'NaN' : String(x));
  rows.push([name, fmt(thr), +update, +hold, events.map(fmt).join(','), ...result.map(fmt)].join('\t'));
}
const target = path.resolve(__dirname, '../fixtures/wheel-bursts.tsv');
const expected = rows.join('\n') + '\n';
if (process.argv.includes('--write')) fs.writeFileSync(target, expected);
else if (fs.readFileSync(target, 'utf8') !== expected)
  throw Error('wheel burst fixture drift; regenerate explicitly after review');
console.log(
  'PASS source-executed browser original wheel listener + setFlightThrottle: ' +
    patterns.length +
    ' ordered bursts; max ' +
    Math.max(...patterns.map(x => x[2].length)) +
    ' events',
);
