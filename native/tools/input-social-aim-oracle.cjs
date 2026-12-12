'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..'),
  partB = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
console.log('original _partB sha256 ' + crypto.createHash('sha256').update(partB).digest('hex'));
const a = partB.indexOf('function invitePilot() {'),
  z = partB.indexOf('function acceptInvite() {', a);
assert(a >= 0 && z > a);
const original = partB.slice(a, z);
const run = vm.runInNewContext(
  `class V{constructor(x=0,y=0,z=0){this.x=x;this.y=y;this.z=z;}clone(){return new V(this.x,this.y,this.z)}sub(v){this.x-=v.x;this.y-=v.y;this.z-=v.z;return this}length(){return Math.hypot(this.x,this.y,this.z)}dot(v){return this.x*v.x+this.y*v.y+this.z*v.z}}
const T={Vector3:V},S={fwdOf:()=>new V(0,0,-1)},P={vpos:new V()},G={ships:[]};let sent=0;const clamp=(v,a,b)=>Math.max(a,Math.min(v,b)),inSector=()=>true,centerMsg=()=>{},send=m=>{sent=m.id};
${original}
function run(ships){sent=0;G.ships=[P,...ships.map(s=>({id:s[0],human:!!s[1],alive:!!s[2],pos:new V(s[3],s[4],s[5])}))];invitePilot();return sent}run`,
  {},
  { timeout: 2000 },
);
const scenarios = [
  [
    [1, 1, 1, 0, 0, -30],
    [2, 1, 1, 0, 0, -50],
  ],
  [
    [1, 1, 1, 150, 0, -550],
    [2, 1, 1, 5, 0, -130],
  ],
  [
    [1, 1, 1, 20, 0, -80],
    [2, 1, 1, 0, 0, -600],
  ],
  [
    [1, 1, 1, 0, 0, -600],
    [2, 1, 1, 0, 0, -599],
  ],
  [[1, 1, 1, 350, 0, -10]],
  [
    [1, 1, 1, 0, 0, -1],
    [2, 1, 1, 0, 0, -2],
  ],
  [
    [1, 0, 1, 0, 0, -50],
    [2, 1, 1, 0, 0, -80],
  ],
  [
    [1, 1, 0, 0, 0, -50],
    [2, 1, 1, 0, 0, -80],
  ],
  [[1, 1, 1, 0, 0, 40]],
];
let seed = 123456789;
function rnd() {
  seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
  return seed / 4294967296;
}
for (let i = 0; i < 250; i++) {
  let row = [];
  for (let n = 0; n < 4; n++)
    row.push([
      n + 1,
      rnd() > 0.2 ? 1 : 0,
      rnd() > 0.2 ? 1 : 0,
      +(rnd() * 1100 - 550).toFixed(3),
      +(rnd() * 1100 - 550).toFixed(3),
      +(rnd() * 1150 - 600).toFixed(3),
    ]);
  scenarios.push(row);
}
const rows = scenarios.map(s => [run(s), ...s.map(x => x.join(','))].join(';'));
if (process.env.QUB3_SOCIAL_ROWS) fs.writeFileSync(process.env.QUB3_SOCIAL_ROWS, JSON.stringify(rows));
assert(rows.some(x => x.startsWith('0;')) && rows.some(x => x.startsWith('1;')));
const dotnet = process.env.QUB3_DOTNET || process.env.DOTNET || 'dotnet';
const result = spawnSync(
  dotnet,
  ['run', '--project', path.join(root, 'native/tests/InputSocialAimChecks/InputSocialAimChecks.csproj'), '--', ...rows],
  { encoding: 'utf8', timeout: 80000 },
);
assert.equal(result.status, 0, result.stderr + '\n' + result.stdout);
process.stdout.write(result.stdout);
console.log('PASS original invitePilot actually executed with typed native selector');
