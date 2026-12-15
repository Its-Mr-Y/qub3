#!/usr/bin/env node
'use strict';
// Original browser/native source contract; no Unity Editor/player/browser/GPU.
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const read = name => fs.readFileSync(path.join(root, name), 'utf8');
const browser = read('public/_visuals.js');
const art = read('native/Unity/Assets/QUB3/Runtime/OriginalArt.cs');
const sector = read('native/Unity/Assets/QUB3/Runtime/SectorView.cs');
const gates = read('native/Unity/Assets/QUB3/Runtime/SectorGateVisual.cs');
const world = read('native/Unity/Assets/QUB3/Runtime/WorldView.cs');
const candidate = read('native/Unity/Assets/QUB3/Runtime/SelectiveBloomCandidate.cs');
const registry = read('native/Unity/Assets/QUB3/Runtime/SelectiveBloomRegistry.cs');
const policy = read('native/Unity/Assets/QUB3/Runtime/SelectiveBloomPolicy.cs');
const mask = read('native/Unity/Assets/Resources/Shaders/SelectiveBloomMask.shader');
const settings = read('native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs');
const preferences = read('native/Unity/Assets/QUB3/Runtime/NativeSettings.cs');
const gas = read('native/Unity/Assets/QUB3/Runtime/SectorClouds.cs');
let assertions = 0;
function requireSource(ok, message) {
  assertions++;
  if (!ok) throw new Error(message);
}
const contains = (body, fragment) => body.includes(fragment);
function classify(src) {
  return (
    src.includes('material.shader != OriginalArt.Glow.shader') &&
    src.includes('renderer.GetComponentInParent<CockpitView>()') &&
    src.includes('!renderer.enabled') &&
    src.includes('return filter && filter.sharedMesh;') &&
    src.includes('Register(renderer, renderer.sharedMaterial.color)') &&
    !src.includes('material.color.grayscale >')
  );
}
function lifecycle(src) {
  return (
    src.includes('selectiveBloom = camera.AddComponent<SelectiveBloomCandidate>();') &&
    src.includes('selectiveBloom.EnhancedGraphics = enhancedGraphics;') &&
    src.includes('selectiveBloom.EnhancedGraphics = value;') &&
    src.includes('if (!value) selectiveBloom.ClearSources();') &&
    src.includes('if (selectiveBloom) selectiveBloom.ClearSources();') &&
    src.includes('selectiveBloom?.UnregisterOriginalGlowTree(oldTransform.gameObject);') &&
    src.includes('selectiveBloom?.UnregisterOriginalGlowTree(previousModel);') &&
    src.includes('selectiveBloom?.UnregisterOriginalGlowTree(item.Value.gameObject);') &&
    src.includes('selectiveBloom?.RegisterOriginalGlowTree(actor.Model);') &&
    src.includes('selectiveBloom.PruneSources();') &&
    src.includes('selectiveBloom.RegisterOriginalGlowTree(root);') &&
    src.includes('selectiveBloom.RegisterOriginalGlowTree(gateView.gameObject);') &&
    src.includes('if (enhancedGraphics && t.gameObject.activeInHierarchy)') &&
    src.includes(
      'if (enhancedGraphics)\n                {\n                    selectiveBloom.RegisterOriginalGlowTree(root);',
    )
  );
}
requireSource(
  /!m\.userData\.visualGas/.test(browser) && /m === MAT_GLOW/.test(browser),
  'browser selective source or gas exclusion changed',
);
requireSource(
  browser.includes('COCK.visible = false') && browser.includes('scene.traverseVisible(o =>'),
  'browser cockpit/mask pass drift',
);
requireSource(art.includes('new Material(kind == 1 ? Glow : Lit)'), 'exported kind1 art discriminator changed');
requireSource(
  art.includes('part.AddComponent<MeshRenderer>().sharedMaterial = g == 0 ? Lit : Glow;'),
  'original voxel two-batch glow changed',
);
requireSource(sector.includes('part.IsGlow ? OriginalArt.Glow : OriginalArt.Lit'), 'sector ore glow owner changed');
requireSource(gates.includes('part == 0 ? OriginalArt.Lit : OriginalArt.Glow'), 'gate glow owner changed');
requireSource(
  gas.includes('Shader.Find("QUB3/SectorCloud")') && !gas.includes('OriginalArt.Glow'),
  'gas must never inherit original glow classification',
);
requireSource(
  candidate.includes('|| sources.Count == 0') &&
    candidate.includes('SelectiveBloomPolicy.NeedsSceneDepth(') &&
    policy.includes('&& sources > 0'),
  'zero sources must bypass finish and depth request',
);
requireSource(
  candidate.includes('SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth)') &&
    mask.includes('if(i.eye>sceneEye) discard;'),
  'opaque occlusion policy regressed',
);
requireSource(
  world.includes('void OnDestroy()') && world.includes('disposed = true;\n            Clear();'),
  'destroy must retire source registration before camera teardown',
);
requireSource(
  settings.includes('view.EnhancedGraphics = Model.EnhancedGraphics;') &&
    preferences.includes('EnhancedGraphics = ReadBool(store, Prefix + "enhancedGraphics", true)') &&
    preferences.includes('store.Write(Prefix + "enhancedGraphics", EnhancedGraphics ? "1" : "0")'),
  'persistent existing video toggle must still reach WorldView without settings changes',
);
requireSource(
  candidate.includes(
    'if (!SelectiveBloomPolicy.Active(EnhancedGraphics, BloomFeature, supported) || sources.Count == 0)',
  ) && candidate.includes('Graphics.Blit(source, target);'),
  'zero-source/off case must retain untouched framebuffer blit',
);
requireSource(
  classify(candidate),
  'registry must classify only original glow-shader mesh + tint, not brightness or cockpit',
);
requireSource(
  candidate.includes('ownedRoot.GetComponentsInChildren(false, scratchRenderers)') &&
    candidate.includes('ownedRoot.GetComponentsInChildren(true, scratchRenderers)'),
  'active registration / inactive retirement mismatch',
);
requireSource(
  candidate.includes('sources.Prune(renderer => renderer is MeshRenderer mesh && OriginalGlow(mesh)') &&
    candidate.includes('mesh.gameObject.activeInHierarchy') &&
    registry.includes('sources.Remove(key)'),
  'hidden/destroyed renderer prune missing',
);
requireSource(
  candidate.includes('SelectiveBloomRegistry') &&
    !candidate.includes('MaxSources') &&
    registry.includes('sources[(renderer, submesh)] = new Source(renderer, tint, submesh);'),
  'all original source renderers must retain indexed ownership beyond 128',
);
requireSource(lifecycle(world), 'WorldView host lifecycle/toggle/root/actor seams missing');
requireSource(
  world.indexOf('sectorView?.Tick(p);') < world.indexOf('selectiveBloom.RegisterOriginalGlowTree(root);'),
  'world sources must refresh after rock rebuild',
);
requireSource(
  world.includes('FlightCamera.transform.position = Relative(Freecam.Position)') &&
    world.includes('cockpitView.Draw(game.LocalAlive && Cockpit && (Freecam == null || !Freecam.Active)'),
  'freecam/cockpit preserved',
);
const hostMutants = [
  ['actor not registered', 'selectiveBloom?.RegisterOriginalGlowTree(actor.Model);', '/* missing actor */'],
  ['rebuilt model not retired', 'selectiveBloom?.UnregisterOriginalGlowTree(previousModel);', '/* stale model */'],
  [
    'id-reused model not retired',
    'selectiveBloom?.UnregisterOriginalGlowTree(oldTransform.gameObject);',
    '/* stale id */',
  ],
  [
    'removed actor not retired',
    'selectiveBloom?.UnregisterOriginalGlowTree(item.Value.gameObject);',
    '/* stale removed */',
  ],
  ['sector root not refreshed', 'selectiveBloom.RegisterOriginalGlowTree(root);', '/* no rocks */'],
  ['gate omitted', 'selectiveBloom.RegisterOriginalGlowTree(gateView.gameObject);', '/* no gate */'],
  ['stale source not pruned', 'selectiveBloom.PruneSources();', '/* stale LOD */'],
  [
    'ungated refresh',
    'if (enhancedGraphics)\n                {\n                    selectiveBloom.RegisterOriginalGlowTree(root);',
    'if (true)\n                {\n                    selectiveBloom.RegisterOriginalGlowTree(root);',
  ],
  ['reset retained prior sources', 'if (selectiveBloom) selectiveBloom.ClearSources();', '/* stale sector */'],
];
for (const [name, oldCode, newCode] of hostMutants) {
  requireSource(
    world.includes(oldCode) && !lifecycle(world.replace(oldCode, newCode)),
    `host mutant survived: ${name}`,
  );
}
for (const [name, oldCode, newCode] of [
  ['arbitrary bright material', 'material.shader != OriginalArt.Glow.shader', 'material.color.grayscale < .6f'],
  ['cockpit bloom', 'renderer.GetComponentInParent<CockpitView>()', 'false'],
  ['lost source tint', 'Register(renderer, renderer.sharedMaterial.color)', 'Register(renderer, Color.white)'],
  ['disabled renderer registered', '!renderer.enabled', 'false'],
]) {
  requireSource(
    candidate.includes(oldCode) && !classify(candidate.replace(oldCode, newCode)),
    `source mutant survived: ${name}`,
  );
}
requireSource(
  !mask.replace('if(i.eye>sceneEye) discard;', 'if(i.eye<sceneEye) discard;').includes('if(i.eye>sceneEye) discard;'),
  'inverted opaque occlusion mutant survived',
);
requireSource(
  !candidate.replace('|| sources.Count == 0', '|| false').includes('|| sources.Count == 0'),
  'missing zero-source blit mutant survived',
);
console.log(
  `PASS installed original glow host source: ${assertions} assertions, 15 host/source mutants; Unity GPU/player unrun`,
);
