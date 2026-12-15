'use strict';
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const world = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/WorldView.cs', 'utf8');
const game = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Core/Game.cs', 'utf8');
const fx = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/ShipFxView.cs', 'utf8');
const plume = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/ShipAchievementPlume.cs', 'utf8');
const shader = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/Resources/ShipFxAdditive.shader', 'utf8');
const radTex = fs.readFileSync(root + '/public/_partA.js', 'utf8');
const T = require(root + '/node_modules/three');
const S = require(root + '/shared.js')(T);
const near = (src, a, b) => src.includes(a) && src.includes(b) && src.indexOf(a) < src.indexOf(b);
const check = (w, f) =>
  near(w, 'shipFx?.Dispose();', 'shipRoot.SetActive(false)') &&
  near(w, 'shipFx?.Rebase();', 'foreach (var pair in game.Ships)') &&
  near(
    w,
    'double shipFxFrameSeconds = ShipFxRules.BrowserFrameSeconds(Time.unscaledDeltaTime);',
    'shipFx?.BeginFrame(shipFxFrameSeconds);',
  ) &&
  near(w, 'shipFx?.BeginFrame(shipFxFrameSeconds);', 'foreach (var pair in game.Ships)') &&
  w.includes(
    'gear.Show(\n                        pair.Key == game.You ? state.GearDown : (info.SnapshotFlags.Value & 8192) != 0,\n                        (float)shipFxFrameSeconds',
  ) &&
  w.includes(
    'if (!isLocal && !remoteVisible)\n                {\n                    combatAudioDrawSpawns.Remove(pair.Key);\n                    drawnDeathSources.Remove(pair.Key);\n                    statusParticles?.Hide(pair.Key); spawnShimmer?.Hide(pair.Key);\n                    shipFx?.Hide(pair.Key);',
  ) &&
  near(
    w,
    'boundActors.Remove(pair.Key);\n                    drawnDeathSources.Remove(pair.Key);\n                    shipFx?.Hide(pair.Key);',
    'if (!ships.TryGetValue(pair.Key, out var t))',
  ) &&
  near(w, 'combatAudioDrawSpawns[pair.Key] = info.ScopeSpawn;', 'shipFx?.Draw(') &&
  near(w, 'shipFx?.Draw(', 'combatView?.Draw(game, visualPosition, now, this, localFire, visualQuality)') &&
  w.includes(
    'ShipFxRules.RemoteReady(\n                    info.SnapshotFlags, remoteVisible, pose?.Velocity.HasValue == true)',
  ) &&
  w.includes('isLocal ? (double?)state.Throttle : info.Throttle') &&
  w.includes('isLocal ? state.EngineOff : (info.SnapshotFlags.Value & 4096) != 0') &&
  w.includes('isLocal ? state.Boosting : (info.SnapshotFlags.Value & 2) != 0') &&
  w.includes(
    'isLocal ? ShipFxRules.OwnCloaked(state.Skill.Cloak) :\n                            decoy || ShipFxRules.RemoteCloaked(info.SnapshotFlags),\n                        shipFxFrameSeconds, visualQuality);',
  ) &&
  game.includes('bool hidden = (flags & 128) != 0') &&
  game.includes('ship.Team != viewer.Team') &&
  game.includes('ship.SnapshotFlags = row[13].Type == JTokenType.Integer ? flags : (int?)null;') &&
  f.includes('if (!ReferenceEquals(slot.Actor, actor) || slot.Spawn != spawn || slot.GeometryKey != geometry)') &&
  f.includes(
    'slot.Primed = false;\n                slot.QualitySet = false;\n                slot.Socket = ShipFxRules.EngineSocket',
  ) &&
  f.includes('slot.Trail.SetActive(false);') &&
  f.includes('if (slot == null) return null; // Bound effect pool; do not evict another actor.') &&
  f.includes('slot.ExhaustTime = new System.Random(unchecked(id * 131 + spawn)).NextDouble();') &&
  f.includes('s.ExhaustTime += dt * ShipFxRules.ExhaustRate(s.Boosting);') &&
  f.includes('slot.Boosting = boost;') &&
  f.includes('ShipFxRules.TrailPulse(i, slot.ExhaustTime)') &&
  f.includes('ShipFxRules.EngineFlicker(slot.ExhaustTime), slot.HullSize') &&
  f.includes('throttle.Value, boost, slot.ExhaustTime);') &&
  f.includes('quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };') &&
  f.includes('bool emission = ShipFxRules.EmissionVisible(engineOff, cloaked);') &&
  f.includes('if (ShipFxRules.TrailVisible(quality)) slot.Trail.SetActive(emission);') &&
  f.includes('ShipFxRules.QualityChanged(ref slot.Quality, ref slot.QualitySet, quality)') &&
  f.includes('bool spriteOn = emission && throttle.HasValue;') &&
  near(f, 'if (!spriteOn) return;', 'plume?.Draw(slot.Index, slot.TrailId, slot.Core, slot.Edge,');
