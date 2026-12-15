'use strict';
// Source dispatch contract only. Unity C#9 compilation is a separate gate;
// these checks are not a rendered pixel/player or physical-input trial.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const hud = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFishingHUD.cs'), 'utf8');
const preview = fs.readFileSync(
  path.join(root, 'native/Unity/Assets/QUB3/Runtime/CreatureCollectionPreview.cs'),
  'utf8',
);
function verify(source) {
  assert.match(source, /gameObject\.AddComponent<CreatureCollectionPreview>\(\)/);
  assert.match(source, /FishingCatchArtFacts\.TryRead\(card, StationUI\.Catalog, CreatureArt\.Catalog, out artFacts\)/);
  assert.match(source, /sprite\?\.Show\(artFacts\.Id, true\)/);
  assert.match(source, /sprite\.SelectedId == id && sprite\.HasSubject && sprite\.PreviewTexture != null/);
  assert.match(
    source,
    /GUI\.DrawTexture\(new Rect\(0, 0, icon, icon\), sprite\.PreviewTexture, ScaleMode\.ScaleToFit\)/,
  );
  assert.match(source, /if \(card == null \|\| artFacts == null \|\| app\.IsOverlayOpen\) HideSprite\(\)/);
  assert.match(source, /if \(g == null \|\| !g\.FishingScopeCurrent\(\)\)/);
  assert.match(source, /FishingCatchCardText\.RetiredByTrail\(card, g\.Fishing\.RetiredCatchTag\)/);
  assert.match(source, /cardUntil = Time\.realtimeSinceStartupAsDouble \+ 6\.5/);
  assert.match(source, /FishingCatchCardLayout\.TryFor\(Screen\.width, Screen\.height,/);
  assert.match(source, /button = new GUIStyle\(GUI\.skin\.button\) \{ fontSize = 14, wordWrap = true \}/);
  assert.match(source, /if \(!Current\(g\) \|\| app\.IsOverlayOpen\) return/);
}
verify(hud);
assert.match(preview, /CreatureArt\.Spawn\(selectedId, stage\.transform, silhouette\)/);
assert.match(preview, /eye\.Render\(\)/);
assert.match(preview, /old\.SetActive\(false\)|subject\.SetActive\(false\)/);
for (const [before, after] of [
  ['sprite?.Show(artFacts.Id, true)', 'sprite?.Show("haven_peachskip", true)'],
  ['sprite.SelectedId == id', 'sprite.SelectedId != id'],
  ['app.IsOverlayOpen) HideSprite()', 'false) HideSprite()'],
]) {
  assert.equal(hud.split(before).length, 2, 'one mutation anchor');
  assert.throws(() => verify(hud.replace(before, after)), assert.AssertionError);
}
console.log('PASS actual HUD/CreatureArt source wiring; 3 wrong-runtime-branch variants detected (not Unity runtime)');
