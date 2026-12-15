'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const view = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/WorldView.cs', 'utf8');
const surface = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/ShipSurfaceView.cs', 'utf8');
const shader = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/Resources/ShipSurfaceCloak.shader', 'utf8');
const source = fs.readFileSync(root + '/public/_partA.js', 'utf8');
const sourceDraw = fs.readFileSync(root + '/public/_partB.js', 'utf8');
function check(w, s) {
  return (
    w.includes('shipSurface?.Dispose();') &&
    w.includes('shipSurface = new ShipSurfaceView();') &&
    w.includes(
      'combatAudioDrawSpawns.Remove(pair.Key);\n                    drawnDeathSources.Remove(pair.Key);\n                    statusParticles?.Hide(pair.Key); spawnShimmer?.Hide(pair.Key);\n                    shipFx?.Hide(pair.Key);\n                    shipSurface?.Hide(pair.Key);',
    ) &&
    w.includes('shipSurface?.Hide(item.Key);') &&
    w.includes('bool surfaceReady = t.gameObject.activeSelf && (isLocal || ShipFxRules.RemoteReady(') &&
    w.includes(
      'bool cloakedSurface = decoy || ShipSurfacePolicy.CloakBody(\n                        true, isLocal, state.Skill.Cloak, info.SnapshotFlags);',
    ) &&
    w.includes('shipSurface?.Draw(pair.Key, info, actor, cloakedSurface);') &&
    w.includes(
      'shipShield?.Draw(pair.Key, info, actor, ShipVideoEffects.Combat(enhancedGraphics && visualCombat, !cloakedSurface), now, FlightCamera);',
    ) &&
    w.includes('combatAudioDrawSpawns[pair.Key] = info.ScopeSpawn;') &&
    w.indexOf('combatAudioDrawSpawns[pair.Key] = info.ScopeSpawn;') < w.indexOf('shipSurface?.Draw(') &&
    w.indexOf('shipSurface?.Draw(') < w.indexOf('shipFx?.Draw(') &&
    w.indexOf('shipFx?.Draw(') <
      w.indexOf('combatView?.Draw(game, visualPosition, now, this, localFire, visualQuality)') &&
    s.includes('ReferenceEquals(prior.Actor, actor) && prior.Spawn == actor.ScopeSpawn') &&
    s.includes('prior.GeometryKey == visual.GeometryKey') &&
    s.includes('body.sharedMaterial = glow.sharedMaterial = cloak;') &&
    s.includes('binding.Body.sharedMaterial = binding.BodyMaterial;') &&
    s.includes('binding.Glow.sharedMaterial = binding.GlowMaterial;') &&
    s.includes('OwnedUnityResources.Release(cloak);') &&
    s.includes('root.GetChild(i)') &&
    s.includes('child.name == "Original material 1"')
  );
}
assert(check(view, surface), 'current installed cloak draw/reset path');
for (const [a, b] of [
  ['shipSurface?.Hide(pair.Key);', '// omitted hide'],
  [
    'bool surfaceReady = t.gameObject.activeSelf && (isLocal || ShipFxRules.RemoteReady(',
    'bool surfaceReady = true || (isLocal || ShipFxRules.RemoteReady(',
  ],
  ['state.Skill.Cloak, info.SnapshotFlags', '0, info.SnapshotFlags'],
  [
    'shipShield?.Draw(pair.Key, info, actor, ShipVideoEffects.Combat(enhancedGraphics && visualCombat, !cloakedSurface), now, FlightCamera);',
    '// omitted shield / cloak gating',
  ],
  ['combatAudioDrawSpawns[pair.Key] = info.ScopeSpawn;', '// removed prior remote sound record'],
]) {
  assert(view.includes(a));
  assert(!check(view.replace(a, b), surface), 'unrejected caller mutant ' + a);
}
for (const [a, b] of [
  ['prior.Spawn == actor.ScopeSpawn', 'true'],
  ['prior.GeometryKey == visual.GeometryKey', 'true'],
  ['body.sharedMaterial = glow.sharedMaterial = cloak;', '// omitted body material swap'],
  ['binding.Body.sharedMaterial = binding.BodyMaterial;', '// omitted body restore'],
  ['child.name == "Original material 1"', 'child.name == "gear"'],
]) {
  assert(surface.includes(a));
  assert(!check(view, surface.replace(a, b)), 'unrejected resource mutant ' + a);
}
assert(source.includes('color: 0x9fd8ff') && source.includes('opacity: 0.16') && source.includes('depthWrite: false'));
assert(sourceDraw.includes('ch[1].material = ck ? MAT_CLOAK : MAT_GLOW;'));
assert(shader.includes('Blend SrcAlpha One') && shader.includes('ZWrite Off') && shader.includes('Cull Back'));
console.log('PASS installed draw/cleanup/source cloak shader and 9 wrong caller/resource variants');
