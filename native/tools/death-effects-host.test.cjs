'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const read = rel => fs.readFileSync(path.join(root, rel), 'utf8');
test('death presentation uses accepted same-life kills and prior drawn geometry, not newest coalesced pose', () => {
  const game = read('native/Unity/Assets/QUB3/Core/Game.cs');
  const view = read('native/Unity/Assets/QUB3/Runtime/WorldView.cs');
  const policy = read('native/Unity/Assets/QUB3/Core/SourceDeathParticlePolicy.cs');
  assert.match(game, /bool current = Playing && HapticEventScoped\(m\) && Session\.Connected/);
  assert.match(game, /if \(acceptedKill && deathVisualPose != null/);
  assert.match(game, /if \(HapticEventScoped\(m\)\)\s+Haptics\.Kill/);
  assert.ok(game.indexOf('deathVisualPose = new RemoteSample') < game.indexOf('InvalidateRemoteMotion(killed)'));
  for (const guard of [
    'drawn.Spawn != ship.ScopeSpawn',
    'drawn.Generation != game.Generation',
    'drawn.Epoch != game.WorldEpoch',
    'drawn.Mid != game.MatchMid',
    '!ReferenceEquals(drawn.Actor, ship)',
  ])
    assert.ok(view.includes(guard));
  assert.match(view, /JObject\.Parse\(\(string\)geometry\[1\]\)/);
  assert.match(view, /ship\.Id, ship, drawn\.Pose\.P, drawn\.Pose\.Q, drawn\.Pose\.Velocity\.Value/);
  assert.match(view, /P = isLocal \? state\.Position : pose\.P/);
  assert.match(view, /drawnDeathSources\.Clear\(\)/);
  assert.match(view, /DeathBurstAccepted -= OnDeathBurstAccepted/);
  assert.match(view, /deathParticles\?\.Dispose\(\)/);
  assert.match(view, /Death effects unavailable:/);
  assert.match(policy, /!Finite\(v\.X\) \|\| !Finite\(v\.Y\) \|\| !Finite\(v\.Z\)/);
  // Genuine resource names, not compile-only stubs: no GPU/pixel assertion here.
  const renderer = read('native/Unity/Assets/QUB3/Runtime/NativeDeathParticles.cs');
  assert.match(renderer, /Shader\.Find\("QUB3\/OriginalVertexGlow"\)/);
  assert.match(read('native/Unity/Assets/Resources/Shaders/VoxelGlow.shader'), /Shader "QUB3\/OriginalVertexGlow"/);
  assert.match(
    read('native/Unity/Assets/QUB3/Runtime/Resources/ShipFxAdditive.shader'),
    /Shader "QUB3\/ShipFxAdditive"/,
  );
});
