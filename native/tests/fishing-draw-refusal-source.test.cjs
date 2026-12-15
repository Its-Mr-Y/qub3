'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const base = path.resolve(__dirname, '../Unity/Assets/QUB3');
const view = fs.readFileSync(path.join(base, 'Runtime/NativeFishingView.cs'), 'utf8');
const scene = fs.readFileSync(path.join(base, 'Core/NativeFishingScene.cs'), 'utf8');
const cache = fs.readFileSync(path.join(base, 'Core/NativeFishingSceneCache.cs'), 'utf8');
function sameGate(source) {
  const body = source
    .split('public FishingDrawRefusal OwnRopeRefusalForSmoke(Game game)')[1]
    ?.split('public FishingSceneRefusal OwnSceneRefusalForSmoke')[0];
  assert.ok(body, 'diagnostic is a view-owned read only');
  for (const clause of [
    'game.FishingScopeCurrent()',
    'ReferenceEquals(owner, game)',
    'ReferenceEquals(world, game.World)',
    'generation != game.Generation',
    'mid != game.MatchMid',
    'epoch != game.WorldEpoch',
    'spawn != game.Predictor.Spawn',
    '!game.LocalAlive',
    'actor.Hidden',
    'game.Fishing.LocalLine(game.You)',
    'ReferenceEquals(line.Owner, actor)',
    'ownRefusal.Read(Time.frameCount, actor, line)',
  ])
    assert.ok(body.includes(clause), `missing scope/identity/frame guard ${clause}`);
  assert.doesNotMatch(body, /TryFrame|TryCapture|DrawRoute|AfterNearSubmission/);
}
function samePath(source) {
  assert.match(
    source,
    /if \(!sceneCache\.TryFrame\(game, frameSeconds, out var capture, out var rocks, out var sceneShips\)\)\s*\{\s*#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR\s*ownSceneRefusal = sceneCache\.LastRefusal; ownWorldFailure = sceneCache\.LastWorldFailure;[\s\S]*?ownRefusal\.Record\(Time\.frameCount, FishingDrawRefusal\.SceneCaptureRejected\);/,
  );
  assert.match(
    source,
    /DrawRoute\(visual, line\.Rope, view\);\s*#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR\s*visual\.Receipt\.AfterFarRendererUpdate\(Time\.frameCount,[\s\S]*?visual\.Route\.vertexCount\);/,
  );
  assert.match(
    source,
    /Graphics\.DrawMeshInstanced\(chain, 0, chainMaterial, matrices, line\.Rope\.LinkCount,[\s\S]*?view\.FlightCamera\);\s*#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR\s*visual\.Receipt\.AfterNearSubmission\(Time\.frameCount, line\.Rope\.LinkCount\);/,
  );
  assert.match(
    source,
    /if \(mine && visual\.Receipt\.Read\(Time\.frameCount, actor, line\)\.HasCurrentSubmission\)\s*ownRefusal\.Record\(Time\.frameCount, FishingDrawRefusal\.None\)/,
  );
  assert.match(source, /if \(\(!firstLine \|\| !resourcesReady\) && !capture\.TryGetRocks\(out rocks, out _\)\)/);
}
test('diagnostic preserves original full gate and AFTER-Unity submission; wrong controls fail', () => {
  sameGate(view);
  samePath(view);
  const gateStart = view.indexOf('public FishingDrawRefusal OwnRopeRefusalForSmoke(Game game)');
  const prefix = view.slice(0, gateStart),
    gate = view.slice(gateStart);
  assert.throws(() => sameGate(prefix + gate.replace('epoch != game.WorldEpoch || ', '')), /epoch/);
  assert.throws(() => sameGate(prefix + gate.replace('ReferenceEquals(line.Owner, actor)', 'true')), /line.Owner/);
  assert.throws(
    () =>
      samePath(
        view.replace('!sceneCache.TryFrame(game, frameSeconds', 'false && !sceneCache.TryFrame(game, frameSeconds'),
      ),
    /TryFrame/,
  );
  assert.throws(
    () =>
      samePath(
        view.replace(
          'if (mine && visual.Receipt.Read(Time.frameCount, actor, line).HasCurrentSubmission)',
          'if (mine)',
        ),
      ),
    /HasCurrentSubmission/,
  );
  assert.match(
    scene,
    /if \(!ProposedPublishedFishingWorldBridge\.TryCapture\(world, Scope, out rocks, out worldFailure\)\) return false;\s*if \(!TryShips\(game, frameSeconds/,
  );
  assert.match(cache, /if \(!capture\.TryGetRocks\(out currentRocks, out var failure\)\)/);
});

// Passive diagnostics must not preserve a failed scene by replacing the old Clear teardown.
test('refusal diagnostics preserve failed callback teardown and cannot substitute for draw acceptance', () => {
  function teardown(v) {
    const branch = v
      .split('if ((!firstLine || !resourcesReady) && !capture.TryGetRocks(out rocks, out _))')[1]
      ?.split('firstLine = false;')[0];
    assert.ok(branch, 'per-line rocks gate present');
    assert.match(branch, /Clear\(\); return;/, 'original complete teardown retained');
    assert.doesNotMatch(branch, /ClearVisuals\(\); return;/, 'no diagnostic-driven cache retention');
  }
  teardown(view);
  assert.throws(
    () =>
      teardown(
        view.replace(
          'Clear(); return;\n                }\n                firstLine',
          'ClearVisuals(); return;\n                }\n                firstLine',
        ),
      ),
    /teardown|retention/,
  );
  const smoke = fs.readFileSync(path.join(base, 'Runtime/NativeFishingSmoke.cs'), 'utf8');
  const observe = smoke.split('void Observe(Game g)')[1]?.split('void BeginTravel(Game g)')[0];
  assert.ok(
    observe.indexOf('var draw = view.OwnRopeReceiptForSmoke(g);') < observe.indexOf('view.OwnRopeRefusalForSmoke(g)'),
    'read diagnostics only after strict receipt',
  );
  for (const name of [
    'OwnRopeRefusalForSmoke',
    'OwnSceneRefusalForSmoke',
    'OwnWorldRefusalForSmoke',
    'OwnShipRefusalForSmoke',
    'OwnFailedShipIdForSmoke',
  ])
    assert.ok(observe.includes('view.' + name + '(g)'), name);
  assert.match(smoke, /g\.Predictor\.LastAck < castSequence \|\| !draw\.HasCurrentSubmission/);
  assert.doesNotMatch(smoke, /if \(.*OwnRopeRefusalForSmoke.*None/);
});
