'use strict';
// Execute the original browser listener AND original setFlightThrottle, not a copied wheel formula.
const fs = require('node:fs'),
  crypto = require('node:crypto'),
  vm = require('node:vm');
const root = require('node:path').resolve(__dirname, '../..') + '/';
const sources = [
  ['public/_partC.js', '7788879635121674a217fc6fcf5298be6b06864a286bff7e09efbd22b041da9a'],
  ['public/_partB.js', 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31'],
  ['shared.js', '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa'],
];
const [c, b, shared] = sources.map(([f, hash]) => {
  const bytes = fs.readFileSync(root + f);
  if (crypto.createHash('sha256').update(bytes).digest('hex') !== hash) throw Error('source drift ' + f);
  return bytes.toString();
});
function slice(src, start, end) {
  const a = src.indexOf(start),
    z = src.indexOf(end, a + start.length);
  if (a < 0 || z < 0) throw Error('missing source boundary ' + start);
  return src.slice(a, z);
}
const wheel = slice(c, "addEventListener(\n  'wheel',", "addEventListener('mousemove', e => {");
const throttle = slice(b, 'const THROTTLE_STOP_HOLD_MS = 250;', 'function playerCtl(s, dt) {');
const clamp = shared
  .slice(shared.indexOf('  const clamp ='), shared.indexOf('\n', shared.indexOf('  const clamp =')))
  .replace(/,\s*$/, ';');
const ctx = vm.runInNewContext(
  `'use strict';\n${clamp}\nconst listeners={};function addEventListener(k,fn){listeners[k]=fn;}\nlet G={state:'match',released:false,engineOff:false},PAD={active:true,ly:0},P={thr:0,vel:{dot:()=>30},throttleStopDir:0,throttleStopUntil:0},K={},overlay=false;\nconst S={THR_MIN:-.45,THROTTLE_STOP_SPEED:10},_f={};let ms=1000;const performance={now:()=>ms};function fwdOf(){return _f;}function act(k){return k==='thrUp'?!!K.up:k==='thrDown'?!!K.down:k==='brake'?!!K.brake:false;}\n${wheel}\n${throttle}\nfunction run(t){G.state=t.match?'match':'menu';G.released=t.released;G.engineOff=t.off;overlay=t.overlay;P=t.player?{thr:t.thr,vel:{dot:()=>t.speed},throttleStopDir:t.dir,throttleStopUntil:t.until}:null;PAD.active=t.active;PAD.ly=t.ly;K={up:t.up,down:t.down,brake:t.brake,throttleUpPress:t.upPress,throttleDownPress:t.downPress};ms=t.ms;listeners.wheel({deltaY:t.delta});let wheelThr=P?P.thr:null, wheelActive=PAD.active;let stop=null;if(t.update && P)stop=setFlightThrottle(P,t.dt);return [wheelThr,+wheelActive,P?P.thr:null,P?P.throttleStopDir:null,P?P.throttleStopUntil:null,stop===null?null:+stop,+!!K.throttleUpPress,+!!K.throttleDownPress];}run`,
  {},
  { timeout: 5000 },
);
const base = {
  match: true,
  player: true,
  released: false,
  overlay: false,
  off: false,
  active: true,
  thr: 0.25,
  dir: 0,
  until: 0,
  delta: 0,
  update: false,
  dt: 0.1,
  ms: 1000,
  speed: 30,
  ly: 0,
  up: false,
  down: false,
  upPress: false,
  downPress: false,
  brake: false,
};
const cases = [];
function add(name, opts) {
  let t = { ...base, ...opts };
  let out = ctx(t);
  cases.push(
    [
      name,
      ...[
        'match',
        'player',
        'released',
        'overlay',
        'off',
        'active',
        'thr',
        'dir',
        'until',
        'delta',
        'update',
        'dt',
        'ms',
        'speed',
        'ly',
        'up',
        'down',
        'upPress',
        'downPress',
        'brake',
      ].map(k => (typeof t[k] === 'boolean' ? +t[k] : t[k])),
      ...out,
    ]
      .map(x => (x === null ? 'null' : x))
      .join('\t'),
  );
}
add('wheel-positive', { delta: 120 });
add('wheel-negative', { delta: -120 });
add('wheel-many-positive', { delta: 9000 });
add('wheel-many-negative', { delta: -9000 });
add('wheel-zero', { delta: 0 });
add('wheel-nan', { delta: NaN });
add('wheel-infinite', { delta: Infinity });
add('wheel-negative-infinite', { delta: -Infinity });
add('wheel-lowcap', { thr: -0.44, delta: 1 });
add('wheel-highcap', { thr: 0.98, delta: -1 });
add('wheel-menu', { match: false, delta: 20 });
add('wheel-no-player', { player: false, delta: -10 });
add('wheel-released', { released: true, delta: 20 });
add('wheel-overlay-alone', { overlay: true, delta: -15 });
add('wheel-off-before-update', { off: true, delta: -1, update: true });
add('wheel-brake-before-update', { brake: true, delta: 1, update: true });
add('wheel-stop-neutral', { thr: 0, delta: 1, dir: 1, until: 1200, up: true, upPress: true, update: true, speed: 0 });
add('wheel-hold-preserved', { thr: 0, delta: -1, dir: 1, until: 1200, up: true, update: true, speed: 0 });
add('wheel-held-expired', { thr: 0, delta: -1, dir: 1, until: 900, up: true, update: true, speed: 0 });
add('wheel-nan-updated', { delta: NaN, update: true, up: true });
add('wheel-zero-update', { delta: 0, update: true });
add('wheel-series-up', { delta: -1 });
const first = ctx({ ...base, delta: -1 });
add('wheel-series-down', { delta: 1, thr: first[0], active: !!first[1] });
const text = cases.join('\n') + '\n',
  file = __dirname + '/../fixtures/wheel-input.tsv';
if (!process.argv.includes('--write')) {
  if (fs.readFileSync(file, 'utf8') !== text) throw Error('wheel source oracle drift');
} else fs.writeFileSync(file, text);
console.log('PASS ' + cases.length + ' original browser wheel+throttle cases');
