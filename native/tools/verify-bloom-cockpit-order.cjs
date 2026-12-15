#!/usr/bin/env node
'use strict';
// Executable original-order/source-path counterexample. No GPU/Editor/player.
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const read = file => fs.readFileSync(path.join(root, file), 'utf8');
const browser = read('public/_visuals.js');
const world = read('native/Unity/Assets/QUB3/Runtime/WorldView.cs');
const cockpit = read('native/Unity/Assets/QUB3/Runtime/CockpitView.cs');
const candidate = read('native/Unity/Assets/QUB3/Runtime/SelectiveBloomCandidate.cs');
const shader = read('native/Unity/Assets/Resources/Shaders/SelectiveBloomFinish.shader');
let checks = 0;
function need(ok, reason) {
  checks++;
  if (!ok) throw Error(reason);
}
function order(text, ...parts) {
  let previous = -1;
  for (const part of parts) {
    const next = text.indexOf(part, previous + 1);
    if (next < 0 || next <= previous) return false;
    previous = next;
  }
  return true;
}
const original = () =>
  order(
    browser,
    'COCK.visible = false;',
    'R.setRenderTarget(p.base);',
    'R.render(scene, cam);',
    'p.quad.material = p.composite;',
    'R.render(p.screen, p.camera);',
    'COCK.visible = true;',
    'R.clearDepth();',
    'R.render(scene, cam);',
  );
function native(effect, deck) {
  const precull = effect.slice(effect.indexOf('void OnPreCull()'), effect.indexOf('Material Mask('));
  const image = effect.slice(effect.indexOf('void OnRenderImage('), effect.indexOf('void RenderBloom('));
  const overlay = effect.slice(effect.indexOf('void CompositeCockpit('), effect.indexOf('Material Mask('));
  return (
    precull.includes('SelectiveBloomPolicy.NeedsSceneDepth(EnhancedGraphics,') &&
    precull.includes('sources.Count') &&
    precull.includes('cockpit.WithholdForComposite()') &&
    order(image, 'RenderBloom(source, target);', 'CompositeCockpit(target);', 'RestoreCockpit();') &&
    order(
      overlay,
      'cockpit.RestoreAfterComposite();',
      'commands.SetRenderTarget(destination',
      'commands.ClearRenderTarget(true, false, Color.clear);',
      'cockpit.OverlayRenderer(i)',
      'if (mesh) commands.DrawMesh(mesh, renderer.localToWorldMatrix, renderer.sharedMaterial, 0, 0);',
      'Graphics.ExecuteCommandBuffer(commands);',
    ) &&
    deck.includes('if (withheldForComposite || !deck || !deck.gameObject.activeInHierarchy) return false;') &&
    order(
      deck,
      'public bool WithholdForComposite()',
      'if (visible) renderer.enabled = false;',
      'public void RestoreAfterComposite()',
      'orderedRenderers[i].enabled = preCompositeEnabled[i];',
    ) &&
    deck.includes('material.renderQueue = 3000 + orders.IndexOf((double)data["order"]);') &&
    deck.includes('if (insert < 0)\n                {\n                    orderedRenderers.Add(renderer);') &&
    deck.includes('RestoreAfterComposite();\n            preCompositeEnabled.Clear();')
  );
}
need(original(), 'actual browser COCK base/composite/depth/redraw order drifted');
need(
  world.includes('camera.AddComponent<CockpitView>();') &&
    world.includes('selectiveBloom = camera.AddComponent<SelectiveBloomCandidate>();'),
  'post-composite pass must share flight camera with original cockpit',
);
need(
  world.includes('cockpitView.Draw(game.LocalAlive && Cockpit && (Freecam == null || !Freecam.Active)') &&
    world.includes('FlightCamera.transform.position = Relative(Freecam.Position)'),
  'freecam and original cockpit visibility must be preserved',
);
need(
  candidate.includes('Graphics.Blit(source, destination, finish, 1);') &&
    shader.includes('tex2D(_MainTex,i.uv).rgb+tex2D(_GlowTex,i.uv).rgb*_Strength'),
  'candidate final bloom composite drifted',
);
need(
  candidate.includes(
    'if (!SelectiveBloomPolicy.Active(EnhancedGraphics, BloomFeature, supported) || sources.Count == 0)',
  ) && candidate.includes('Graphics.Blit(source, target);'),
  'off/zero-source must retain ordinary cockpit pass-through',
);
need(
  candidate.includes('void OnDisable() => RestoreCockpit();') &&
    candidate.includes('void OnDestroy()\n        {\n            RestoreCockpit();') &&
    cockpit.includes('public void Release()\n        {\n            RestoreAfterComposite();'),
  'camera/owned cockpit teardown must restore disabled renderers',
);
need(native(candidate, cockpit), 'cockpit was not withheld before base and redrawn after composite');
// Nearby source glow at x1, cockpit pixel x0. Alpha-1 cockpit covers composite.
// This algebra is a source-order counterexample, NOT a screenshot or exact GPU pixel.
const src = 0.15,
  glow = 0.316216 * 0.32;
const oldNative = src + glow;
const browserPixel = src;
const correctedCandidate = src;
need(oldNative > browserPixel && correctedCandidate === browserPixel, 'wrong post-cockpit grading no longer fails');
for (const [name, effectChange, deckChange] of [
  ['cockpit rendered in main pass', ['cockpit.WithholdForComposite()', 'false'], null],
  [
    'post draw moved before bloom',
    [
      'RenderBloom(source, target);\n                CompositeCockpit(target);',
      'CompositeCockpit(target);\n                RenderBloom(source, target);',
    ],
    null,
  ],
  ['missing depth clear', ['commands.ClearRenderTarget(true, false, Color.clear);', '/* depth not cleared */'], null],
  [
    'missing original material draw',
    [
      'if (mesh) commands.DrawMesh(mesh, renderer.localToWorldMatrix, renderer.sharedMaterial, 0, 0);',
      '/* no cockpit */',
    ],
    null,
  ],
  [
    'cockpit restoration removed',
    null,
    ['orderedRenderers[i].enabled = preCompositeEnabled[i];', '/* stays hidden */'],
  ],
  [
    'source queue lost',
    null,
    ['material.renderQueue = 3000 + orders.IndexOf((double)data["order"]);', 'material.renderQueue = 3000;'],
  ],
  [
    'inactive cockpit drawn anyway',
    null,
    [
      'if (withheldForComposite || !deck || !deck.gameObject.activeInHierarchy) return false;',
      'if (withheldForComposite) return false;',
    ],
  ],
]) {
  const mutatedEffect = effectChange ? candidate.replace(effectChange[0], effectChange[1]) : candidate;
  const mutatedDeck = deckChange ? cockpit.replace(deckChange[0], deckChange[1]) : cockpit;
  need(mutatedEffect !== candidate || mutatedDeck !== cockpit, `mutation target missing: ${name}`);
  need(!native(mutatedEffect, mutatedDeck), `production path mutant survived: ${name}`);
}
console.log(
  `PASS original browser/native cockpit order: ${checks} installed-source checks including 7 path mutants; illustrative wrong-after-cockpit +${glow.toFixed(8)} rejected; no GPU/pixel claim`,
);
