// Narrow runtime-source witnesses; executes original browser frame expression, not a test copy of Game.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const browser = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const view = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFishingView.cs'), 'utf8');
const hud = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFishingHUD.cs'), 'utf8');
const original = browser.match(/const raw = now - last,\s*dt = (Math\.min\(0\.05, raw \/ 1000\) \|\| 0\.016);/);
assert.ok(original, 'actual original browser frame dt expression');
const originalDt = Function('raw', 'return ' + original[1]);
function checkedDt(source) {
  assert.match(
    source,
    /double dt = Math\.Min\(\.05, Time\.unscaledDeltaTime\);\s*if \(dt == 0\) dt = \.016;/,
    'native renderer must reproduce browser zero-frame fallback',
  );
  for (const raw of [0, 8, 16, 50, 90]) {
    const actual = Math.min(0.05, raw / 1000) || 0.016;
    assert.equal(actual, originalDt(raw));
  }
}
function checkedWhale(source) {
  assert.match(source, /JToken whalePhase = g\.Whale\?\["phase"\];/);
  assert.match(source, /WhalePhaseKnown = whalePhase\?\.Type == JTokenType\.String,/);
  assert.match(
    source,
    /WhalePhase = whalePhase\?\.Type == JTokenType\.String \? \(string\)whalePhase : null,/,
    'non-string accepted whale phase must not be directly cast',
  );
  assert.doesNotMatch(source, /\(string\)g\.Whale\?\["phase"\]/);
}
checkedDt(view);
checkedWhale(hud);
assert.throws(() => checkedDt(view.replace('if (dt == 0) dt = .016;', '')), /zero-frame fallback/);
assert.throws(
  () =>
    checkedWhale(
      hud.replace('whalePhase?.Type == JTokenType.String ? (string)whalePhase : null', '(string)whalePhase'),
    ),
  /non-string accepted whale phase/,
);
console.log(
  'Original JS frame dt source + native zero fallback and guarded whale source: PASS (2 wrong variants rejected)',
);