assert(check(world, fx), 'current source lifecycle must retain strict draw order and resets');
for (const [a, b] of [
  ['shipFx?.Rebase();', '// removed rebase'],
  ['shipFx?.BeginFrame(shipFxFrameSeconds);', '// removed plume clock'],
  [
    'double shipFxFrameSeconds = ShipFxRules.BrowserFrameSeconds(Time.unscaledDeltaTime);',
    'double shipFxFrameSeconds = Math.Min(.25, Time.unscaledDeltaTime, visualQuality);',
  ],
  ['(float)shipFxFrameSeconds\n                    );', 'Time.unscaledDeltaTime\n                    );'],
  ['isLocal ? ShipFxRules.OwnCloaked(state.Skill.Cloak) :', 'isLocal ? false :'],
  ['ShipFxRules.RemoteCloaked(info.SnapshotFlags),', 'false,'],
  [
    'ShipFxRules.RemoteCloaked(info.SnapshotFlags),\n                        shipFxFrameSeconds, visualQuality);',
    'ShipFxRules.RemoteCloaked(info.SnapshotFlags),\n                        Time.unscaledDeltaTime, visualQuality);',
  ],
  ['combatAudioDrawSpawns[pair.Key] = info.ScopeSpawn;', '// removed preceding draw record'],
  ['isLocal ? (double?)state.Throttle : info.Throttle', 'isLocal ? (double?)state.Throttle : 0'],
  ['pose?.Velocity.HasValue == true', 'true'],
  ['shipFx?.Hide(pair.Key);', '// removed scope hide'],
]) {
  assert(world.includes(a));
  assert(!check(world.replace(a, b), fx), 'wrong WorldView lifecycle variant not rejected: ' + a);
}
for (const [a, b] of [
  ['slot.Spawn != spawn', 'false'],
  ['ShipFxRules.ExhaustRate(s.Boosting)', '1'],
  ['slot.Boosting = boost;', '// boost never reaches the exhaust clock'],
  ['bool emission = ShipFxRules.EmissionVisible(engineOff, cloaked);', 'bool emission = !engineOff;'],
  ['slot.Trail.SetActive(emission);', 'slot.Trail.SetActive(!engineOff);'],
  ['bool spriteOn = emission && throttle.HasValue;', 'bool spriteOn = !engineOff && throttle.HasValue;'],
  ['quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };', '// missing vertex colors'],
  ['!ReferenceEquals(slot.Actor, actor)', 'false'],
  ['slot.GeometryKey != geometry', 'false'],
  [
    'if (slot == null) return null; // Bound effect pool; do not evict another actor.',
    'if (slot == null) return slots[0];',
  ],
]) {
  assert(fx.includes(a));
  assert(!check(world, fx.replace(a, b)), 'wrong FX lifecycle variant not rejected: ' + a);
}
// Palette and achievement shape tables must equal executed shared.js, including achievement unlocks;
// not an invented hue. This does not accept stitch/aurora ribbons.
for (const [id, def] of Object.entries(S.TRAILS)) {
  assert(fx.includes(`{ "${id}", new[] { "${def.core}", "${def.edge}" } }`), 'source trail palette drift ' + id);
  if (def.shape) assert(plume.includes(`{ "${id}", "${def.shape}" }`), 'source achievement shape drift ' + id);
}
assert(radTex.includes("g.addColorStop(0.25, 'rgba(255,255,255,.5)')"));
assert(radTex.includes('c.width = c.height = 64'));
assert(shader.includes('r < .125 ? 1 - 4 * r : max(0, .5 - (r - .125) * (4.0 / 3.0))'));
assert(!shader.replace('r < .125 ? 1 - 4 * r', 'r < .25 ? 1 - 2 * r').includes('r < .125 ? 1 - 4 * r'));
console.log('PASS current lifecycle, source radial stops, palette table, 23 semantic wrong-variant controls');
