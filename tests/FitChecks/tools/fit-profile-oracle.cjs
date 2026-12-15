'use strict';
const fs = require('fs'),
  path = require('path'),
  vm = require('vm'),
  assert = require('assert/strict');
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
const fixed = fs.readFileSync(path.join(C, 'native/Unity/Assets/QUB3/Core/VerifiedFitCatalog.cs'), 'utf8');
assert(fixed.includes(catalog.hash) && Object.keys(labels).length === 50);
for (const [k, [name, slot]] of Object.entries(labels))
  assert(
    fixed
      .replace(/\s+/g, '')
      .includes(
        (
          JSON.stringify(k) +
          ',newFittedPresentation.CraftLabel(' +
          JSON.stringify(name) +
          ',' +
          JSON.stringify(slot)
        ).replace(/\s+/g, ''),
      ),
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
const output = {
  hash: catalog.hash,
  slots: S.FIT_SLOTS,
  profile,
  defaults,
  names: labels,
  effective: S.fitLo(profile.lo, fitted),
};
const fixture = path.join(C, 'native/fixtures/fit-profile.json');
if (process.argv.includes('--write')) fs.writeFileSync(fixture, JSON.stringify(output, null, 2) + '\n');
else
  assert.deepEqual(
    JSON.parse(fs.readFileSync(fixture, 'utf8')),
    JSON.parse(JSON.stringify(output)),
    'Immutable fitted-profile source oracle changed; review, do not auto-refresh',
  );
console.log(
  'PASS original shared CRAFT/FIT_SLOTS, server migrate fit normalization and pubProf execution, five slots, mounted gun distinction',
);
