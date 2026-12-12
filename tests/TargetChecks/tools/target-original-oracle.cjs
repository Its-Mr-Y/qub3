'use strict';
// Executes unchanged original picker, playerCtl target-only lead, shared lockStep and leadPt.
// Input trace comes from the ACTUAL installed Game/Predictor pre-/post-Step states.
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm');
const assert = require('node:assert/strict'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../../..');
for (const [p, pin] of Object.entries({
  'shared.js': '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa',
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'public/_partC.js': '7788879635121674a217fc6fcf5298be6b06864a286bff7e09efbd22b041da9a',
}))
  assert.equal(
    crypto
      .createHash('sha256')
      .update(fs.readFileSync(path.join(root, p)))
      .digest('hex'),
    pin,
    p + ' changed: review source',
  );
const T = require(path.join(root, 'node_modules/three/build/three.cjs'));
const S = require(path.join(root, 'shared.js'))(T);
const text = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
function block(a, b) {
  assert.equal(text.split(a).length, 2);
  let start = text.indexOf(a),
    end = text.indexOf(b, start + a.length);
  assert(end > start);
  return text.slice(start, end);
}
const env = {
  S,
  T,
  G: { mode: 'hub', ships: [] },
  clamp: (n, a, b) => Math.max(a, Math.min(b, n)),
  fwdOf: S.fwdOf,
  _f: new T.Vector3(),
  _d: new T.Vector3(),
  _a: new T.Vector3(),
  _l: new T.Vector3(),
  _t: new T.Vector3(),
  _qa: new T.Quaternion(),
};
const pick = vm.runInNewContext('(' + block('function pickTarget(s) {', '\nconst SKB =') + ')', env);
const aim = vm.runInNewContext(
  '(function(s,c){' + block('  fwdOf(s, _f);\n  c.aim = _f.clone();', "  c.fire = act('fire1');") + 'return c;})',
  env,
);
let rows = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
let s = {
  id: 7,
  team: 0,
  alive: true,
  pos: new T.Vector3(),
  vel: new T.Vector3(),
  q: new T.Quaternion(),
  lo: { hull: 'recon', wep: 'kinetic', wep2: 'rocket' },
  sgT: 0,
  lockX: undefined,
  lkT: 0,
  lk: null,
  lkTo: null,
  tgt: null,
};
let t = {
  id: 9,
  team: 1,
  alive: true,
  engineOff: false,
  ckT: 0,
  flareT: 0,
  hid: false,
  lo: { hull: 'recon' },
  pos: new T.Vector3(),
  vel: new T.Vector3(),
  q: new T.Quaternion(),
};
env.G.ships = [s, t];
let checks = 0;
const eq = (a, b, label) => {
  checks++;
  assert.equal(a, b, label);
};
const near = (a, b, label) => {
  checks++;
  assert(Math.abs(a - b) <= 1e-7 * Math.max(1, Math.abs(a), Math.abs(b)), `${label} ${a} != ${b}`);
};
const vec = (a, b, label) => a.forEach((v, i) => near(v, b[i], label + i));
for (let i = 0; i < rows.length; i++) {
  let f = rows[i];
  s.pos.fromArray(f.preP);
  s.vel.fromArray(f.preV);
  s.q.fromArray(f.preQ);
  t.pos.fromArray(f.targetP);
  t.vel.fromArray(f.targetV);
  pick(s);
  eq(s.tgt?.id || 0, f.selected, `frame${i} selection`);
  eq(s.lk?.id || 0, f.lockedBefore, `frame${i} prior lock`);
  let c = aim(s, { yaw: 0, pitch: 0 });
  vec(c.aim.toArray(), f.primary, `frame${i} primary`);
  vec(c.aim2.toArray(), f.secondary, `frame${i} secondary`);
  near(c.yaw, f.yaw, `frame${i} yaw`);
  near(c.pitch, f.pitch, `frame${i} pitch`);
  s.pos.fromArray(f.postP);
  s.vel.fromArray(f.postV);
  s.q.fromArray(f.postQ);
  S.lockStep(s, 0.02);
  eq(s.lk?.id || 0, f.lockedAfter, `frame${i} after lock`);
  near(s.lk === s.tgt && s.lk ? 1 : Math.max(0, Math.min(1, s.lkT / 0.9)), f.progress, `frame${i} progress`);
  const lead = S.leadPt(s, t, S.pspd(s, 0), new T.Vector3());
  vec(lead.toArray(), f.lead, `frame${i} after step lead`);
}
const sourceClock = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const clockExpression = sourceClock.match(/dt = Math\.min\(0\.05, raw \/ 1000\) \|\| 0\.016;/);
assert(clockExpression, 'original browser frame clock expression unchanged');
const browserClock = new Function('raw', 'let ' + clockExpression[0] + 'return dt;');
const coreClock = JSON.parse(fs.readFileSync(process.argv[2].replace(/\.json$/, '.clock.json'), 'utf8'));
for (const row of coreClock)
  near(browserClock(row.rawSeconds * 1000), row.lockSeconds, 'source RAF lock delta ' + row.rawSeconds);
eq(coreClock.length, 6, 'source clock positive/zero boundary samples');
const facts = JSON.parse(fs.readFileSync(process.argv[2].replace(/\.json$/, '.facts.json'), 'utf8'));
for (const x of facts) {
  const owner = { lo: { hull: x.hull, wep: x.primary, wep2: x.secondary }, sgT: x.siege };
  near(S.srange(owner, 0), x.range0, 'source range slot0');
  near(S.srange(owner, 1), x.range1, 'source range slot1');
  near(S.pspd(owner, 0), x.speed0, 'source projectile speed slot0');
  near(S.pspd(owner, 1), x.speed1, 'source projectile speed slot1');
}
eq(facts.length, 512, 'reviewed 16 hull x four guns x two slots x Siege');
eq(rows.length, 60, 'bounded actual-Core frames');
eq(rows[0].lockedAfter, 0, 'zero initial lock');
eq(rows[59].lockedAfter, 9, 'positive lock');
console.log(
  `PASS OriginalTargetOracle: ${checks} unchanged-JS comparisons over ${rows.length} installed-Core frames + ${facts.length} known weapon tuples`,
);
