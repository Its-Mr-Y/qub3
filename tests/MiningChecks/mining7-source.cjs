'use strict';
// Run checked-out server input normalizer and unchanged original mining method.
// No live service, no client-side yield model and no copied server authority code.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const { execFileSync } = require('node:child_process');
const path = require('node:path');
const root = path.join(__dirname, '../..');
const N = require(path.join(root, 'native-protocol.cjs'));
const T = require(path.join(root, 'node_modules/three/build/three.cjs'));
const S = require(path.join(root, 'shared.js'))(T);
const code = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const old = execFileSync('git', ['show', 'be596e72d9fc433aa8cba3f94bdef86a061d9f75:server.js'], {
  cwd: root,
  encoding: 'utf8',
});
const previous = { exports: {} };
vm.runInNewContext(
  execFileSync('git', ['show', 'be596e72d9fc433aa8cba3f94bdef86a061d9f75:native-protocol.cjs'], {
    cwd: root,
    encoding: 'utf8',
  }),
  { module: previous, exports: previous.exports, require, __dirname: root, Set, Number, Math },
);
const B = previous.exports;
let checks = 0;
const eq = (got, want, reason) => {
  assert.deepEqual(JSON.parse(JSON.stringify(got)), JSON.parse(JSON.stringify(want)), reason);
  checks++;
};
const yes = (condition, reason) => {
  assert.ok(condition, reason);
  checks++;
};
function method(text, name) {
  const start = text.indexOf(`  ${name}(`);
  const end = text.indexOf('\n  }', start);
  yes(start > 0 && end > start, `${name} source exists`);
  return text.slice(start, end + 4);
}
for (const name of ['mine', 'cargo', 'refit', 'fishIn', 'fishEnd', 'fishDone'])
  eq(method(code, name), method(old, name), `unchanged original ${name}`);
const request = minor => ({ name: 'qub3-native', major: 1, minor });
for (let minor = 0; minor <= 6; minor++) {
  const p = N.negotiate(request(minor), true).protocol,
    b = B.negotiate(request(minor), true).protocol;
  eq(p, b, `1.${minor} negotiation unchanged`);
  eq(N.inputMask(p), B.inputMask(b), `1.${minor} mask unchanged`);
  for (const sector of [null, 'haven', 'hub'])
    for (const rig of [null, { range: 140 }])
      for (const flags of [0, 1, 2, 3, 32, 33, 34, 35, 36, 64 | 34])
        eq(
          N.miningFlags(p, flags, rig, sector, { tool: 'mlaser2' }, S.CRAFT),
          B.fishingFlags(b, flags, rig, sector),
          `1.${minor} fish guard unchanged`,
        );
}
const p7 = N.negotiate(request(7), true).protocol;
yes(
  p7.minor === 7 && p7.features.includes('fishing-intent') && p7.features.includes('mining-intent'),
  'explicit7 both features',
);
yes(
  N.inputMask(p7) === 1023 && N.inputMask({ ...p7, features: p7.features.filter(x => x !== 'fishing-intent') }) === 991,
  'mining cannot bypass missing fishing capability',
);
const denied = flags => flags & ~(32 | 1 | 2);
for (const flags of [32, 33, 34, 35, 32 | 4 | 64, 34 | 8 | 256]) {
  eq(N.miningFlags(p7, flags, null, null, {}, S.CRAFT), denied(flags), 'no sector never shoots');
  for (const fit of [null, [], {}, { tool: 'rig1' }, { tool: 'cargo1' }, { tool: 'unknown' }])
    for (const sector of ['haven', 'hub'])
      eq(N.miningFlags(p7, flags, null, sector, fit, S.CRAFT), denied(flags), 'invalid mining fit never shoots');
}
for (const id of [undefined, null, '', 'mlaser2', 'mlaser3', 'mlaser4', 'mlaser5', 'mlaser6']) {
  const fit = { tool: id };
  for (const flags of [33, 34, 35, 33 | 16 | 64])
    for (const sector of ['haven', 'hub'])
      eq(
        N.miningFlags(p7, flags, null, sector, fit, S.CRAFT),
        flags,
        'source standard/upgraded laser in Haven or Hub: either slot mines',
      );
}
eq(N.miningFlags(p7, 33, S.CRAFT.rig1.fx.fish, 'haven', { tool: 'rig1' }, S.CRAFT), 33, '7 retains original rig32|1');
eq(
  N.miningFlags(p7, 34, S.CRAFT.rig1.fx.fish, 'haven', { tool: 'rig1' }, S.CRAFT),
  0,
  '7 rejects rig32|2 without firing',
);
eq(
  N.miningFlags(p7, 33, S.CRAFT.rig1.fx.fish, 'haven', { tool: 'mlaser2' }, S.CRAFT),
  0,
  'stale rig cannot route mine as fish',
);
const start = code.indexOf('    const cl = x => (num(x) ? S.clamp(x, -1, 1) : 0);', code.indexOf("if (m.t === 'in')"));
const end = code.indexOf('      s.inQ.push(cmd);', start) + '      s.inQ.push(cmd);'.length;
yes(start > 0 && end > start, 'actual checked-out server normalizer extracted');
const normalize = vm.runInNewContext('(function(m,s,M,S,NATIVE,num){' + code.slice(start, end) + '\n  }\n})', {
  Number,
});
function admit(protocol, flags, fit, sector = 'haven', rig = null) {
  const s = { human: { native: protocol, prof: { fit } }, spawnN: 7, inLast: 0, inQ: [], fb: rig ? { fish: rig } : {} };
  normalize(
    { c: [[1, 0, 0, 0, 0, 0, 0.8, false, flags, 101, 0, 0, -1, 0, 0, -1]] },
    s,
    { sector },
    S,
    N,
    n => typeof n === 'number' && Number.isFinite(n),
  );
  return s.inQ[0];
}
for (const bits of [33, 34, 35]) {
  eq(admit(p7, bits, { tool: null }, 'hub')[8], bits, 'actual server preserves Hub non-rig tool intent');
  eq(admit(p7, bits, { tool: 'mlaser3' }, 'hub')[8], bits, 'actual server preserves Hub mining laser');
  eq(admit(p7, bits, {}, 'hub')[8], 0, 'actual server rejects unknown tool slot even in Hub');
  eq(admit(p7, bits, { tool: null })[8], bits, 'actual server retains original non-rig tool intent');
  eq(admit(p7, bits, { tool: 'other' })[8], 0, 'actual server denies unknown tool without weapon shot');
  eq(admit(N.negotiate(request(6), true).protocol, bits, { tool: null })[8], 0, '1.6 never mines');
  eq(admit(N.negotiate(request(6), true).protocol, bits, { tool: null }, 'hub')[8], 0, '1.6 Hub never mines');
}
eq(admit(p7, 33, { tool: 'rig1' }, 'haven', S.CRAFT.rig1.fx.fish)[8], 33, 'actual server retains fishing');
eq(admit(p7, 34, { tool: 'rig1' }, 'haven', S.CRAFT.rig1.fx.fish)[8], 0, 'actual server rig secondary never shoots');
console.log('Mining source/normalizer checks=' + checks + '; original mining methods unchanged');
