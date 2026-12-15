// Execute the helper's actual validation/seed fragments without starting a service.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { createRequire } = require('node:module');
const helper = path.join(__dirname, 'local-server.cjs');
const text = fs.readFileSync(helper, 'utf8');
const requireHelper = createRequire(helper);
const S = requireHelper('../../shared.js')(requireHelper('three'));
const prefixEnd = text.indexOf('const dir = fs.mkdtempSync');
assert(prefixEnd > 0, 'review fixture preallocation boundary');
const prefix = text.slice(0, prefixEnd);
function validate(args) {
  return vm.runInNewContext(prefix + '\n({skillHullFixture});', {
    require: requireHelper,
    __dirname,
    process: { argv: ['node', helper, ...args] },
  }).skillHullFixture;
}
test('default helper does not select a hull', () => assert.equal(validate([]), null));
test('all sixteen exact original hull IDs pass before any temporary allocation', () => {
  assert.equal(Object.keys(S.SHIPSKILL).length, 16);
  for (const hull of Object.keys(S.SHIPSKILL)) {
    assert.equal(validate(['--skill-hull-fixture', hull]), hull);
    assert.equal(validate(['18260', '--skill-hull-fixture', hull]), hull);
  }
});
test('missing, unknown, prototype and repeated hull selectors fail closed', () => {
  for (const args of [
    ['--skill-hull-fixture'],
    ['--skill-hull-fixture', '--station-fixture'],
    ['--skill-hull-fixture', 'not-a-ship'],
    ['--skill-hull-fixture', '__proto__'],
    ['--skill-hull-fixture', 'toString'],
    ['--skill-hull-fixture', 'lancer', '--skill-hull-fixture', 'fighter'],
  ])
    assert.throws(() => validate(args));
});
test('skill hull and either combat fixture cannot share the equipment seed', () => {
  for (const combat of ['--combat-fixture', '--combat-rocket-mag-fixture'])
    assert.throws(() => validate(['18260', '--skill-hull-fixture', 'lancer', combat]));
});
test('actual offline hull assignment preserves synthetic gameplay state', () => {
  const comment = text.indexOf('// Only the newly signed-up, identity-checked pilot');
  const start = text.lastIndexOf('if (skillHullFixture)', comment);
  const end = text.indexOf('// Explicit synthetic collection acceptance', comment);
  assert(start > 0 && end > start);
  const assignment = vm.runInNewContext('(function(p,S,skillHullFixture){' + text.slice(start, end) + '})');
  for (const hull of Object.keys(S.SHIPSKILL)) {
    const p = {
      owned: { hull: ['fighter'] },
      lo: { ...S.DEFLO },
      hp: 44,
      shield: 23,
      protection: 0,
      cooldowns: [1, 2, 3],
      position: [4, 5, 6],
      ai: { skill: 0.3 },
      effects: ['unchanged'],
    };
    const before = JSON.parse(JSON.stringify(p));
    assignment(p, S, hull);
    assert.equal(p.lo.hull, hull);
    assert(p.owned.hull.includes(hull));
    assert.equal(p.priceV, 1);
    assert.equal(p.picked, true);
    for (const key of ['hp', 'shield', 'protection', 'cooldowns', 'position', 'ai', 'effects'])
      assert.deepEqual(p[key], before[key]);
    assert.equal(p.lo.wep, before.lo.wep);
    assert.equal(p.lo.wep2, before.lo.wep2);
  }
});
