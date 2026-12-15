'use strict';
// Narrow offline ownership/regression assertions. Not a Unity GPU or lifecycle test.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const preview = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/NativeFinishPreview.cs', 'utf8');
const inventory = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/NativeFinishInventory.cs', 'utf8');
const original = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/OriginalArt.cs', 'utf8');
const collection = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/CreatureCollectionPreview.cs', 'utf8');
const world = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/WorldView.cs', 'utf8');
const livery = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/NativeLiveryPreview.cs', 'utf8');
const cockpit = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/CockpitInstruments.cs', 'utf8');
assert.match(preview, /public const int PreviewLayer = 26;/);
assert.match(livery, /public const int PreviewLayer = 27;/);
assert.match(collection, /public const int PreviewLayer = 28;/);
assert.match(cockpit, /public const int ScreenLayer = 29;/);
const masked = /FlightCamera\.cullingMask &= ~\(\(1 << 26\) \| \(1 << 27\) \| \(1 << 28\) \| \(1 << 29\)\);/;
assert.match(world, masked);
assert.doesNotMatch(world.replace('(1 << 26) | ', ''), masked, 'negative: omission of finish layer 26 must fail');
assert.match(preview, /eye\.cullingMask = 1 << PreviewLayer;/);
assert.match(preview, /lamp\.cullingMask = 1 << PreviewLayer;/);
assert.match(preview, /stage\.transform\.position = Vector3\.up \* StageHeight;/);
assert.match(preview, /OriginalArt\.Voxels\(/);
assert.doesNotMatch(preview, /OriginalArt\.Ship\(|Templates\[|sharedMaterial\s*=|new Material\(/);
assert.match(preview, /AddComponent<OwnedUnityResources>\(\)\.CaptureMeshes\(\)/);
assert.match(preview, /target\.Release\(\); Release\(target\); target = null;/);
assert.match(preview, /if \(stage\) Release\(stage\);/);
assert.match(preview, /void OnDestroy\(\) => Hide\(\);/);
assert.match(preview, /choice\.Slot == "paint" \? paint : trim\]\[2\] != choice\.Id/);
assert.match(inventory, /revision != acceptedRevision/);
assert.match(inventory, /!FinishInventoryPresentation\.TryPreview\(/);
assert.match(inventory, /void OnDestroy\(\)\s*\{\s*Hide\(\);/);
assert.doesNotMatch(inventory + preview, /\.Act\(|\.Service\(|\.Send\(|\.ChangeLo\(|\.SetString\(/);
assert.match(original, /public static GameObject Voxels\(/);
assert.throws(
  () =>
    assert.match(
      preview.replace('target.Release(); Release(target); target = null;', ''),
      /target\.Release\(\); Release\(target\); target = null;/,
    ),
  'negative: missing target release detected',
);
console.log('preview ownership source contract PASS (no GPU/lifecycle acceptance)');
