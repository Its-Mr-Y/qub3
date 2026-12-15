'use strict';
// Execute unchanged authoritative Node target-field branch; no socket, process or persistence.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const start = server.indexOf(
  '    if (\n      num(m.tg) &&',
  server.indexOf("  if (m.t === 'in') {", server.indexOf('function handle(c, m) {')),
);
const end = server.indexOf('    return;\n  }', start);
assert(start > 0 && end > start && server.slice(start, end).includes('s.tgt = S.targetable(t)'));
const targetBranch = new Function('m', 's', 'c', 'S', 'M', 'num', server.slice(start, end));
const T = require(path.join(root, 'node_modules/three/build/three.cjs'));
const S = require(path.join(root, 'shared.js'))(T);
const native = require(path.join(root, 'native-protocol.cjs'));
const negotiated = native.negotiate({ name: native.NAME, major: 1, minor: 4 }, true).protocol;
assert.equal(negotiated.features.includes('combat-fire'), true);
let checks = 0;
function run(tg, actor, proto = negotiated) {
  const own = { id: 7, team: 0, alive: true },
    c = { native: proto },
    m = { tg, hit: 999, damage: 999, credits: 999 },
    M = { ships: actor ? [actor] : [] };
  targetBranch(m, own, c, S, M, x => typeof x === 'number' && Number.isFinite(x));
  checks++;
  return own.tgt;
}
const eligible = { id: 9, team: 1, alive: true, engineOff: false, ckT: 0, flareT: 0 };
assert.equal(run(9, eligible), eligible, 'source accepts only real opposite-team target');
for (const v of [-1, 1.5, Number.MAX_SAFE_INTEGER + 1, '9', null, NaN, Infinity])
  assert.equal(run(v, eligible), undefined, `invalid or absent target ${v} never grants one`);
for (const change of [{ team: 0 }, { alive: false }, { engineOff: true }, { ckT: 1 }, { id: 10 }])
  assert.equal(
    run(9, { ...eligible, ...change }),
    null,
    'server rejects same-team, dead, cloaked, engine-off or mismatched ID',
  );
for (const proto of [
  { minor: 4, features: [] },
  { minor: 4, features: ['hub-flight'] },
])
  assert.equal(run(9, eligible, proto), undefined, 'minor4 without combat capability refuses target');
assert.equal(run(0, eligible), null, 'zero clear never grants absent target');
console.log(
  `PASS SourceServerTargetGuard: ${checks} original server-target branch cases; outcomes remain Node-authoritative`,
);
