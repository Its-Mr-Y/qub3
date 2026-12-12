'use strict';
// Executes installed protocol1.10 guards and original <=7 coexistence, not a model copy.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const root = path.join(__dirname, '../../..');
const N = require(path.join(root, 'native-protocol.cjs'));
const { execFileSync } = require('node:child_process');
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const base = execFileSync('git', ['show', 'f7b7c01f90a6126f6538422f6b1d95e437d3afd9:server.js'], {
  cwd: root,
  encoding: 'utf8',
});
function originalMethod(code, name) {
  const a = code.indexOf('  ' + name + '(');
  const b = code.indexOf('\n  }', a);
  assert(a > 0 && b > a, 'original source method ' + name);
  return code.slice(a, b + 4);
}
let checks = 0;
for (const name of ['hackStart', 'hackEnd'])
  assert.equal(
    originalMethod(server, name),
    originalMethod(base, name),
    'unchanged original Node server authority: ' + name,
  );
const yes = (ok, name) => {
  assert.ok(ok, name);
  checks++;
};
const eq = (got, want, name) => {
  assert.deepEqual(got, want, name);
  checks++;
};
const protocols = {};
for (const minor of [2, 3, 4, 5, 6, 7, 8, 9, 10, 11]) {
  const protocol = N.negotiate({ name: 'qub3-native', major: 1, minor }, true).protocol;
  protocols[minor] = protocol;
  eq(protocol.minor, minor, 'real inherited minor without invented upgrade ' + minor);
  eq(protocol.features.includes('salvage-intent'), minor >= 10, 'salvage only in 10/11 ' + minor);
  eq(protocol.features.includes('mining-intent'), minor >= 7, 'preserve installed mining7 ' + minor);
  yes(!N.allows(protocol, 'hack') === minor < 10, 'hack allowed only with10/11 ' + minor);
  yes(!N.allows(protocol, 'hackdone') === minor < 10, 'done allowed only with10/11 ' + minor);
  yes(!N.allows(protocol, 'hackx') === minor < 10, 'abort allowed only with10/11 ' + minor);
  eq(
    N.inputMask(protocol),
    N.inputMask(protocols[Math.min(minor, 7)] || protocol),
    'salvage cannot extend input bits ' + minor,
  );
}
const legacy = N.negotiate(undefined, false);
yes(legacy.legacy === true, 'original browser protocol remains legacy');
const m = { id: 127, sector: 'drift' },
  s = { alive: true, spawnN: 12, hack: { pz: { w: 5, h: 5 } } };
const full = { mid: 127, sp: 12, t: 'hack', id: 4 };
for (const type of ['hack', 'hackdone', 'hackx']) {
  const request = { ...full, t: type, ...(type === 'hackdone' ? { clicks: Array(25).fill(0) } : {}) };
  yes(N.salvageAction(protocols[10], request, m, s), 'valid scoped ' + type);
  yes(!N.salvageAction(protocols[7], request, m, s), 'version7 rejects ' + type);
  yes(!N.salvageAction(protocols[8], request, m, s), 'social8 rejects ' + type);
  yes(!N.salvageAction(protocols[9], request, m, s), 'match9 rejects ' + type);
  yes(N.salvageAction(null, request, m, s), 'original browser handler unchanged ' + type);
  for (const change of [{ mid: 128 }, { sp: 13 }, { mid: '127' }, { sp: 12.5 }, { sp: null }])
    yes(
      !N.salvageAction(protocols[10], { ...request, ...change }, m, s),
      type + ' refuses stale/malformed identity ' + JSON.stringify(change),
    );
  yes(!N.salvageAction(protocols[10], request, { ...m, sector: null }, s), type + ' refuses Hub');
  yes(!N.salvageAction(protocols[10], request, m, { ...s, alive: false }), type + ' refuses death');
  const withoutFeature = { ...protocols[10], features: protocols[10].features.filter(x => x !== 'salvage-intent') };
  yes(!N.salvageAction(withoutFeature, request, m, s), type + ' refuses missing feature');
}
for (const bad of [NaN, 1.5, '4', -1, Number.MAX_SAFE_INTEGER + 1])
  yes(!N.salvageAction(protocols[10], { ...full, id: bad }, m, s), 'malformed id rejected without Node hackStart');
for (const clicks of [
  [],
  Array(24).fill(0),
  Array(36).fill(0),
  Array(25).fill(4),
  Array(25).fill('0'),
  Array(25).fill(1.5),
])
  yes(
    !N.salvageAction(protocols[10], { ...full, t: 'hackdone', clicks }, m, s),
    'bad answer cannot burn loot before original hackEnd',
  );
for (const type of ['hackdone', 'hackx'])
  yes(
    !N.salvageAction(protocols[10], { ...full, t: type, clicks: Array(25).fill(0) }, m, { ...s, hack: null }),
    'no active source session refuses ' + type,
  );
const result = { t: 'hkr', ok: false, lost: { scrap: 2 }, xp: 3 };
eq(N.salvageReceipt(protocols[7], m, s, result), result, 'version7 original receipt shape');
eq(N.salvageReceipt(null, m, s, result), result, 'browser original receipt shape');
eq(
  N.salvageReceipt(protocols[10], m, s, result),
  { ...result, mid: 127, sp: 12 },
  'version10 scoped result without local outcome assignment',
);
const current = fs.readFileSync(path.join(root, 'native-protocol.cjs'), 'utf8');
function mutant(find, replace, label, probe) {
  assert(current.includes(find), 'mutation seam exists ' + label);
  const module = { exports: {} };
  vm.runInNewContext(current.replace(find, replace), {
    require,
    module,
    exports: module.exports,
    __dirname: root,
    Set,
    Number,
    Math,
    Object,
    Array,
  });
  yes(probe(module.exports), 'semantic wrong-variant detected: ' + label);
}
mutant('message.sp !== ship?.spawnN', 'false', 'ignore own spawn', wrong =>
  wrong.salvageAction(protocols[10], { ...full, sp: 13 }, m, s),
);
mutant(
  "competitive(protocol) &&\n    protocol.minor >= 10 &&\n    protocol.minor <= 11 &&\n    protocol.features.includes('salvage-intent')",
  "protocol.minor >= 7 && protocol.features.includes('mining-intent')",
  'version7 unguarded hacking',
  wrong => wrong.allows(protocols[7], 'hack'),
);
mutant('message.clicks.length === n', 'message.clicks.length >= 0', 'truncated answer burns loot', wrong =>
  wrong.salvageAction(protocols[10], { ...full, t: 'hackdone', clicks: [] }, m, s),
);
console.log('Salvage10 backend capability/scope and three semantic wrong variants: ' + checks + ' PASS');
