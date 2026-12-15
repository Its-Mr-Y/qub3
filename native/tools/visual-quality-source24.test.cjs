'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const browser = read('public/_visuals.js');
const fx = read('public/_visualfx.js');
const originalSettings = read('public/_partA.js');
const panel = read('native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs');
const model = read('native/Unity/Assets/QUB3/Runtime/NativeSettings.cs');
const view = read('native/Unity/Assets/QUB3/Runtime/WorldView.cs');
const sky = read('native/Unity/Assets/QUB3/Runtime/SectorSky.cs');
const clouds = read('native/Unity/Assets/QUB3/Runtime/SectorClouds.cs');
const effect = read('native/Unity/Assets/QUB3/Runtime/SectorCloudAtmosphere.cs');

function one(text, re, label) {
  const hits = [...text.matchAll(re)];
  assert.equal(hits.length, 1, label);
  return hits[0];
}

test('execute original browser feature independence, all shadow quality budgets and fallbacks', () => {
  const shadow = one(
    browser,
    /const quality = VIS_SHADOW_LEVELS\[me\.set\.quality\] \? me\.set\.quality : 'high',\s*cfg = VIS_SHADOW_LEVELS\[quality\]/g,
    'original shadow quality selection',
  )[0];
  const levels = one(browser, /const VIS_SHADOW_LEVELS = \{[\s\S]*?\n\};/g, 'original quality levels')[0];
  const choose = new Function('me', `${levels}; ${shadow}; return { quality, cfg };`);
  assert.match(originalSettings, /quality: 'high',/);
  for (const [name, expected] of [
    ['low', { radius: 96, map: 1024, hz: 30, calls: 48, triangles: 100000 }],
    ['medium', { radius: 144, map: 2048, hz: 45, calls: 96, triangles: 240000 }],
    ['high', { radius: 192, map: 2048, hz: 60, calls: 160, triangles: 500000 }],
  ]) {
    const result = choose({ set: { quality: name } });
    assert.equal(result.quality, name);
    assert.deepEqual(result.cfg, expected);
  }
  for (const malformed of ['High', '', 'unknown']) {
    assert.equal(choose({ set: { quality: malformed } }).quality, 'high');
  }
  // Execute the original visualSync prefix: shadows are NOT bound to VIS.active.
  const sync = one(
    browser,
    /function visualSync\(\) \{\s*const on = VIS\.active,[\s\S]*?shadows = visualSupported\(\) && VIS\.features\.shadows;/g,
    'source visualSync',
  )[0];
  const chooseShadow = new Function(
    'VIS',
    'visualSupported',
    `${sync.slice(sync.indexOf('const on'))}\nreturn shadows;`,
  );
  assert.equal(
    chooseShadow({ active: false, features: { materials: false, shadows: true } }, () => true),
    true,
  );
  assert.equal(
    chooseShadow({ active: true, features: { materials: true, shadows: false } }, () => true),
    false,
  );
  assert.equal(
    chooseShadow({ active: true, features: { materials: true, shadows: true } }, () => false),
    false,
  );
  assert.match(browser, /k === 'shadows' \? visualSupported\(\) : VIS\.active/);
});

test('execute actual browser atmosphere feature gate and visual G.t clock, including off restoration', () => {
  const fn = one(fx, /function visualAtmosphereSync\(\) \{[\s\S]*?\n\}/g, 'source atmosphere sync')[0];
  const sync = new Function('VIS', 'gasGroup', 'visualGasMaterial', `${fn}; visualAtmosphereSync();`);
  const base = { userData: {} };
  const puff = { material: base, userData: {} };
  const group = { children: [puff] };
  const feature = { active: false, features: { atmosphere: true } };
  sync(feature, group, mat => ({ visual: mat }));
  assert.strictEqual(puff.material, base);
  feature.active = true;
  sync(feature, group, mat => ({ visual: mat }));
  assert.notStrictEqual(puff.material, base);
  feature.features.atmosphere = false;
  sync(feature, group, mat => ({ visual: mat }));
  assert.strictEqual(puff.material, base);
  feature.features.atmosphere = true;
  feature.active = false;
  sync(feature, group, mat => ({ visual: mat }));
  assert.strictEqual(puff.material, base);
  const statement = one(fx, /VIS_TIME\.value = G\.t \|\| 0;/g, 'visual time')[0];
  const clock = new Function('G', `const VIS_TIME = {value: -1}; ${statement}; return VIS_TIME.value;`);
  assert.equal(clock({ t: 17.25 }), 17.25);
  assert.equal(clock({ t: 0 }), 0);
});

function host(source = { panel, model, view, sky, clouds, effect }) {
  const { panel: p, model: m, view: v, sky: s, clouds: c, effect: e } = source;
  for (const [key, property] of [
    ['VisualPrefix + "shadows"', 'VisualShadows'],
    ['VisualPrefix + "atmosphere"', 'VisualAtmosphere'],
    ['Prefix + "quality"', 'VisualQuality'],
  ]) {
    assert.match(
      m,
      new RegExp(`store\\.Write\\(${key.replace(/[+".]/g, x => (x === '+' ? '\\+' : x === '.' ? '\\.' : x))}`),
    );
    assert.match(m, new RegExp(`${property} = Read`));
    assert.match(p, new RegExp(`view\\.${property} = Model\\.${property};`));
    assert.match(p, new RegExp(`Model\\.${property} = fresh\\.${property};`));
  }
  assert.match(m, /VisualShadows = true/);
  assert.match(m, /VisualAtmosphere = true/);
  assert.match(m, /VisualQuality = NativeVisualQuality\.Ultra/);
  assert.match(m, /case "low": return NativeVisualQuality\.Low/);
  assert.match(m, /case "medium": return NativeVisualQuality\.Medium/);
  assert.match(m, /case "high": return NativeVisualQuality\.High/);
  assert.match(m, /case "ultra": return NativeVisualQuality\.Ultra/);
  assert.match(m, /default: return NativeVisualQuality\.Ultra/);
  assert.match(m, /VisualShadows = defaults\.VisualShadows/);
  assert.match(m, /VisualAtmosphere = defaults\.VisualAtmosphere/);
  assert.match(m, /VisualQuality = defaults\.VisualQuality/);
  assert.match(
    v,
    /DeathEffectQuality = visualQuality == NativeVisualQuality\.Low\s*\? SourceDeathParticlePolicy\.Quality\.Low : visualQuality == NativeVisualQuality\.Medium\s*\? SourceDeathParticlePolicy\.Quality\.Medium : SourceDeathParticlePolicy\.Quality\.High/,
  );
  assert.match(
    v,
    /appliedShadowDistance = visualShadows \? visualQuality == NativeVisualQuality\.Low \? 96f\s*: visualQuality == NativeVisualQuality\.Medium \? 144f : visualQuality == NativeVisualQuality\.Ultra \? 360f : 192f : 0f/,
  );
  assert.match(
    v,
    /appliedShadowCascades = visualShadows \? \(visualQuality == NativeVisualQuality\.Ultra \? 4 : visualQuality == NativeVisualQuality\.High \? 2 : 0\) : 0;/,
  );
  assert.match(v, /appliedShadowProjection = ShadowProjection\.StableFit;/);
  assert.match(
    v,
    /appliedShadowResolution = visualQuality == NativeVisualQuality\.Ultra \? ShadowResolution\.VeryHigh\s*: visualQuality == NativeVisualQuality\.High \? ShadowResolution\.High : ShadowResolution\.Medium;/,
  );
  assert.match(
    v,
    /Shader\.SetGlobalFloat\("_Qub3UltraFx",\s*enhancedGraphics\s*\?\s*\(visualQuality == NativeVisualQuality\.Ultra \? 1f : visualQuality == NativeVisualQuality\.High \? 0\.5f : 0f\)\s*:\s*0f\)/,
  );
  assert.match(v, /Shader\.SetGlobalFloat\("_Qub3UltraFx", 0f\);/);
  assert.match(s, /sunlight\.shadows = enabled \? LightShadows\.Soft : LightShadows\.None/);
  assert.match(
    s,
    /sunlight\.shadowCustomResolution = quality == NativeVisualQuality\.Low \? 1024 : quality == NativeVisualQuality\.Ultra \? 4096 : 2048/,
  );
  assert.match(s, /sunlight\.shadowStrength = 0\.88f;/);
  assert.match(s, /sunlight\.shadowBias = 0\.03f;/);
  assert.match(s, /sunlight\.shadowNormalBias = 0\.25f;/);
  assert.match(
    v,
    /bool stillOwned = QualitySettings\.shadows == appliedShadows\s*&& QualitySettings\.shadowDistance == appliedShadowDistance\s*&& QualitySettings\.shadowCascades == appliedShadowCascades/,
  );
  assert.match(v, /QualitySettings\.shadows = originalShadows/);
  assert.match(v, /if \(!sky \|\| disposed\) return;\s*sky\.ConfigureFlightShadows\(visualShadows, visualQuality\)/);
  assert.doesNotMatch(
    v.slice(v.indexOf('void ApplyShadowPolicy()'), v.indexOf('void ReleaseShadowPolicy()')),
    /enhancedGraphics|visualBloom|visualAtmosphere/,
  );
  assert.match(p, /view\.VisualAtmosphereActive = Model\.EnhancedGraphics/);
  assert.match(v, /optionalAtmosphere\?\.Sync\(cloudView, visualAtmosphereActive,\s*visualAtmosphereFeature, now\)/);
  assert.match(v, /optionalAtmosphere\?\.Clear\(\);[^\n]*\n\s*optionalAtmosphere = null;\s*cloudView\?\.Clear\(\)/);
  assert.match(c, /public sealed class SectorClouds : IDisposable, ISectorCloudAtmosphereTarget/);
  assert.match(c, /Material selected = optional \? optional : resources\.Material/);
  assert.match(e, /!visualActive \|\| !atmosphereFeature/);
  assert.match(e, /double\.IsNaN\(visualSeconds\) \|\| double\.IsInfinity\(visualSeconds\)/);
  assert.match(e, /if \(!shader\) \{ Restore\(\); return; \}/);
  assert.match(
    e,
    /if \(forwarded && target != null\) target\.ForwardAtmosphereMaterial\(null\);\s*forwarded = false;\s*if \(overlay\) OwnedUnityResources\.Release\(overlay\)/,
  );
}

test('installed host wires independent graphics consumers; source mutants reject fake gates and missing restore', () => {
  host();
  for (const [field, find, bad] of [
    [
      'panel',
      'view.VisualAtmosphereActive = Model.EnhancedGraphics;',
      'view.VisualAtmosphereActive = Model.VisualAtmosphere;',
    ],
    ['model', 'VisualShadows = defaults.VisualShadows;', 'VisualShadows = defaults.EnhancedGraphics;'],
    [
      'view',
      'sky.ConfigureFlightShadows(visualShadows, visualQuality);',
      'sky.ConfigureFlightShadows(enhancedGraphics, visualQuality);',
    ],
    ['view', 'QualitySettings.shadows = originalShadows;', 'QualitySettings.shadows = ShadowQuality.All;'],
    [
      'view',
      ': visualQuality == NativeVisualQuality.Medium ? 144f : visualQuality == NativeVisualQuality.Ultra ? 360f : 192f : 0f;',
      ': visualQuality == NativeVisualQuality.Medium ? 96f : 96f : 0f;',
    ],
    [
      'view',
      'visualQuality == NativeVisualQuality.Ultra ? 4 : visualQuality == NativeVisualQuality.High ? 2 : 0',
      'visualQuality == NativeVisualQuality.Ultra ? 2 : 2',
    ],
    ['view', 'Shader.SetGlobalFloat("_Qub3UltraFx", 0f);', '/* leaked global */'],
    ['sky', 'LightShadows.Soft : LightShadows.None;', 'LightShadows.Soft : LightShadows.Soft;'],
    ['sky', 'quality == NativeVisualQuality.Ultra ? 4096 : 2048;', '2048;'],
    ['effect', 'if (!shader) { Restore(); return; }', 'if (!shader) throw new InvalidOperationException();'],
    [
      'view',
      'optionalAtmosphere?.Clear(); // Return original GLOW before owned cloud release.',
      'optionalAtmosphere?.Dispose();',
    ],
  ]) {
    assert.equal(sourceValue(field).split(find).length, 2, 'one actual production mutation ' + field + ':' + find);
    assert.throws(
      () => host({ panel, model, view, sky, clouds, effect, [field]: sourceValue(field).replace(find, bad) }),
      assert.AssertionError,
    );
  }
});
function sourceValue(field) {
  return { panel, model, view, sky, clouds, effect }[field];
}
