'use strict';
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const test = require('node:test');
const root = path.resolve(__dirname, '../..');
const original = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const S = require(path.join(root, 'shared.js'))(require(path.join(root, 'node_modules/three')));
const plume = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/ShipAchievementPlume.cs'), 'utf8');
test('original optional achievement trail returns before building a missing recipe', () => {
  const start = original.indexOf('function updateAchievementPlume(s, engine) {');
  const end = original.indexOf('  let plume =', start);
  assert(start >= 0 && end > start);
  const context = { S, calls: 0 };
  vm.createContext(context);
  vm.runInContext(original.slice(start, end) + ' calls++; }', context);
  for (const trail of [undefined, null, '', 'unknown-native-test-trail'])
    context.updateAchievementPlume({ lo: { trail } }, {});
  assert.equal(context.calls, 0);
  const valid = Object.keys(S.TRAILS).filter(key => S.TRAILS[key].shape);
  assert.equal(valid.length, 6);
  for (const trail of valid) context.updateAchievementPlume({ lo: { trail } }, {});
  assert.equal(context.calls, 6);
});
test('native no-trail guard precedes Dictionary lookup, with real Editor regression', () => {
  const guard =
    'disposed || slot < 0 || slot >= MaxSlots || trail == null || !shapes.TryGetValue(trail, out var shape)';
  assert(plume.includes(guard));
  assert(!plume.replace('trail == null || ', '').includes(guard), 'unguarded variant must fail');
  const editor = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Editor/EditorCombatChecks.cs'), 'utf8');
  assert(editor.includes('new string[] { null, "", "unknown-native-test-trail" }'));
  assert(editor.includes('plume.Draw(0, absent'));
});
