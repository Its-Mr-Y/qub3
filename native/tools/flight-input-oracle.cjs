'use strict';
// Execute pinned browser formulas and original mousemove handler in isolated VM.
const fs = require('node:fs'),
  crypto = require('node:crypto'),
  vm = require('node:vm'),
  path = require('node:path');
const root = path.resolve(__dirname, '../..');
const files = ['public/_partA.js', 'public/_partB.js', 'public/_partC.js'];
const hashes = [
  'cc485f4a25172857217afe51dfe6128cb166851c00c098d5e9b97967c9223ece',
  'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  '7788879635121674a217fc6fcf5298be6b06864a286bff7e09efbd22b041da9a',
];
const { current, admit, hash, receipt } = require('./source-admission.cjs');
const src = files.map((f, i) => admit(root, f, hashes[i]).toString());
const [a, b, c] = src;
function cut(s, x, y) {
  const i = s.indexOf(x),
    j = s.indexOf(y, i + x.length);
  if (i < 0 || j < 0 || i === j) throw Error('source boundary ' + x);
  return s.slice(i, j);
}
const actions = cut(c, 'const ACTIONS = [', 'const PADNAMES = [');
const padFns = cut(c, 'function padDown(binding, buttons) {', 'const moveStick =');
const dead = cut(c, 'function dead(x, y) {', 'function pollPad(dt) {');
const padPoll = cut(c, '  const ax = gp.axes,', '  if (PAD.b.some(x => x) || lx || ly || rx || ry)');
const frameAim = cut(c, "  if (G.state === 'match' && P && PAD.active", "  if (G.state === 'match' && P) update(dt);");
const act = cut(c, 'function act(a) {', 'const padEdge =');
const ctl = cut(b, 'const THROTTLE_STOP_HOLD_MS = 250;', 'function pickTarget(s) {');
if (current) {
  const review = receipt.playerCtlReview;
  if (
    hash(ctl) !== review.currentSha256 ||
    hash(ctl.replace(review.currentBrake, review.historicalBrake)) !== review.historicalSha256
  )
    throw Error('playerCtl changed beyond reviewed boost+brake delta');
}
const cursor = cut(b, 'function cursorR() {', 'const THROTTLE_STOP_HOLD_MS');
const mouse = cut(c, "addEventListener('mousemove', e => {", "document.addEventListener('pointerlockchange',");
const lock = cut(c, "document.addEventListener('pointerlockchange', () => {", "addEventListener('keydown', e => {");
const blur = cut(c, "addEventListener('blur', () => {", "addEventListener('focus', applyAudio);");
if (
  !mouse.includes('e.clientX - W / 2') ||
  !lock.includes('G.cur.x = G.cur.y = 0') ||
  !ctl.includes('function playerCtl(s, dt)') ||
  !frameAim.includes('PAD.steer =')
)
  throw Error('missing source landmarks');
