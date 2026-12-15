'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const world = read('native/Unity/Assets/QUB3/Runtime/WorldView.cs');
const actor = read('native/Unity/Assets/QUB3/Runtime/SectorActorVisual.cs');
const shield = read('native/Unity/Assets/QUB3/Runtime/ShipShieldView.cs');
const paint = read('native/Unity/Assets/QUB3/Runtime/ShipLiveryView.cs');
const skills = read('native/Unity/Assets/QUB3/Runtime/Resources/ShipSkillPatterns.cginc');
const skillSource = read('public/_liveries.js');
const graphics = read('native/Unity/Assets/QUB3/Editor/Build.cs');
const shieldShader = read('native/Unity/Assets/QUB3/Runtime/Resources/ShipShieldRipple.shader');
const liveryShader = read('native/Unity/Assets/QUB3/Runtime/Resources/ShipLiveryFinish.shader');
const originalFx = read('public/_visualfx.js');
const originalLivery = read('public/_liveries.js');
const artDir = path.join(root, 'native/Unity/Assets/QUB3/Runtime/Resources/OriginalLiveries');
const manifest = JSON.parse(fs.readFileSync(path.join(artDir, 'manifest.json')));
const hash = b => crypto.createHash('sha256').update(b).digest('hex');
assert.equal(manifest.sourceSha256, hash(originalLivery), 'raster must match current reviewed source');
assert.equal(manifest.width, 0.96);
assert.equal(Object.keys(manifest.files).length, 21);
for (const [name, expected] of Object.entries(manifest.files)) {
  assert(name.endsWith('.png') && fs.existsSync(path.join(artDir, name + '.meta')));
  assert.equal(hash(fs.readFileSync(path.join(artDir, name))), expected, 'source-baked PNG ' + name);
}
const sourcePattern = /const SKILL_FINISH_GLSL = `([\s\S]+?)`;\nfunction skillMaterial/.exec(skillSource);
assert(sourcePattern, 'unmodified original skill function body');
let translated = sourcePattern[1];
for (const [a, b] of [
  ['vec3', 'float3'],
  ['vec2', 'float2'],
  ['mix(', 'lerp('],
  ['mod(', 'sourceMod('],
  ['fract(', 'frac('],
])
  translated = translated.replaceAll(a, b);
