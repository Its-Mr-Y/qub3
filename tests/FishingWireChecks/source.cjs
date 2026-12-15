'use strict';
// Execute the current shipping protocol and server normalizer against the immutable
// pre-change Git blob. Do not substitute copied Game/authority methods.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const { execFileSync } = require('node:child_process');
const root = path.join(__dirname, '../..');
const N = require(path.join(root, 'native-protocol.cjs'));
const baseline = execFileSync('git', ['show', 'e4c179e97961386e814ec8e62c333bc145ff2450:native-protocol.cjs'], {
  cwd: root,
  encoding: 'utf8',
});
const previous = { exports: {} };
vm.runInNewContext(
  baseline,
  { require, __dirname: root, module: previous, exports: previous.exports, Set, Math, Number },
  { filename: 'base-native-protocol.cjs' },
);
const B = previous.exports;
const req = minor => ({ name: 'qub3-native', major: 1, minor });
let checks = 0;
function eq(a, b, label) {
  assert.deepEqual(JSON.parse(JSON.stringify(a)), JSON.parse(JSON.stringify(b)), label);
  checks++;
}
function ok(v, label) {
  assert.ok(v, label);
  checks++;
}
for (let i = 0; i <= 5; i++) {
  const now = N.negotiate(req(i), true).protocol,
    old = B.negotiate(req(i), true).protocol;
  eq(now, old, `legacy/1.${i} welcome`);
  eq(N.inputMask(now), B.inputMask(old), `legacy/1.${i} mask`);
  for (const op of ['fishx', 'fishTag', 'fishKeep', 'fishMark']) eq(N.allows(now, op), false, `1.${i} forbids ${op}`);
}
eq(N.negotiate(undefined, true), B.negotiate(undefined, true), 'browser legacy');
const p = N.negotiate(req(6), true).protocol;
ok(
  p.minor === 6 && p.features.includes('skill-requests') && p.features.includes('fishing-intent'),
  'both features advertised',
);
eq(N.inputMask(p), N.inputMask(N.negotiate(req(5), true).protocol) | 32, 'only bit32 added');
for (const removed of ['fishing-intent', 'skill-requests']) {
  const stripped = { ...p, features: p.features.filter(f => f !== removed) };
  if (removed === 'fishing-intent') {
    ok(!(N.inputMask(stripped) & 32), 'capability independent mask');
    ok(!N.fishing(stripped), 'capability independent gate');
    for (const op of ['fishx', 'fishTag', 'fishKeep', 'fishMark'])
      ok(!N.allows(stripped, op), 'capability independent operation');
  } else ok(!(N.inputMask(stripped) & (4 | 8 | 16)), '1.5 capability independent mask');
}
for (const op of ['fishx', 'fishTag', 'fishKeep', 'fishMark']) ok(N.allows(p, op), `1.6 ${op}`);
for (const op of ['hack', 'hackx', 'mine', 'loot', 'damage', 'fire']) ok(!N.allows(p, op), `no new ${op}`);
const source = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const oldSource = execFileSync('git', ['show', 'e4c179e97961386e814ec8e62c333bc145ff2450:server.js'], {
  cwd: root,
  encoding: 'utf8',
});
for (const name of ['fishIn', 'fishSend', 'fishDone', 'fishEnd', 'peachDecision', 'peachFollows', 'peachMark']) {
  const start = `  ${name}(`;
  function method(s) {
    const i = s.indexOf(start);
    assert.ok(i > 0);
    const j = s.indexOf('\n  }', i);
    assert.ok(j > i);
    return s.slice(i, j + 4);
  }
  eq(method(source), method(oldSource), `original ${name} unchanged`);
}
const start = source.indexOf(
  '    const cl = x => (num(x) ? S.clamp(x, -1, 1) : 0);',
  source.indexOf("if (m.t === 'in')"),
);
const end = source.indexOf('      s.inQ.push(cmd);', start) + '      s.inQ.push(cmd);'.length;
ok(start > 0 && end > start, 'extract current sanitizer');
const normalize = vm.runInNewContext('(function(m,s,M,S,NATIVE,num){' + source.slice(start, end) + '\n  }\n})', {
  Number,
});
const S = { THROTTLE_STOP_FLAG: 512, THR_MIN: -0.45, clamp: (v, lo, hi) => Math.min(hi, Math.max(lo, v)) };
function input(protocol, flags, rig, sector = 'haven') {
  const s = { human: { native: protocol }, inQ: [], spawnN: 7, fb: rig ? { fish: { range: 30 } } : null };
  const m = { c: [[1, 0, 0, 0, 0, 0, 0.8, false, flags, 321, 0, 0, -1, 0, 0, -1]] };
  normalize(m, s, { sector }, S, N, x => typeof x === 'number' && Number.isFinite(x));
  return s.inQ[0];
}
eq(input(p, 33, true)[8], 33, 'fitted primary');
eq(input(p, 0, true).length, 9, 'release');
eq(input(p, 33, false)[8], 0, 'unfitted no mining/fire');
eq(input(p, 33, true, null)[8], 0, 'hub no fire');
for (const bits of [32, 34, 35, 34 | 4 | 64]) ok((input(p, bits, true)[8] & 35) === 0, `malformed tool ${bits}`);
eq(input(p, 34 | 4 | 64, true)[8], 4 | 64, 'skills and brake preserved');
eq(input(p, 1, false)[8], 1, 'combat unmodified');
eq(input(N.negotiate(req(5), true).protocol, 33, true)[8], 1, '1.5 mask unchanged');
const begin = source.indexOf("  if (m.t === 'fishx') {");
const finish = source.indexOf("  if (m.t === 'hackx') {", begin);
ok(begin > 0 && finish > begin, 'extract current dispatch');
const route = vm.runInNewContext('(function(c,m,M,s,NATIVE){' + source.slice(begin, finish) + '\n})');
const calls = [],
  M = {
    id: 42,
    sector: 'haven',
    peachSites: [1],
    fishEnd: () => calls.push('exit'),
    peachDecision: (s, tag, release) => calls.push((release ? 'tag:' : 'keep:') + tag),
    peachMark: (s, tag) => calls.push('mark:' + tag),
  },
  ship = { spawnN: 7 };
for (const [t, tag] of [
  ['fishx', null],
  ['fishTag', 'token'],
  ['fishKeep', 'token'],
  ['fishMark', 'token'],
]) {
  for (const [mid, sp] of [
    [41, 7],
    [42, 6],
    [undefined, 7],
    [42, undefined],
    ['42', 7],
    [42, '7'],
    [43, 8],
  ])
    route({ native: p }, { t, tag, mid, sp }, M, ship, N);
  eq(calls.length, 0, `stale/malformed ${t}`);
}
for (const [t, tag] of [
  ['fishx', null],
  ['fishTag', 'token'],
  ['fishKeep', 'token'],
  ['fishMark', 'token'],
])
  route({ native: p }, { t, tag, mid: 42, sp: 7 }, M, ship, N);
eq(calls, ['exit', 'tag:token', 'keep:token', 'mark:token'], 'authority dispatch');
route({ native: null }, { t: 'fishx' }, M, ship, N);
eq(calls.at(-1), 'exit', 'browser unchanged');
console.log('PASS', checks, 'source/baseline protocol and authority checks');
