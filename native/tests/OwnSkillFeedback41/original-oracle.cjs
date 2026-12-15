'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  assert = require('node:assert/strict'),
  crypto = require('node:crypto');
const root = path.resolve(__dirname, '../../..'),
  shared = fs.readFileSync(path.join(root, 'shared.js'), 'utf8'),
  browser = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const THREE = require(process.env.QUB3_THREE_PATH || path.join(root, 'node_modules/three'));
const S = require(path.join(root, 'shared.js'))(THREE);
assert.equal(typeof S.useSkill, 'function');
let checks = 0;
function check(v) {
  checks++;
  assert.ok(v);
}
function ship(hull = 'fighter') {
  return {
    alive: true,
    lo: { hull },
    cd: [0, 0, 0],
    rcT: 0,
    thT: 0,
    heat: 0,
    heat2: 0,
    vel: { x: 1 },
    q: { w: 1 },
    r: 3,
    vpos: { x: 100 },
    pos: { x: 0 },
  };
}
const recall = ship('anchor');
recall.rcT = 5;
recall.thT = 2;
check(S.useSkill(recall, 2) === null && recall.cd[2] === 0.3);
for (const hull of [
  'interceptor',
  'recon',
  'fighter',
  'engineer',
  'lancer',
  'frigate',
  'harpoon',
  'mirage',
  'aegis',
  'prism',
  'sapper',
  'breaker',
  'breacher',
  'anchor',
  'oracle',
  'furnace',
]) {
  const s = ship(hull),
    key = S.useSkill(s, 2);
  check(typeof key === 'string');
  check(S.useSkill(s, 2) === null);
  s.cd[2] = 0;
  s.alive = false;
  check(S.useSkill(s, 2) === null);
}
// Verbatim source prefix through fly (collision/guns not under this feature).
const a = browser.indexOf('function applyCmd(s, c, replay) {'),
  b = browser.indexOf('  S.collide(', a);
assert.ok(a >= 0 && b > a);
const source = browser.slice(a, b) + '}\n';
let calls = [];
const context = {
  S: {
    useSkill: S.useSkill,
    fly(s) {
      calls.push('fly');
      s.pos.x = 500;
    },
  },
  STEP: 1 / 60,
  skillFx(s, k) {
    calls.push([k, s.vpos.x, s.vel.x, s.q.w, s.r]);
  },
};
vm.runInNewContext(source + ';globalThis.invoke=applyCmd;', context);
const cmd = [1, 0, 0, 0, 0, 0, 1, false, 28];
context.invoke(ship(), cmd, false);
check(
  calls.length === 4 &&
    calls[0][0] === 'flare' &&
    calls[1][0] === 'repair' &&
    calls[2][0] === 'overcharge' &&
    calls[3] === 'fly',
);
check(calls[0][1] === 100 && calls[0][2] === 1 && calls[0][3] === 1 && calls[0][4] === 3);
calls = [];
context.invoke(ship(), cmd, true);
check(calls.length === 1 && calls[0] === 'fly');
check(
  browser.indexOf('applyCmd(P, cmd, false);') < browser.indexOf('P.vpos.lerpVectors(P.vprev, P.pos, al).add(P.corr);'),
);
check(browser.includes('const pos = s === P ? P.vpos : s.pos,\n    at = s === P ? null : pos,'));
console.log(
  JSON.stringify(
    {
      pass: true,
      checks,
      source:
        'actual original shared.useSkill +verbatim applyCmd preflight prefix; fly/skillFx observation ports synthetic',
      sharedSha256: crypto.createHash('sha256').update(shared).digest('hex'),
      browserSha256: crypto.createHash('sha256').update(browser).digest('hex'),
      EditorPlayerSpeaker: false,
    },
    null,
    2,
  ),
);