// Environment supplies only non-command world/DOM state. No expected command or cursor
// math is transcribed. Key arrays and neutral scheduler are explicit harness inputs.
const script = `'use strict';
${actions}
const BK={},BP={};for(const [name,,key,pad] of ACTIONS){BK[name]=key;BP[name]=pad;}
let me={set:{}},K={},G={state:'match',cur:{x:0,y:0},released:false,freecam:false,locked:false,lockPending:false,skLatch:0,skPrev:{}},P={thr:0,throttleStopDir:0,throttleStopUntil:0,vel:{dot:()=>30},q:{},pos:{},tgt:null};
let W=1280,H=720,nowMs=1000;
const S={THR_MIN:-.45,THROTTLE_STOP_SPEED:10},_f={clone:()=>({x:0,y:0,z:-1})};
function fwdOf(){return _f;} function pickTarget(s){s.tgt=null;}
function clamp(x,lo,hi){return Math.max(lo,Math.min(hi,x));}
const performance={now:()=>nowMs},SKB=[];
const listeners={};function addEventListener(n,fn){listeners[n]=fn;}
const document={pointerLockElement:null,addEventListener:addEventListener};
const cv={},tutorialComplete=()=>false,unlockPointer=()=>{},release=()=>{G.released=true;for(const k in K)K[k]=false;},stopFreecam=()=>{},applyAudio=()=>{};
${cursor}${padFns}${dead}${act}${ctl}${mouse}${lock}${blur}
function frameAimSource(){${frameAim}}
function go(t){
 // t: W H sens dead padSens padInv padSwap globalInv device released locked overlay
 //    event clientX clientY moveX moveY raw4 keyboard flags 10 pad7
 W=t[0];H=t[1];me.set={sens:t[2],padDead:t[3],padSens:t[4],padInv:!!t[5],padSwap:!!t[6],inv:!!t[7]};
 const hasPad=!!t[8],event=t[12];G.released=!!t[9];G.locked=!!t[10];
 K={KeyW:!!t[21],KeyS:!!t[22],KeyQ:!!t[23],KeyE:!!t[24],Space:!!t[25],ControlLeft:!!t[26],KeyA:!!t[27],KeyD:!!t[28],ShiftLeft:!!t[29],KeyX:!!t[30],throttleUpPress:false,throttleDownPress:false,ArrowLeft:!!t[38],ArrowRight:!!t[39],ArrowUp:!!t[40],ArrowDown:!!t[41]};
 // Browser event handlers use source expressions; key state is supplied from host, not a reference command formula.
 if(event===1)PAD.active=false; // source _partC keydown first statement
 if(event===2)listeners.mousemove({clientX:t[13],clientY:t[14],movementX:t[15],movementY:t[16]});
 if(event===3)PAD.active=false; // source _partC mousedown first statement
 if(event===4 && t[15])PAD.active=false; // source _partC wheel nonzero delta
 if(event===5){document.pointerLockElement=null;listeners.pointerlockchange();}
 if(event===6)listeners.blur();
 if(event===7){G.cur.x=G.cur.y=0;} // _partB takeStick() reset after resumed
 PAD.prev=PAD.b;
 if(hasPad){
  const gp={axes:t.slice(17,21)};
  PAD.b=Array(17).fill(false);
  for(const [index,col] of [[0,31],[1,32],[2,33],[4,34],[5,35],[10,36],[3,37]])PAD.b[index]=!!t[col];
  PAD.used.clear();
  ${padPoll}
  if(PAD.b.some(x=>x)||lx||ly||rx||ry)PAD.active=true;
 }else {PAD.b=[];PAD.used.clear();PAD.lx=PAD.ly=PAD.rx=PAD.ry=0;PAD.active=false;PAD.steer=false;}
 frameAimSource();
 // Fixed-step ZERO gate from _partB update: released does not invoke playerCtl.
 const command=G.released?null:playerCtl(P,1/60);
 const out=command?[command.yaw,command.pitch,command.roll,command.strafe,command.lift,PAD.ly,+command.boost,+command.brake]:Array(8).fill(0);
 return [...out,G.cur.x,G.cur.y,+PAD.active,+PAD.steer,+G.released,P.thr,command?+command.throttleStop:0];
}
const PAD={lx:0,ly:0,rx:0,ry:0,active:false,steer:false,b:[],prev:[],used:new Set()};
function reset(){G.cur.x=G.cur.y=0;G.released=G.locked=false;PAD.active=PAD.steer=false;PAD.b=[];PAD.used.clear();P.thr=0;P.throttleStopDir=0;P.throttleStopUntil=0;}
({go,reset})`;
const ctx = vm.runInNewContext(script, {}, { timeout: 5000 });
let seed = 0x8a27bc4d;
function rnd() {
  seed ^= seed << 13;
  seed ^= seed >>> 17;
  seed ^= seed << 5;
  return (seed >>> 0) / 4294967296;
}
const cases = [];
function row(name, values, reset = false) {
  if (reset) ctx.reset();
  const t = values;
  const o = Array.from(ctx.go(t));
  cases.push([name, +reset, ...t, ...o]);
}
const base = () => [1280, 720, 1, 0.15, 1, 0, 0, 0, 0, 0, 0, 0, 0, 640, 360, 0, 0, 0, 0, 0, 0, ...Array(21).fill(0)];
function add(name, mut, reset = false) {
  let t = base();
  mut(t);
  row(name, t, reset);
}
// Deterministic paired scenarios: pad ownership, release, focus, locked pointer,
// bounds and viewport change with existing pixel cursor, key OR, and inversion.
add(
  'mouse-right',
  t => {
    t[12] = 2;
    t[13] = 745;
    t[14] = 350;
    t[15] = 105;
  },
  true,
);
add('resize-retain-pixels', t => {
  t[0] = 1920;
  t[1] = 1080;
});
add('pointer-zero-movement', t => {
  t[12] = 2;
  t[13] = 710;
  t[14] = 400;
});
add('pad-takeover', t => {
  t[8] = 1;
  t[19] = 0.84;
});
add('neutral-pad-steer-release', t => {
  t[8] = 1;
});
add('pad-neutral-retain', t => {
  t[8] = 1;
});
add('pad-disconnect', t => {});
add('pointer-neutral-active', t => {
  t[8] = 1;
  t[19] = 0.8;
});
add('pointer-event-zero-delta-pad-active', t => {
  t[8] = 1;
  t[12] = 2;
  t[13] = 650;
  t[14] = 380;
});
add('pointer-nonzero-clears-active', t => {
  t[8] = 1;
  t[12] = 2;
  t[13] = 560;
  t[14] = 380;
  t[15] = 21;
});
add('mouse-vs-pad-reclaim', t => {
  t[8] = 1;
  t[12] = 2;
  t[13] = 390;
  t[14] = 400;
  t[15] = 80;
  t[19] = 0.8;
});
add('key-vs-pad-reclaim', t => {
  t[8] = 1;
  t[12] = 1;
  t[19] = 0.8;
});
add('menu-release', t => {
  t[9] = 1;
  t[8] = 1;
  t[19] = 0.8;
});
add('overlay-alone', t => {
  t[11] = 1;
  t[8] = 1;
  t[19] = 0.8;
});
add('take-stick', t => {
  t[12] = 7;
});
add('focus-blur-key-clear', t => {
  t[12] = 6;
  t[21] = 1;
  t[27] = 1;
});
add(
  'lock-absolute-base',
  t => {
    t[12] = 2;
    t[13] = 800;
    t[14] = 400;
    t[15] = 1;
  },
  true,
);
add('lock-increment', t => {
  t[10] = 1;
  t[12] = 2;
  t[13] = 0;
  t[14] = 0;
  t[15] = 90;
  t[16] = -31;
});
add('lock-exit', t => {
  t[10] = 1;
  t[12] = 5;
});
add(
  'arrows-no-axes',
  t => {
    t[38] = t[40] = 1;
  },
  true,
);
add('OR-buttons', t => {
  t[8] = 1;
  t[19] = 0.6;
  t[21] = t[23] = t[25] = t[28] = t[29] = t[30] = 1;
  t[31] = t[33] = t[34] = t[36] = 1;
});
for (const [n, v] of [
  ['second-deadzone', 0.2],
  ['deadzone-equality', 0.15],
  ['cursor-cap', 1],
  ['negative-y', -0.8],
])
  add(
    n,
    t => {
      t[8] = 1;
      t[19] = v;
    },
    true,
  );
