#!/usr/bin/env node
'use strict';
// Installed original browser/Unity source oracle for unlimited MAT_GLOW registry.
// Actual registration lifecycle executes in native/tests/BloomChecks (linked source).
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const browser = read('public/_visuals.js');
const candidate = read('native/Unity/Assets/QUB3/Runtime/SelectiveBloomCandidate.cs');
const registry = read('native/Unity/Assets/QUB3/Runtime/SelectiveBloomRegistry.cs');
const art = read('native/Unity/Assets/QUB3/Runtime/OriginalArt.cs');
let checks = 0;
function check(ok, why) {
  checks++;
  if (!ok) throw Error(why);
}
function indexed(src, helper) {
  return (
    src.includes('new SelectiveBloomRegistry<Renderer, Color>()') &&
    src.includes('renderer && sources.Register(renderer, tint, submesh);') &&
    src.includes('foreach (var item in sources.Entries)') &&
    src.includes('commands.DrawRenderer(item.Renderer, Mask(item.Tint), item.Submesh);') &&
    !/MaxSources|sources\.Count\s*[>=]=?\s*128/.test(src) &&
    helper.includes('sources[(renderer, submesh)] = new Source(renderer, tint, submesh);') &&
    helper.includes('public IEnumerable<Source> Entries => sources.Values;') &&
    !/MaxSources|sources\.Count\s*[>=]=?\s*128/.test(helper)
  );
}
function exactTint(src, helper) {
  const mask = src.slice(src.indexOf('Material Mask(Color tint)'), src.indexOf('void OnRenderImage('));
  return (
    mask.includes('material = new Material(maskShader)') &&
    mask.includes('material.SetColor("_Color", tint);') &&
    mask.includes('masks.Add(tint, material);') &&
    mask.includes('return material;') &&
    !mask.includes('foreach (var old in masks.Values) return old;') &&
    !mask.includes('return masks.Values') &&
    src.includes('var inUse = sources.ActiveTints();') &&
    src.includes('if (!inUse.Contains(tint)) retiredTints.Add(tint);') &&
    src.includes('masks.Remove(tint);') &&
    helper.includes('foreach (var source in sources.Values) activeTints.Add(source.Tint);')
  );
}
function lifetime(src, helper) {
  return (
    src.includes('sources.Prune(renderer => renderer is MeshRenderer mesh && OriginalGlow(mesh)') &&
    src.includes('mesh.gameObject.activeInHierarchy') &&
    src.includes('public void ClearSources()') &&
    src.includes('sources.Clear();\n            PruneTintMaterials();') &&
    src.includes('if (OriginalGlow(renderer)) Register(renderer, renderer.sharedMaterial.color);') &&
    src.includes('public void Unregister(Renderer renderer) => sources.Unregister(renderer);') &&
    helper.includes('foreach (var key in retire) sources.Remove(key);') &&
    helper.includes('sources.Clear();') &&
    helper.includes('retire.Clear();') &&
    helper.includes('activeTints.Clear();')
  );
}
check(
  /visualBloomSource\(o, m\)/.test(browser) &&
    browser.includes('!m.userData.visualGas') &&
    browser.includes('m === MAT_GLOW'),
  'original browser selective inclusion/exclusion changed',
);
check(
  browser.includes('scene.traverseVisible(o =>') &&
    browser.includes('const dark = materials.map(') &&
    !browser.includes('if (VIS.sources.length === 128)'),
  'browser renders all admitted source materials, not brightest128',
);
check(
  art.includes('new Material(kind == 1 ? Glow : Lit)') &&
    art.includes('part.AddComponent<MeshRenderer>().sharedMaterial = g == 0 ? Lit : Glow;'),
  'actual original art kind and voxel glow class drift',
);
check(indexed(candidate, registry), 'candidate must index every explicit original glow renderer, with no magic cap');
check(exactTint(candidate, registry), 'mask must use its own tint and retire truly unused cached tint materials');
check(lifetime(candidate, registry), 'retire, prune and reset must remove actual source entries/tints');
check(
  candidate.includes('material.shader != OriginalArt.Glow.shader') &&
    candidate.includes('renderer.GetComponentInParent<CockpitView>()'),
  'arbitrary bright/gas/cockpit renderers must not be admitted',
);
check(
  candidate.includes(
    'if (!SelectiveBloomPolicy.Active(EnhancedGraphics, BloomFeature, supported) || sources.Count == 0)',
  ) && candidate.includes('if (withheldCockpit) CompositeCockpit(target);'),
  'zero-source and cockpit fallback contract drift',
);
for (const [label, mutant, test] of [
  [
    'old128 admission cap',
    candidate.replace(
      'renderer && sources.Register(renderer, tint, submesh);',
      'renderer && sources.Count < 128 && sources.Register(renderer, tint, submesh);',
    ),
    s => indexed(s, registry),
  ],
  [
    'old wrong cached tint',
    candidate.replace(
      'return material;\n        }\n\n        void OnRenderImage(',
      'foreach (var old in masks.Values) return old;\n            return material;\n        }\n\n        void OnRenderImage(',
    ),
    s => exactTint(s, registry),
  ],
  [
    'drop source tint',
    candidate.replace('material.SetColor("_Color", tint);', 'material.SetColor("_Color", Color.white);'),
    s => exactTint(s, registry),
  ],
  [
    'inverted material prune',
    candidate.replace('OriginalGlow(mesh)', '!OriginalGlow(mesh)'),
    s => lifetime(s, registry),
  ],
  [
    'stale cloak material still admitted',
    candidate.replace(
      'OriginalGlow(mesh)\n                && mesh.gameObject.activeInHierarchy',
      'mesh.enabled\n                && mesh.gameObject.activeInHierarchy',
    ),
    s => lifetime(s, registry),
  ],
  [
    'no cache prune',
    candidate.replace('if (!inUse.Contains(tint)) retiredTints.Add(tint);', 'if (false) retiredTints.Add(tint);'),
    s => exactTint(s, registry),
  ],
  [
    'no indexed registration',
    registry.replace(
      'sources[(renderer, submesh)] = new Source(renderer, tint, submesh);',
      '/* no registered renderer */',
    ),
    s => indexed(candidate, s),
  ],
  [
    'lost exact eligibility',
    candidate.replace('material.shader != OriginalArt.Glow.shader', 'material.color.grayscale > .5f'),
    s => s.includes('material.shader != OriginalArt.Glow.shader'),
  ],
]) {
  check(mutant !== (label === 'no indexed registration' ? registry : candidate), `mutation missing: ${label}`);
  check(!test(mutant), `actual wrong-source mutant survived: ${label}`);
}
console.log(
  `PASS original/installed uncapped bloom registration ${checks} source checks, 8 wrong-source mutants; GPU/scene untested`,
);
