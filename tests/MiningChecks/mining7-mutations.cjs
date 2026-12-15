'use strict';
// Independent semantic wrong-variant checks. Mutate only scratch source, never a
// committed Game/server or a fixture. Each mutation must fail an actual mining7 path.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.join(__dirname, '../..');
const source = fs.readFileSync(path.join(root, 'native-protocol.cjs'), 'utf8');
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const S = require(path.join(root, 'shared.js'))(require('three'));
const req7 = { name: 'qub3-native', major: 1, minor: 7 };
const load = code => {
  const m = { exports: {} };
  vm.runInNewContext(code, { module: m, exports: m.exports, require, __dirname: root, Math, Number, Set });
  return m.exports;
};
const current = load(source),
  p = current.negotiate(req7, true).protocol;
assert.equal(current.miningFlags(p, 34, null, 'haven', { tool: 'mlaser2' }, S.CRAFT), 34);
assert.equal(current.miningFlags(p, 33, null, 'hub', { tool: null }, S.CRAFT), 33);
let checks = 0;
const variants = [
  [
    source.replace('minor: Math.min(request.minor, MINOR),', 'minor: Math.min(request.minor, 6),'),
    n => n.negotiate(req7, true).protocol.minor !== 7,
    'downgraded 7',
  ],
  [
    source.replace('if (!sector || !(flags & 3))', "if (!sector || sector === 'hub' || !(flags & 3))"),
    n => n.miningFlags(p, 33, null, 'hub', { tool: null }, S.CRAFT) !== 33,
    'wrong Hub tool rejection',
  ],
  [
    source.replace(" || !Object.hasOwn(fit, 'tool')", ''),
    n => n.miningFlags(p, 33, null, 'hub', {}, S.CRAFT) !== 0,
    'missing fitted tool treated as known empty',
  ],

  [
    source.replace("catalog[tool].fam === 'mlaser'", "catalog[tool].fam === 'rig'"),
    n => n.miningFlags(p, 34, null, 'haven', { tool: 'mlaser2' }, S.CRAFT) !== 34,
    'wrong tool family',
  ],
  [
    source.replace("catalog[tool].fam === 'mlaser'", "catalog[tool].fam === 'mlaser' || true"),
    n => n.miningFlags(p, 33, null, 'haven', { tool: 'rig1' }, S.CRAFT) !== 0,
    'invalid rig as mining laser',
  ],
];
for (const [changed, fails, reason] of variants) {
  assert.notEqual(changed, source, reason + ' mutation applied');
  assert.ok(fails(load(changed)), reason + ' caught by semantic control');
  checks++;
}
const marker = 'NATIVE.miningFlags(s.human.native, fb, s.fb?.fish, M.sector, s.human.prof?.fit, S.CRAFT)';
assert.ok(server.includes(marker), 'actual server calls mining-aware guard');
const changed = server.replace(marker, 'NATIVE.fishingFlags(s.human.native, fb, s.fb?.fish, M.sector)');
const from = code => {
  const i = code.indexOf('    const cl = x => (num(x) ? S.clamp(x, -1, 1) : 0);', code.indexOf("if (m.t === 'in')"));
  const j = code.indexOf('      s.inQ.push(cmd);', i) + '      s.inQ.push(cmd);'.length;
  assert(i > 0 && j > i);
  return vm.runInNewContext('(function(m,s,M,S,NATIVE,num){' + code.slice(i, j) + '\n  }\n})', { Number });
};
const admit = (normalizer, flags) => {
  const s = { human: { native: p, prof: { fit: { tool: 'mlaser2' } } }, fb: {}, spawnN: 7, inQ: [] };
  normalizer(
    { c: [[1, 0, 0, 0, 0, 0, 0, false, flags, 100, 0, 0, -1, 0, 0, -1]] },
    s,
    { sector: 'haven' },
    S,
    current,
    n => typeof n === 'number' && Number.isFinite(n),
  );
  return s.inQ[0][8];
};
assert.equal(admit(from(server), 34), 34, 'actual server retains mining secondary');
assert.notEqual(admit(from(changed), 34), 34, 'server6 fallback mutation denied by live normalizer');
checks++;
console.log('Mining7 semantic wrong-variant controls=' + checks);
