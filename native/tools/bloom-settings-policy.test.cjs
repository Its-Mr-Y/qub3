'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../..');
const source = fs.readFileSync(path.join(root, 'public/_visuals.js'), 'utf8');
assert.equal(
  crypto.createHash('sha256').update(source).digest('hex'),
  '62b5a85f6453f0daa25fb5bbcf1f97759882740599a43814ff7eced3c4bfbcea',
  'reviewed original visual source changed',
);
const model = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeSettings.cs'), 'utf8');
const panel = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs'), 'utf8');

function runVisual(text) {
  const original = text.match(/function setVisualFeature\(key, enabled\) \{[\s\S]*?\n\}/);
  assert(original, 'original browser visual feature function');
  let saves = 0,
    syncs = 0;
  const material = { needsUpdate: false };
  const ctx = {
    VIS_FEATURES: { bloom: 'Selective bloom', materials: 'Enhanced materials' },
    VIS: { active: true, features: { bloom: true, materials: true }, stats: { after: 'stale' }, times: [1], cpu: [2] },
    me: { set: {} },
    saveMe: () => {
      saves++;
    },
    visualSync: () => {
      syncs++;
    },
    VIS_SHADOW: { last: 0 },
    performance: { now: () => 100 },
    scene: { traverse: callback => callback({ material }) },
  };
  vm.runInNewContext(original[0], ctx);
  ctx.setVisualFeature('bloom', false);
  return { ctx, saves, syncs, material };
}

test('original browser Bloom defaults true unless independently disabled', () => {
  const initializer = source.match(
    /features: (Object\.fromEntries\(Object\.keys\(VIS_FEATURES\)\.map\(k => \[k, me\.set\.visualFeatures\?\.\[k\] !== false\]\)\))/,
  );
  assert(initializer, 'original browser independent feature default');
  const features = initial =>
    vm.runInNewContext(initializer[1], {
      VIS_FEATURES: { bloom: 'Selective bloom', materials: 'Enhanced materials' },
      me: { set: { visualFeatures: initial } },
    });
  assert.equal(features(undefined).bloom, true);
  assert.equal(features({ bloom: false }).bloom, false);
  assert.equal(features({ bloom: false }).materials, true);
});

test('execute original Bloom-only visual toggle without turning off enhanced materials', () => {
  const { ctx, saves, syncs, material } = runVisual(source);
  assert.equal(ctx.VIS.features.bloom, false);
  assert.equal(ctx.VIS.features.materials, true);
  assert.equal(ctx.me.set.visualFeatures.bloom, false);
  assert.equal(ctx.me.set.visualFeatures.materials, true);
  assert.equal(ctx.VIS.active, true);
  assert.equal(ctx.VIS.stats.after, null);
  assert.equal(ctx.VIS.skipUntil, 1300);
  assert.equal(saves, 1);
  assert.equal(syncs, 1);
  assert.equal(material.needsUpdate, true);
  ctx.setVisualFeature('missing', false);
  assert.equal(ctx.VIS.features.materials, true);
  const wrong = source.replace('VIS.features[key] = !!enabled;', 'VIS.features.materials = !!enabled;');
  assert.notEqual(wrong, source);
  assert.notEqual(
    runVisual(wrong).ctx.VIS.features.bloom,
    false,
    'wrong-materials mutant must fail original Bloom switch',
  );
});

test('installed native Bloom setting remains independent and passes the exact WorldView property', () => {
  function guard(settings, settingsPanel) {
    assert.match(settings, /VisualPrefix = "qub3\.native\.visuals\.";/);
    assert.match(settings, /VisualBloom = true/);
    assert.match(settings, /VisualBloom = ReadBool\(store, VisualPrefix \+ "bloom", true\)/);
    assert.match(settings, /store\.Write\(VisualPrefix \+ "bloom", VisualBloom \? "1" : "0"\)/);
    assert.match(settings, /case 12:\s*GraphicsPreset = NativeGraphicsPreset\.Custom;\s*VisualBloom = direction > 0;/);
    assert.match(
      settingsPanel,
      /view\.EnhancedGraphics = Model\.EnhancedGraphics;\s*view\.VisualBloom = Model\.VisualBloom;/,
    );
    assert.match(settingsPanel, /Model\.VisualBloom = fresh\.VisualBloom;/);
    assert.match(settingsPanel, /Row\(12, "Bloom \(graphics\)", Model\.VisualBloom \? "On" : "Off"\);/);
    assert.doesNotMatch(
      settingsPanel,
      /Bloom, atmosphere, advanced lighting and individual effect controls remain unavailable/,
    );
  }
  guard(model, panel);
  for (const [original, mutant] of [
    ['VisualBloom = true', 'VisualBloom = false'],
    ['VisualPrefix + "bloom", true', 'VisualPrefix + "bloom", false'],
    ['store.Write(VisualPrefix + "bloom", VisualBloom ? "1" : "0")', 'store.Write(VisualPrefix + "bloom", "1")'],
    ['view.VisualBloom = Model.VisualBloom;', 'view.EnhancedGraphics = Model.VisualBloom;'],
    ['Row(12, "Bloom (graphics)",', 'Row(13, "Bloom (graphics)",'],
  ]) {
    const from = original.startsWith('view.') || original.startsWith('Row(') ? panel : model;
    assert.equal(from.split(original).length, 2, `unique source mutant ${original}`);
    assert.throws(
      () =>
        original.startsWith('view.') || original.startsWith('Row(')
          ? guard(model, panel.replace(original, mutant))
          : guard(model.replace(original, mutant), panel),
      assert.AssertionError,
    );
  }
});