assert.equal(
  skills,
  '// Transliterated from public/_liveries.js SKILL_FINISH_GLSL; no JS in player.\nfloat sourceMod(float x, float y) { return x-y*floor(x/y); }\n' +
    translated,
  'shipped skill shader must track original formulas',
);
function check(w, s, l, b) {
  return (
    w.includes('shipShield = new ShipShieldView();') &&
    w.includes('shipLivery = new ShipLiveryView();') &&
    w.includes('shipShield?.Dispose();') &&
    w.includes('shipLivery?.Dispose();') &&
    w.split('shipShield?.Hide(pair.Key);').length === 4 &&
    w.includes('shipShield?.Hide(item.Key);') &&
    w.includes('shipSurface?.Draw(pair.Key, info, actor, cloakedSurface);') &&
    w.includes(
      'shipShield?.Draw(pair.Key, info, actor, ShipVideoEffects.Combat(enhancedGraphics && visualCombat, !cloakedSurface), now, FlightCamera);',
    ) &&
    w.includes('bool surfaceReady = t.gameObject.activeSelf && (isLocal || ShipFxRules.RemoteReady(') &&
    w.includes('bool remoteVisible = !isLocal && game.TryRemotePose(pair.Key, now, out pose);') &&
    w.includes('try { shipLivery?.Apply(hull, loadout, livery); }') &&
    w.includes('shipFx?.Rebase();') &&
    w.includes('if (shipRoot) shipRoot.SetActive(false);') &&
    w.indexOf('shipSurface?.Draw(') < w.indexOf('shipShield?.Draw(') &&
    w.indexOf('shipShield?.Draw(') < w.indexOf('shipFx?.Draw(') &&
    w.indexOf('shipShield?.Dispose();') < w.indexOf('shipLivery?.Dispose();') &&
    s.includes('ReferenceEquals(slot.Actor, actor)') &&
    s.includes('slot.Spawn != actor.ScopeSpawn') &&
    s.includes('slot.Geometry != visual.GeometryKey') &&
    s.includes('slot.Pulse.Observe(now, actor.HudShield, on)') &&
    s.includes('actor.HudShield.HasValue && actor.HudShield.Value >= 0') &&
    s.includes('slots.Count >= Capacity') &&
    s.includes('slots.Remove(id);') &&
    s.includes('OwnedUnityResources.Release(sphere);') &&
    s.includes('OwnedUnityResources.Release(material);') &&
    s.includes('renderer.shadowCastingMode = ShadowCastingMode.Off;') &&
    l.includes('void OnDestroy() { OwnedUnityResources.Release(Mesh); Mesh = null; }') &&
    l.includes('mesh.SetTriangles(triangles, 0);') &&
    l.includes('Source(sourceVertices[f+1])') &&
    l.includes('filter.sharedMesh = mesh;') &&
    l.includes('renderer.sharedMaterial = material;') &&
    l.includes('var texture = pattern == 0 ? Resources.Load<Texture2D>') &&
    l.includes('foreach (var material in materials.Values) OwnedUnityResources.Release(material);') &&
    !l.includes('CaptureMeshes()') &&
    b.includes('"QUB3/ShipShieldRipple",') &&
    b.includes('"QUB3/ShipLiveryFinish",') &&
    b.split('"QUB3/ShipShieldRipple",').length === 3 &&
    b.split('"QUB3/ShipLiveryFinish",').length === 3
  );
}
assert(check(world, shield, paint, graphics), 'current installed scope/ownership/shader guards');
for (const [label, base, a, z] of [
  ['hidden ship reveal', world, 'shipShield?.Hide(pair.Key);', '// omitted hidden hide'],
  ['removal leak', world, 'shipShield?.Hide(item.Key);', '// omitted removal hide'],
  ['cloak leak', world, '!cloakedSurface', 'cloakedSurface'],
  ['missing shield facts', shield, 'actor.HudShield', 'actor.HudHp'],
  ['unknown shield allocation', shield, 'actor.HudShield.HasValue && actor.HudShield.Value >= 0', 'true'],
  ['identity reuse', shield, 'ReferenceEquals(slot.Actor, actor)', 'true'],
  ['spawn reuse', shield, 'slot.Spawn != actor.ScopeSpawn', 'false'],
  ['remesh reuse', shield, 'slot.Geometry != visual.GeometryKey', 'false'],
  ['unbounded pool', shield, 'slots.Count >= Capacity', 'false'],
  ['shared mesh mutation', paint, 'filter.sharedMesh = mesh;', 'filter.sharedMesh = original;'],
  ['wrong face corner', paint, 'Source(sourceVertices[f+1])', 'Source(sourceVertices[triangles[f+1]])'],
  [
    'owned mesh leak',
    paint,
    'void OnDestroy() { OwnedUnityResources.Release(Mesh); Mesh = null; }',
    'void OnDestroy() {}',
  ],
  [
    'missing material cleanup',
    paint,
    'foreach (var material in materials.Values) OwnedUnityResources.Release(material);',
    '// omitted',
  ],
  ['ungated shipping shader', graphics, '"QUB3/ShipShieldRipple",', '"QUB3/OtherShader",'],
]) {
  assert(base.includes(a), label + ' original present');
  const changed = base.replace(a, z);
  const args =
    base === world
      ? [changed, shield, paint, graphics]
      : base === shield
        ? [world, changed, paint, graphics]
        : base === paint
          ? [world, shield, changed, graphics]
          : [world, shield, paint, changed];
  assert(!check(...args), 'rejected wrong surface variant: ' + label);
}
assert(actor.includes('nextGear = LandingGear.Build(next, loadout, stage);'));
assert(world.includes('shipRoot.SetActive(false)') && world.includes('Relative(pose.P)'));
assert(
  originalFx.includes('VIS_SHIELD_GEO = new T.SphereGeometry(1, 32, 20)') &&
    originalFx.includes('shield.scale.copy(size).multiplyScalar(0.6)') &&
    originalFx.includes('const age = clamp((G.t - fx.hitAt) / 0.8, 0, 1)') &&
    originalFx.includes('s.sh < fx.lastShield - 0.5 && G.t - fx.hitAt > 0.12'),
);
assert(
  shield.includes('const int width = 32, height = 20') &&
    shield.includes('bounds.size * .6f') &&
    shield.includes('-Mathf.Sin(theta) * Mathf.Cos(phi)') &&
    shield.includes('-Mathf.Sin(theta) * Mathf.Sin(phi)'),
);
assert(
  shieldShader.includes('Blend SrcAlpha One') &&
    shieldShader.includes('ZWrite Off') &&
    shieldShader.includes('Cull Back') &&
    shieldShader.includes('min(.72, a)') &&
    shieldShader.includes('float grid = pow(abs(sin(i.local.x * 25)'),
);
assert(
  liveryShader.includes('#include "ShipSkillPatterns.cginc"') &&
    liveryShader.includes('float3(.604,.380,.808)') &&
    liveryShader.includes('float2 uv:TEXCOORD0; float4 coord:TEXCOORD1;'),
);
const originalPatterns = /const SKILL_PATTERNS = \{([\s\S]+?)\};/.exec(originalLivery);
assert(originalPatterns);
for (const id of ['mining', 'fishing', 'salvage', 'engineering', 'hacking', 'hauling', 'piloting'])
  assert(originalPatterns[1].includes("'skill-" + id + "':") && paint.includes('"skill-' + id + '"'), id);
console.log(
  'PASS source skill shader equations, 21 source-raster hashes, world/shield/livery ownership and 13 wrong variants',
);
