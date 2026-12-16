'use strict';
const fs = require('fs'),
  path = require('path'),
  vm = require('vm'),
  assert = require('assert/strict'),
  crypto = require('node:crypto');
const C = process.env.C || path.resolve(__dirname, '../../..');
const src = fs.readFileSync(path.join(C, 'server.js'), 'utf8');
const S = require(path.join(C, 'shared.js'))(require(path.join(C, 'node_modules/three')));
const PROG = require(path.join(C, 'progression.js'))(S);
const catalog = JSON.parse(fs.readFileSync(path.join(C, 'native/Unity/Assets/Resources/service-catalog.json')));
const actual = Object.fromEntries(
  Object.entries(S.CRAFT)
    .filter(([, v]) => v.slot)
    .map(([k, v]) => [k, [v.name, v.slot]]),
);
const labels = Object.fromEntries(
  Object.entries(catalog.CRAFT)
    .filter(([, v]) => v.slot)
    .map(([k, v]) => [k, [v.name, v.slot]]),
);
assert.deepEqual(labels, actual, 'installed CRAFT labels must match genuine shared CRAFT');
assert.deepEqual(S.FIT_SLOTS, catalog.FIT_SLOTS);
assert.equal(
  catalog.hash,
  crypto
    .createHash('sha256')
    .update(fs.readFileSync(path.join(C, 'shared.js')))
    .digest('hex'),
  'exported catalog identifies the current source, without becoming a service admission gate',
);
const normalized = fit => {
  const p = { fit, vault: {} };
  // Run the exact server migrate fit normalization statement, not a rewritten expectation.
  const start = src.indexOf('  const f = p.fit || {};\n  p.fit = {};');
  const end = src.indexOf('  if (!p.fitMoved)', start);
  assert(start >= 0 && end > start);
  vm.runInNewContext('(function(p,S){' + src.slice(start, end) + '})', {})(p, S);
  return p.fit;
};
const defaultFit = normalized({});
assert.deepEqual(JSON.parse(JSON.stringify(defaultFit)), Object.fromEntries(S.FIT_SLOTS.map(s => [s, null])));
const fitted = normalized({ tool: 'rig1', util: 'cargo1', mod: 'wtune1', gun1: 'rpod1', gun2: 'rpod1' });
for (const slot of S.FIT_SLOTS) assert(fitted[slot], 'expected original catalog slot ' + slot);
assert.equal(normalized({ gun1: 'cargo1' }).gun1, null, 'wrong slot normalized away');
const pubStart = src.indexOf('function pubProf(p) {');
const pubEnd = src.indexOf('\nfunction refreshCosmetics', pubStart);
assert(pubStart >= 0 && pubEnd > pubStart);
const pubProf = vm.runInNewContext('(' + src.slice(pubStart, pubEnd) + ')', { PROG, PROJECT_REWARDS: true });
const pilot = {
  callsign: 'Oracle',
  fit: fitted,
  cargo: { scrap: 0 },
  vault: { scrap: 0 },
  credits: 0,
  tradeSeq: 0,
  lo: { hull: 'fighter', wep: 'laser', wep2: 'laser' },
  skills: {},
  mounts: {},
  owned: { hull: ['fighter'], wep: ['laser'], shd: ['adaptive'] },
};
PROG.normalize(pilot);
const profile = pubProf(pilot);
assert.deepEqual(JSON.parse(JSON.stringify(profile.fit)), JSON.parse(JSON.stringify(fitted)));
assert.equal(S.fitLo(profile.lo, fitted).wep, S.CRAFT[fitted.gun1].wep);
// Genuine server pubProf shape, with its original default slot values.
const defaults = pubProf({ ...profile, fit: defaultFit });
// The historical synthetic profile remains an input, not a pin of the entire
// modern pubProf/catalog. Replay its consumed fit contract without rewriting it.
const fixture = JSON.parse(fs.readFileSync(path.join(C, 'native/fixtures/fit-profile.json'), 'utf8'));
assert.deepEqual(fixture.slots, S.FIT_SLOTS);
assert.deepEqual(JSON.parse(JSON.stringify(normalized(fixture.profile.fit))), fixture.profile.fit);
assert.deepEqual(JSON.parse(JSON.stringify(pubProf(fixture.profile).fit)), fixture.profile.fit);
assert.deepEqual(JSON.parse(JSON.stringify(pubProf(fixture.defaults).fit)), JSON.parse(JSON.stringify(defaultFit)));
assert.deepEqual(S.fitLo(fixture.profile.lo, fixture.profile.fit), fixture.effective);
for (const [id, label] of Object.entries(fixture.names))
  assert.deepEqual(labels[id], label, 'historical fitted item retains its current label and slot: ' + id);
// Preserve the full historical profile assertions, with only source-justified
// extensions: pubProf now explicitly publishes toolRarities (default {}), and
// CRAFT has additive recipes. No historical fixture/hash is rewritten.
const expected = JSON.parse(JSON.stringify(fixture));
expected.hash = catalog.hash;
expected.names = labels;
expected.profile.toolRarities = {};
expected.defaults.toolRarities = {};
assert.deepEqual(
  JSON.parse(
    JSON.stringify({
      hash: catalog.hash,
      slots: S.FIT_SLOTS,
      profile,
      defaults,
      names: labels,
      effective: S.fitLo(profile.lo, fitted),
    }),
  ),
  expected,
  'complete pubProf oracle, with reviewed additive toolRarities/catalog fields',
);
console.log(
  'PASS live shared/exported catalog, server migrate/pubProf fit execution, historical fit input and mounted-gun distinction',
);

// Hash changes to unrelated shared data cannot revoke service/fit labels. Verify
// the actual compiled label table against every current CRAFT name/slot instead.
const fixed = fs.readFileSync(path.join(C, 'native/Unity/Assets/QUB3/Core/VerifiedFitCatalog.cs'), 'utf8');
const compiled = Object.fromEntries(
  [
    ...fixed.matchAll(
      /\{\s*"([^"\n]+)"\s*,\s*new FittedPresentation\.CraftLabel\(\s*"([^"\n]+)"\s*,\s*"([^"\n]+)"\s*\)\s*\}/g,
    ),
  ].map(([, id, name, slot]) => [id, [name, slot]]),
);
assert.deepEqual(compiled, labels, 'compiled fitted labels must cover the current source-derived catalog exactly');
console.log('PASS ' + Object.keys(labels).length + ' current compiled CRAFT labels and slots');
