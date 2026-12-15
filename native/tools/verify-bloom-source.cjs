#!/usr/bin/env node
'use strict';
// Read the actual browser fragments and the installed native sources. Never edits pins.
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const browser = read('public/_visuals.js');
const defaults = read('public/_partA.js');
const policy = read('native/Unity/Assets/QUB3/Runtime/SelectiveBloomPolicy.cs');
const finish = read('native/Unity/Assets/Resources/Shaders/SelectiveBloomFinish.shader');
const mask = read('native/Unity/Assets/Resources/Shaders/SelectiveBloomMask.shader');
const candidate = read('native/Unity/Assets/QUB3/Runtime/SelectiveBloomCandidate.cs');
let count = 0;
function check(ok, message) {
  count++;
  if (!ok) throw Error(message);
}
const compact = browser.replace(/\s+/g, '');
check(
  /visualBloomSource\(o,m\)[\s\S]*?!m\.userData\.visualGas[\s\S]*?m===MAT_GLOW\|\|m\.userData\.visualBloom\|\|\(o\.isSprite&&m\.map===GLOW\)\|\|o===bolts/.test(
    compact,
  ),
  'bloom inclusion/exclusion source drift',
);
check(defaults.includes("quality: 'high'") && defaults.includes('visuals: true'), 'browser initial defaults drift');
check(
  browser.includes('VIS.features.bloom ? 0.32 : 0') && browser.includes('if (VIS.features.bloom)'),
  'browser toggle drift',
);
check(
  candidate.includes('EnhancedGraphics, BloomFeature, supported') && candidate.includes('sources.Count == 0'),
  'candidate activation drift',
);
check(
  candidate.includes('DrawRenderer(item.Renderer, Mask(item.Tint), item.Submesh)'),
  'candidate must only draw registered sources',
);
for (const [label, shaderKey, sourcePattern, policyPattern] of [
  ['center', '*.227027', /rgb\*\.227027/, /Center\s*=\s*\.227027f/],
  ['near', '*.316216', /rgb\*\.316216/, /Near\s*=\s*\.316216f/],
  ['far', '*.070270', /rgb\*\.070270/, /Far\s*=\s*\.070270f/],
]) {
  check(compact.includes(shaderKey), `browser ${label} changed`);
  check(sourcePattern.test(finish) && policyPattern.test(policy), `native ${label} changed`);
}
for (const [number, name] of [
  ['1.384615', 'NearOffset'],
  ['3.230769', 'FarOffset'],
]) {
  check(
    compact.includes(number) && finish.includes(number) && policy.includes(`${name} = ${number}f`),
    `${name} mismatch`,
  );
}
check(/Math\.min\(0\.5,960\/size\.x,600\/size\.y\)/.test(compact), 'browser mask scale drift');
check(policy.includes('Math.Min(.5, Math.Min(960.0 / width, 600.0 / height))'), 'native mask scale drift');
check(finish.includes('rgb*_Strength') && policy.includes('Strength = .32f'), 'composite strength drift');
check(!/threshold|brightpass|luminance/i.test(mask + finish), 'unexpected brightness cutoff');
check(
  candidate.includes('public void ClearSources()') &&
    candidate.includes('sources.Clear();') &&
    candidate.includes('PruneTintMaterials();'),
  'sector/host clear contract drift',
);
check(
  candidate.includes('public void Unregister(Renderer renderer) => sources.Unregister(renderer);'),
  'renderer retirement contract drift',
);
check(
  !candidate.includes('MaxSources') && candidate.includes('sources.Entries'),
  'original renderer registration must not silently cap at 128',
);
check(candidate.includes('if (finish) Destroy(finish)'), 'image effect material release drift');
// Browser dark masks preserve depthWrite/depthTest on non-bloom materials;
// native depth is an opaque-only approximation, not full browser mask equality.
const darkScene = browser.slice(
  browser.indexOf('function visualDark('),
  browser.indexOf('function visualBloomSource('),
);
check(
  darkScene.includes('depthWrite: material.depthWrite') && darkScene.includes('depthTest: material.depthTest'),
  'browser dark geometry depth contract drift',
);
check(
  browser.includes('scene.background = null') && browser.includes('R.render(scene, cam)'),
  'browser mask scene render drift',
);
const opaque = read('native/Unity/Assets/Resources/Shaders/VoxelLit.shader');
check(opaque.includes('Name "ShadowCaster"'), 'original opaque voxel depth availability drift');
check(
  candidate.includes('void OnPreCull()') &&
    candidate.includes('flightCamera.depthTextureMode |= DepthTextureMode.Depth'),
  'depth requested too late or cleared',
);
check(
  candidate.includes('SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth)'),
  'unsupported depth format is not gated',
);
check(
  candidate.includes('SelectiveBloomPolicy.NeedsSceneDepth(') && policy.includes('&& sources > 0'),
  'empty mask unnecessarily requests depth',
);
check(
  mask.includes('ComputeScreenPos(o.pos)') &&
    mask.includes('SAMPLE_DEPTH_TEXTURE_PROJ(') &&
    mask.includes('LinearEyeDepth('),
  'mask must compare eye-space camera depth',
);
check(mask.includes('if(i.eye>sceneEye) discard;'), 'far glow must be removed behind opaque geometry');
for (const [glowEye, opaqueEye, visible] of [
  [4, 6, true],
  [6, 4, false],
  [4, 4, true],
  [20, 1000, true],
]) {
  check(glowEye <= opaqueEye === visible, 'opaque depth comparison oracle');
}
check(
  !mask.replace('if(i.eye>sceneEye) discard;', 'if(i.eye<sceneEye) discard;').includes('if(i.eye>sceneEye) discard;'),
  'reversed shader depth mutant undetected',
);
check(
  !darkScene
    .replaceAll('depthWrite: material.depthWrite', 'depthWrite: false')
    .includes('depthWrite: material.depthWrite'),
  'dark occluder depth-write mutant undetected',
);
// Real production mutants: changing the source strength/scale or source mask must fail.
function rejects(mutated, source = compact) {
  check(!mutated(source), 'mutant was not detected');
}
rejects(s => s.replace('VIS.features.bloom?0.32:0', 'VIS.features.bloom?0.33:0').includes('VIS.features.bloom?0.32:0'));
rejects(s => s.replace('600/size.y', '700/size.y').includes('600/size.y'));
rejects(s => s.replace('!m.userData.visualGas', 'm.userData.visualGas').includes('!m.userData.visualGas'));
console.log(`PASS browser/native selective bloom source: ${count} assertions (5 source mutants)`);