for (let i = 0; i < 620; i++) {
  let t = base();
  let wid = [480, 1280, 1920][i % 3],
    hei = [360, 720, 1200][i % 3];
  t[0] = wid;
  t[1] = hei;
  t[2] = [0.4, 1, 1.8][i % 3];
  t[3] = [0.05, 0.15, 0.35][i % 3];
  t[4] = [0.4, 1, 2][i % 3];
  t[5] = +(i % 2 === 0);
  t[6] = +(i % 4 >= 2);
  t[7] = +(i % 3 === 0);
  t[8] = +(i % 9 !== 0);
  t[9] = +(i % 31 === 0);
  t[10] = +(i % 17 === 0);
  t[11] = +(i % 37 === 0);
  t[12] = [0, 2, 0, 1, 0, 3, 4, 6][i % 8];
  t[13] = rnd() * wid * 1.8 - wid * 0.4;
  t[14] = rnd() * hei * 1.8 - hei * 0.4;
  t[15] = i % 19 === 0 ? 0 : rnd() * 260 - 130;
  t[16] = i % 19 === 0 ? 0 : rnd() * 260 - 130;
  for (let j = 17; j < 21; j++) t[j] = i % 11 === 0 ? 0 : rnd() * 2 - 1;
  for (let j = 21; j < 42; j++) t[j] = +(i % (j + 7) === 0);
  row('random-' + i, t, i % 29 === 0);
}
const negative = { second: 0, sign: 0, global: 0, pointer: 0 };
for (const r of cases) {
  const o = r.slice(44),
    t = r.slice(2, 44),
    R = Math.min(t[0], t[1]) * 0.3;
  if (!t[9] && Math.abs(o[0] + o[8] / R) > 1e-6) negative.second++;
  if (!t[9] && Math.abs(o[0] - o[8] / R) > 1e-6) negative.sign++;
  if (t[7] && !t[9] && Math.abs(o[1] + o[9] / R) > 1e-6) negative.global++;
  // Two independent wrong ownership policies: clearing on every mousemove,
  // and never clearing on movement. Both must disagree with the browser rows.
  if (r[0] === 'pointer-event-zero-delta-pad-active' && o[10] === 1) negative.pointer++;
  if (r[0] === 'pointer-nonzero-clears-active' && o[10] === 0) negative.pointer++;
}
if (negative.second < 100 || negative.sign < 100 || negative.global < 30 || negative.pointer < 2)
  throw Error('negative controls insufficient: ' + JSON.stringify(negative));
if (process.argv.includes('--current-fixture') && !current)
  throw Error('--current-fixture requires an explicit reviewed current source receipt');
