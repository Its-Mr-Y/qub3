'use strict';
// New source24+source22 composition only; not GPU/player acceptance.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { test } = require('node:test');
const runtime = path.resolve(__dirname, '../Unity/Assets/QUB3/Runtime');
const world = fs.readFileSync(path.join(runtime, 'WorldView.cs'), 'utf8');
const panel = fs.readFileSync(path.join(runtime, 'NativeSettingsPanel.cs'), 'utf8');
function verify(source) {
  const from = source.indexOf('public NativeVisualQuality VisualQuality');
  const to = source.indexOf('public bool VisualAtmosphereActive', from);
  assert.ok(from >= 0 && to > from);
  const setter = source.slice(from, to);
  assert.match(setter, /value > NativeVisualQuality\.Ultra/);
  assert.match(setter, /SourceEffectsLowQuality = visualQuality == NativeVisualQuality\.Low;/);
  assert.match(setter, /DeathEffectQuality = visualQuality == NativeVisualQuality\.Low/);
  assert.match(setter, /ApplyUltraFxGlobal\(\);/);
  assert.doesNotMatch(setter, /SourceEffectsLowQuality = enhancedGraphics/);
  assert.match(
    source,
    /void ApplyUltraFxGlobal\(\)[\s\S]*?Shader\.SetGlobalFloat\("_Qub3UltraFx",\s*enhancedGraphics\s*\?\s*\(visualQuality == NativeVisualQuality\.Ultra \? 1f : visualQuality == NativeVisualQuality\.High \? 0\.5f : 0f\)\s*:\s*0f\);/,
  );
  assert.match(source, /utilityView\?\.Draw\([^;]*SourceEffectsLowQuality\)/);
  assert.match(source, /sourceVelocity, SourceEffectsLowQuality,/);
  assert.match(source, /FlightCamera\.cullingMask &= ~\(\(1 << 26\) \| \(1 << 27\) \| \(1 << 28\) \| \(1 << 29\)\)/);
}
test('persisted quality drives existing status/utility/death without collapsing independent flags', () => {
  verify(world);
  assert.match(panel, /view.VisualQuality = Model.VisualQuality;/);
  assert.match(panel, /view.VisualShadows = Model.VisualShadows;/);
  assert.match(panel, /view.VisualAtmosphere = Model.VisualAtmosphere;/);
  for (const replacement of [
    'SourceEffectsLowQuality = false;',
    'SourceEffectsLowQuality = enhancedGraphics;',
    'SourceEffectsLowQuality = visualQuality != NativeVisualQuality.Low;',
  ]) {
    assert.throws(() =>
      verify(world.replace('SourceEffectsLowQuality = visualQuality == NativeVisualQuality.Low;', replacement)),
    );
  }
  assert.throws(() => verify(world.replace('value > NativeVisualQuality.Ultra', 'value > NativeVisualQuality.High')));
  assert.throws(() => verify(world.replace('ApplyUltraFxGlobal();', '// missing ultra fx global')));
});
