'use strict';
// Execute unmodified original _freecam.js against local-only deterministic THREE math stubs.
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto');
const vm = require('node:vm'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const original = fs.readFileSync(path.join(root, 'public/_freecam.js'), 'utf8');
const partB = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const partC = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const takeStick = partB.slice(
  partB.indexOf('function takeStick(captureMouse = true) {'),
  partB.indexOf('// ---------- pre-match loadout screen:', partB.indexOf('function takeStick(captureMouse = true) {')),
);
const keyHandler = partC.slice(
  partC.indexOf("\naddEventListener('keydown', e => {"),
  partC.indexOf("\naddEventListener('keyup', e => {", partC.indexOf("\naddEventListener('keydown', e => {")),
);
const mouseHandler = partC.slice(
  partC.indexOf("\naddEventListener('mousemove', e => {"),
  partC.indexOf(
    "\ndocument.addEventListener('pointerlockchange'",
    partC.indexOf("\naddEventListener('mousemove', e => {"),
  ),
);
const blurHandler = partC.slice(
  partC.indexOf("\naddEventListener('blur', () => {"),
  partC.indexOf("\naddEventListener('focus',", partC.indexOf("\naddEventListener('blur', () => {")),
);
const padHandler = partC.slice(
  partC.indexOf('  if (padBindingEdge(BP.freecam)'),
  partC.indexOf("  // menu navigation when you're not flying", partC.indexOf('  if (padBindingEdge(BP.freecam)')),
);
assert(
  takeStick.includes('G.released = false') &&
    keyHandler.includes('toggleFreecam();') &&
    padHandler.includes('padEdge(9)'),
);
const rows = [];
function run(start, mouse, frame) {
  const ctx = { start, mouse, frame, result: null };
  vm.createContext(ctx);
  vm.runInContext(
    `
class V {
  constructor(x=0,y=0,z=0){this.x=x;this.y=y;this.z=z}
  set(x,y,z){this.x=x;this.y=y;this.z=z;return this}
  copy(v){return this.set(v.x,v.y,v.z)}
  add(v){this.x+=v.x;this.y+=v.y;this.z+=v.z;return this}
  addScaledVector(v,s){this.x+=v.x*s;this.y+=v.y*s;this.z+=v.z*s;return this}
  lengthSq(){return this.x*this.x+this.y*this.y+this.z*this.z}
  length(){return Math.sqrt(this.lengthSq())}
  normalize(){let n=this.length();if(n)this.set(this.x/n,this.y/n,this.z/n);return this}
  setLength(n){return this.normalize().set(this.x*n,this.y*n,this.z*n)}
  distanceTo(v){return Math.hypot(this.x-v.x,this.y-v.y,this.z-v.z)}
  applyQuaternion(q){let {x,y,z}=this;let ix=q.w*x+q.y*z-q.z*y,iy=q.w*y+q.z*x-q.x*z,iz=q.w*z+q.x*y-q.y*x,iw=-q.x*x-q.y*y-q.z*z;return this.set(ix*q.w+iw*-q.x+iy*-q.z-iz*-q.y,iy*q.w+iw*-q.y+iz*-q.x-ix*-q.z,iz*q.w+iw*-q.z+ix*-q.y-iy*-q.x)}
}
class E {
  constructor(x=0,y=0,z=0,order='YXZ'){this.set(x,y,z,order)}
  set(x,y,z,order='YXZ'){this.x=x;this.y=y;this.z=z;this.order=order;return this}
  setFromQuaternion(q){let m13=2*(q.x*q.z+q.y*q.w),m23=2*(q.y*q.z-q.x*q.w),m33=1-2*(q.x*q.x+q.y*q.y);this.x=Math.asin(-Math.max(-1,Math.min(1,m23)));if(Math.abs(m23)<.9999999){this.y=Math.atan2(m13,m33);this.z=Math.atan2(2*(q.x*q.y+q.z*q.w),1-2*(q.x*q.x+q.z*q.z))}else{this.y=Math.atan2(-2*(q.x*q.z-q.y*q.w),1-2*(q.y*q.y+q.z*q.z));this.z=0}return this}
}
class Q {
  constructor(x=0,y=0,z=0,w=1){this.x=x;this.y=y;this.z=z;this.w=w}
  clone(){return new Q(this.x,this.y,this.z,this.w)}
  setFromEuler(e){let a=Math.cos(e.x/2),b=Math.cos(e.y/2),c=Math.cos(e.z/2),x=Math.sin(e.x/2),y=Math.sin(e.y/2),z=Math.sin(e.z/2);this.x=x*b*c+a*y*z;this.y=a*y*c-x*b*z;this.z=a*b*z-x*y*c;this.w=a*b*c+x*y*z;return this}
}
const T={Vector3:V,Euler:E};const clamp=(x,a,b)=>Math.max(a,Math.min(b,x));
const R=start.renderer===false?null:{}, XR={on:!!start.xr}, N={ok:start.network!==false}, G={state:start.mode||'match',sector:start.sector===undefined?'hub':start.sector,tut:start.tutorial?{}:null,hack:!!start.hack,cd:start.countdown||0,released:false,skPrev:{},skLatch:0,cur:{x:0,y:0},bound:frame.bound};
const P={alive:start.alive!==false,r:start.radius,vpos:new V(...start.ship),vq:new Q(...start.q),vel:new V(),thr:.7};
const PAD={rx:0,ry:0,lx:0,ly:0,active:false,steer:false,b:[],used:new Set()};
const me={set:{sens:mouse.sens,inv:mouse.inv,padSens:frame.padSens,padInv:frame.padInv,fov:70}};
const cam={position:new V(),quaternion:new Q(),fov:70,updateProjectionMatrix(){}};
const COCK={visible:true},preview={visible:true},cv={};const S={ARENA:1000};const K={};
const BP={freecam:null,menu:9},BK={freecam:'KeyB'};
const nodes=new Map();const $=x=>{if(!nodes.has(x)) nodes.set(x,{hidden:true,classList:{add(){},remove(){},contains(){return x==='#menu'&&!!start.menu}},addEventListener(){},open:x==='#suggestiondialog'&&!!start.dialog});return nodes.get(x)};
const $$=()=>[];class HTMLElement {} class Element {} const document={activeElement:start.editable?{closest:()=>true}:null};
let capture=!!start.capture,shown=0;const listeners={};const addEventListener=(n,fn)=>{listeners[n]=fn};
const topOverlay=()=>!!start.top,overlayOn=()=>!!start.overlay,applyAudio=()=>{},unlockPointer=()=>{},audioOn=()=>{},inSector=()=>true,lockPointer=()=>{},tutorialComplete=()=>false,el={center:{textContent:''}},show=()=>{shown++},keyName=x=>x,padName=x=>x,padActionName=x=>x,steerStick=()=>'',setT=()=>{};
const act=x=>({strafeR:frame.strafeR,strafeL:frame.strafeL,up:frame.up,down:frame.down,thrDown:frame.back,thrUp:frame.forward,boost:frame.boost}[x]||false);
${original}
${takeStick}
${keyHandler}
${mouseHandler}
${blurHandler}
const padBindingEdge=b=>b!=null&&!!PAD.b[b]&&!PAD.prev[b],padEdge=b=>!!PAD.b[b]&&!PAD.prev[b];
function padFreecamEdge(){${padHandler}}
let started=false;
const shortcut=freecamShortcutAvailable();
if(shortcut) startFreecam();started=G.freecam===true
result={started,shortcut};
if(started){
  result.initial=[FREECAM.pos.x,FREECAM.pos.y,FREECAM.pos.z];
  result.initialAngles=[FREECAM.angles.x,FREECAM.angles.y,FREECAM.angles.z];
  if(start.testEdges){
    const before=[FREECAM.angles.x,FREECAM.angles.y];PAD.active=true;
    listeners.mousemove({buttons:0,target:cv,movementX:100,movementY:30});
    result.noDrag=FREECAM.angles.x===before[0]&&FREECAM.angles.y===before[1]&&PAD.active;
  }
  listeners.mousemove({buttons:1,target:cv,movementX:mouse.dx,movementY:mouse.dy});
  function dead(x,y,d){let m=Math.hypot(x,y);if(m<d)return [0,0];let k=Math.min(1,(m-d)/(1-d))**1.5/m;return [x*k,y*k]}
  [PAD.lx,PAD.ly]=dead(frame.rawLx,frame.rawLy,frame.dead);
  [PAD.rx,PAD.ry]=dead(frame.rawRx,frame.rawRy,frame.dead);
  freecamUpdate(frame.dt);
  result.final=[FREECAM.pos.x,FREECAM.pos.y,FREECAM.pos.z];
  result.angles=[FREECAM.angles.x,FREECAM.angles.y,FREECAM.angles.z];
  result.quaternion=[cam.quaternion.x,cam.quaternion.y,cam.quaternion.z,cam.quaternion.w];
  stopFreecam(false);
  if(G.freecam!==false)throw Error('source stop failed');
  if(start.testEdges){
    startFreecam();const event=(code,repeat=false)=>({code,repeat,target:{tagName:'BODY',id:'body'},ctrlKey:false,altKey:false,metaKey:false,preventDefault(){}});
    listeners.keydown(event('KeyB',true)); if(!G.freecam)throw Error('repeat B exited');
    listeners.keydown(event('KeyB')); result.keyToggleShip=!G.freecam&&!G.released&&shown===0;
    startFreecam(); listeners.keydown(event('Escape')); result.escDeck=!G.freecam&&shown===1;
    startFreecam(); listeners.blur(); result.blurDeck=!G.freecam&&shown===2;
    BP.freecam=3;BP.menu=9;PAD.prev=[];PAD.b=[];startFreecam();PAD.b[3]=true;padFreecamEdge();
    result.padToggleShip=!G.freecam&&!G.released&&shown===2;
    PAD.b=[];startFreecam();PAD.b[9]=true;padFreecamEdge();
    result.padMenuDeck=!G.freecam&&shown===3;
  }
}`,
    ctx,
    { timeout: 3000 },
  );
  return ctx.result;
}
const cases = [
  [
    { ship: [0, 0, 0], q: [0, 0, 0, 1], radius: 3, admitted: true, testEdges: true },
    { dx: 120, dy: -45, sens: 1.25, inv: false },
    {
      dt: 0.1,
      rawLx: 0.5,
      rawLy: 0.25,
      rawRx: 0.3,
      rawRy: -0.2,
      dead: 0.15,
      padSens: 1.2,
      padInv: false,
      strafeR: 1,
      strafeL: 0,
      up: 1,
      down: 0,
      back: 0,
      forward: 1,
      boost: true,
      bound: 1000,
    },
  ],
  [
    { ship: [9999998, 200, -10000003], q: [0, 0, 0, 1], radius: 2, admitted: true },
    { dx: -20, dy: 1500, sens: 3, inv: true },
    {
      dt: 0.016,
      rawLx: 0,
      rawLy: 0,
      rawRx: -0.9,
      rawRy: 0.1,
      dead: 0.35,
      padSens: 2,
      padInv: true,
      strafeR: 0,
      strafeL: 1,
      up: 0,
      down: 1,
      back: 1,
      forward: 0,
      boost: false,
      bound: 3300,
    },
  ],
  [
    { ship: [100, 10, -20], q: [0, 0.479425538604203, 0, 0.8775825618903728], radius: 5, admitted: true },
    { dx: 4, dy: 5, sens: 0.2, inv: false },
    {
      dt: 0.08,
      rawLx: 0,
      rawLy: 0,
      rawRx: 0,
      rawRy: 0,
      dead: 0.15,
      padSens: 1,
      padInv: false,
      strafeR: 0,
      strafeL: 0,
      up: 0,
      down: 0,
      back: 0,
      forward: 1,
      boost: false,
      bound: 1000,
    },
  ],
  [
    { ship: [0, 0, 0], q: [0, 0, 0, 1], radius: 3, admitted: false, alive: false },
    { dx: 0, dy: 0, sens: 1, inv: false },
    {
      dt: 0.1,
      rawLx: 0,
      rawLy: 0,
      rawRx: 0,
      rawRy: 0,
      dead: 0.15,
      padSens: 1,
      padInv: false,
      strafeR: 0,
      strafeL: 0,
      up: 0,
      down: 0,
      back: 0,
      forward: 0,
      boost: false,
      bound: 1000,
    },
  ],
];
for (const guard of [
  { alive: false },
  { xr: true },
  { renderer: false },
  { network: false },
  { mode: 'menu' },
  { sector: null },
  { tutorial: true },
  { hack: true },
  { countdown: 1 },
  { capture: true },
  { top: true },
  { overlay: true },
  { overlay: true, menu: true, admitted: true },
  { dialog: true },
  { editable: true },
]) {
  const start = { ship: [0, 0, 0], q: [0, 0, 0, 1], radius: 3, admitted: false, ...guard };
  cases.push([
    start,
    { dx: 0, dy: 0, sens: 1, inv: false },
    {
      dt: 0.016,
      rawLx: 0,
      rawLy: 0,
      rawRx: 0,
      rawRy: 0,
      dead: 0.15,
      padSens: 1,
      padInv: false,
      strafeR: 0,
      strafeL: 0,
      up: 0,
      down: 0,
      back: 0,
      forward: 0,
      boost: false,
      bound: 1000,
    },
  ]);
}
for (let i = 0; i < 150; i++) {
  let angle = i * 0.07,
    q = [0, Math.sin(angle / 2), 0, Math.cos(angle / 2)];
  let start = {
    ship: [((i * 73) % 2100) - 1050, ((i * 91) % 830) - 415, ((i * 59) % 2200) - 1100],
    q,
    radius: 1 + (i % 8),
    admitted: true,
  };
  let mouse = { dx: ((i * 17) % 320) - 160, dy: ((i * 23) % 270) - 135, sens: 0.2 + (i % 20) * 0.14, inv: !!(i % 2) };
  let frame = {
    dt: i % 5 === 0 ? 0 : 0.005 + (i % 10) * 0.011,
    rawLx: ((i % 11) - 5) / 5,
    rawLy: ((i % 7) - 3) / 3,
    rawRx: ((i % 13) - 6) / 6,
    rawRy: ((i % 9) - 4) / 4,
    dead: 0.05 + (i % 7) * 0.05,
    padSens: 0.4 + (i % 9) * 0.2,
    padInv: !!(i % 3),
    strafeR: i % 3 === 0 ? 1 : 0,
    strafeL: i % 7 === 0 ? 1 : 0,
    up: i % 4 === 0 ? 1 : 0,
    down: i % 6 === 0 ? 1 : 0,
    back: i % 11 === 0 ? 1 : 0,
    forward: i % 2 === 0 ? 1 : 0,
    boost: !!(i % 2),
    bound: i % 3 === 0 ? 1000 : 3300,
  };
  cases.push([start, mouse, frame]);
}
// Ship quaternion may carry pitch AND roll; source YXZ extraction must preserve them.
function shipEuler(pitch, yaw, roll) {
  const a = Math.cos(pitch / 2),
    b = Math.cos(yaw / 2),
    c = Math.cos(roll / 2);
  const x = Math.sin(pitch / 2),
    y = Math.sin(yaw / 2),
    z = Math.sin(roll / 2);
  return [x * b * c + a * y * z, a * y * c - x * b * z, a * b * z - x * y * c, a * b * c + x * y * z];
}
for (const [pitch, yaw, roll] of [
  [0.35, 0.72, -0.48],
  [-0.8, -2.1, 1.3],
  [Math.PI / 2, 0.3, 0.25],
]) {
  cases.push([
    { ship: [345.123, -55.7, -290.4], q: shipEuler(pitch, yaw, roll), radius: 4, admitted: true },
    { dx: -15, dy: 30, sens: 1.8, inv: false },
    {
      dt: 0.025,
      rawLx: 0.1,
      rawLy: 0.6,
      rawRx: -0.3,
      rawRy: 0.6,
      dead: 0.15,
      padSens: 1.2,
      padInv: true,
      strafeR: 1,
      strafeL: 0,
      up: 1,
      down: 0,
      back: 0,
      forward: 0,
      boost: false,
      bound: 1000,
    },
  ]);
}
for (const [start, mouse, frame] of cases) rows.push({ start, mouse, frame, ...run(start, mouse, frame) });
const out = { sourceSha256: crypto.createHash('sha256').update(original).digest('hex'), rows };
assert(
  rows[0].started &&
    rows[0].noDrag &&
    rows[0].keyToggleShip &&
    rows[0].escDeck &&
    rows[0].blurDeck &&
    rows[0].padToggleShip &&
    rows[0].padMenuDeck,
);
assert(!rows[3].started && rows.slice(4, 13).every(x => !x.started) && rows[16].started);
console.log(
  'PASS original keyboard B/repeat/Esc/blur/drag-gated mouse and pad freecam/Menu/Start shortcuts; overlay menu exception',
);
fs.writeFileSync(process.argv[2], JSON.stringify(out, null, 2) + '\n');
console.log('PASS ' + rows.length + ' original _freecam.js executed rows, sha256=' + out.sourceSha256);