const output = path.join(__dirname, '../fixtures/flight-input.tsv');
const text = cases.map(r => r.join('\t')).join('\n') + '\n';

// Node 24 on Windows can round one saturated gamepad cursor coordinate differently.
// Require the complete observed byte stream as well as a proof that both encodings
// are the adjacent doubles bracketing the exact projection. Never rewrite either.
function verifiedCursorRounding(differences) {
  if (!current || differences.length !== 1) return false;
  const { row, column, historical, current: observed } = differences[0];
  if (row !== 'random-509' || column !== 52) return false;
  if (hash(text) !== '0025e5d990aaa5e16c0f54bac2329f8598b1438b373da8e0914744baf317b523') return false;

  // Here the right stick is unswapped, magnitude > .84, deadzone .35,
  // sensitivity 2. The cursor hits the 360 px cap, so the radial response
  // cancels and the exact X coordinate is 360*x/sqrt(x*x+y*y).
  const input = cases.find(r => r[0] === row);
  const x = BigInt(input[21] * 2 ** 31);
  const y = BigInt(input[22] * 2 ** 31);
  const norm2 = x * x + y * y;
  // rnd()*2-1 is an exact multiple of 2^-31. At |X| in [128,256),
  // binary64 spacing is 2^-45. Compare squared magnitudes with integers.
  const lo = BigInt(-Number(observed) * 2 ** 45);
  const hi = BigInt(-Number(historical) * 2 ** 45);
  const target2 = (360n * x * (1n << 45n)) ** 2n;
  return hi === lo + 1n && lo * lo * norm2 < target2 && target2 < hi * hi * norm2;
}

if (!process.argv.includes('--write')) {
  let frozen = fs.readFileSync(output, 'utf8');
  if (current) {
    if (hash(frozen) !== '3f9102398b0c1d8035f67131e120c044f3a555371844781a13444105a5582436')
      throw Error('Immutable historical flight-input fixture changed');
    // Separate versioned current contract: keep the historical fixture byte-for-byte.
    // Only its single reviewed brake+boost output differs in the versioned fixture.
    const rows = frozen
      .trimEnd()
      .split('\n')
      .map(row => row.split('\t'));
    const row = rows.find(row => row[0] === 'OR-buttons');
    if (!row || row[50] !== '0' || row[51] !== '1' || row[57] !== '0')
      throw Error('historical brake/boost control changed');
    row[50] = '1';
    frozen = rows.map(row => row.join('\t')).join('\n') + '\n';
    if (process.argv.includes('--current-fixture')) {
      const versioned = fs.readFileSync(path.join(__dirname, '../fixtures/flight-input-v325.tsv'), 'utf8');
      if (versioned !== frozen)
        throw Error('Current flight-input fixture differs beyond reviewed OR-buttons boost cell');
      frozen = versioned;
    }

    const actual = cases.find(row => row[0] === 'OR-buttons');
    if (actual[50] !== 1 || actual[51] !== 1 || actual[57] !== 0)
      throw Error('current boost+brake must preserve both requests and zero throttle');
    const review = receipt.playerCtlReview;
    const oldPolicy = vm.runInNewContext(
      script.replace(review.currentBrake, review.historicalBrake),
      {},
      { timeout: 5000 },
    );
    oldPolicy.reset();
    const mutant = Array.from(oldPolicy.go(actual.slice(2, 44)));
    if (mutant[6] !== 0 || mutant[7] !== 1 || mutant[13] !== 0)
      throw Error('brake-cancels-boost negative control did not fail current contract');
  }
  if (frozen !== text) {
    const expected = frozen
      .trimEnd()
      .split('\n')
      .map(row => row.split('\t'));
    const actual = text
      .trimEnd()
      .split('\n')
      .map(row => row.split('\t'));
    const differences = [];
    for (let i = 0; i < Math.max(expected.length, actual.length); i++) {
      for (let j = 0; j < Math.max(expected[i]?.length || 0, actual[i]?.length || 0); j++) {
        if (expected[i]?.[j] !== actual[i]?.[j])
          differences.push({ row: actual[i]?.[0], column: j, historical: expected[i]?.[j], current: actual[i]?.[j] });
      }
    }
    if (!verifiedCursorRounding(differences))
      throw Error(
        'frozen flight-input fixture drift: ' +
          differences.length +
          ' cells; ' +
          JSON.stringify(differences.slice(0, 12)),
      );
    console.log('Verified adjacent binary64 rounding of random-509 cursor X (column 52)');
  }
} else fs.writeFileSync(output, text);
console.log(
  `Executed browser source ${cases.length} rows; controls ${JSON.stringify(negative)}; SHA256=${crypto.createHash('sha256').update(text).digest('hex')}`,
);
