const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../..');
const smoke = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFishingSmoke.cs'), 'utf8');
const host = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
const view = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFishingView.cs'), 'utf8');
function contract(hostSource, smokeSource, viewSource) {
  assert.match(smokeSource, /^#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR/m);
  assert.match(
    hostSource,
    /#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR\s+fishing \|= Flag\("--native-fishing-smoke"\);\s+#endif[\s\S]*?nativeFishingRequested = launch\.Fishing;/,
  );
  assert.match(hostSource, /if \(fishingSmoke && enabled\)\s+cmd = fishingSmoke\.Drive\(cmd\);/);
  assert.match(hostSource, /public void ReconnectForFishingSmoke\(\)[\s\S]*?Reconnect\(\);/);
  assert.doesNotMatch(smokeSource, /\b(?:game|g|app\.CurrentGame)\.(?:Step|Flush|Pump|Receive|Send|FishingRequest)\(/);
  assert.match(smokeSource, /InputSystem\.QueueStateEvent\(mouse, pointer\);/);
  assert.match(smokeSource, /return NativeSectorSmoke\.Steer\(command, g\.Predictor\.State, route\[waypoint\]\);/);
  assert.match(smokeSource, /phase\?\.Phase != FishingPhase\.Wait\) return; \/\/ sent cast alone proves nothing/);
  assert.match(
    smokeSource,
    /!app\.LastCommand\.FirePrimary && !app\.LastCommand\.FireSecondary\s*&& !app\.LastCommand\.FishingTool && \(app\.LastCommand\.Flags & 35\) == 0\s*&& g\.Fishing\.Phase\.Snapshot == null/,
  );
  assert.match(
    smokeSource,
    /g\.PilotId == pilot && g\.FishingScopeCurrent\(\) && g\.LocalAlive\s*&& g\.WorldEpoch != epoch && g\.Fishing\.LocalLine\(g\.You\) == null/,
  );
  assert.match(smokeSource, /Require\(Time\.frameCount > capturedFrame, "screenshot-requests-not-distinct-frames"\);/);
  assert.match(smokeSource, /g\.Fishing\.LastCatch != null && acceptedCatch == null/);
  assert.match(smokeSource, /Require\(g\.Sector == "hub" && !g\.FishingScopeCurrent\(\) && g\.LocalAlive/);
  assert.match(smokeSource, /checks\.Add\("fresh-hub-normal-flight-not-fishing-scope"\);\s*BeginTravel\(g\);/);
  assert.match(smokeSource, /StageTo\(noRig \? Stage\.NoRigArm : Stage\.Arm\);/);
  assert.match(smokeSource, /no-bite-in-15s-source-exposure-unknown/);
  assert.match(smokeSource, /app\.LastCommand\.FishingTool && \(app\.LastCommand\.Flags & 35\) == 0/);
  assert.match(smokeSource, /g\.Combat\.OwnBeamEvents == 0 && g\.Combat\.OwnBoltEvents == 0/);
  assert.match(smokeSource, /actualScreenshotVisualApproval"] = false/);
  assert.match(viewSource, /public FishingDrawSubmissionSnapshot OwnRopeReceiptForSmoke/);
  assert.match(viewSource, /Neither path proves any pixels were rendered/);
}
test('development-only observer uses regular Input/Command and original server receipts', () => {
  contract(host, smoke, view);
});
test('Hub cannot arm before ordinary Drift gate and no-rig must arm there', () => {
  assert.throws(
    () =>
      contract(
        host,
        smoke.replace('g.Sector == "hub" && !g.FishingScopeCurrent()', 'g.Sector == "hub" && g.FishingScopeCurrent()'),
        view,
      ),
    /hub/,
  );
  assert.throws(
    () => contract(host, smoke.replace('StageTo(noRig ? Stage.NoRigArm : Stage.Arm)', 'StageTo(Stage.Arm)'), view),
    /NoRigArm/,
  );
});
test('denied no-rig gun fallback wrong variant rejected', () => {
  assert.throws(
    () =>
      contract(
        host,
        smoke.replace(
          '!app.LastCommand.FirePrimary && !app.LastCommand.FireSecondary',
          'app.LastCommand.FirePrimary && app.LastCommand.FireSecondary',
        ),
        view,
      ),
    /FirePrimary/,
  );
});
test('sent cast without accepted private fs wrong variant rejected', () => {
  assert.throws(
    () =>
      contract(
        host,
        smoke.replace(
          'if (phase?.Phase != FishingPhase.Wait) return; // sent cast alone proves nothing',
          '// pretend sent cast accepted',
        ),
        view,
      ),
    /sent cast alone/,
  );
});
test('release with missing bit32 check wrong variant rejected', () => {
  assert.throws(
    () =>
      contract(
        host,
        smoke.replace(
          'app.LastCommand.FishingTool && (app.LastCommand.Flags & 35) == 0',
          'app.LastCommand.FishingTool',
        ),
        view,
      ),
    /Flags/,
  );
});
test('same-pilot reconnect and distinct screenshot frame wrong variants rejected', () => {
  assert.throws(
    () =>
      contract(
        host,
        smoke.replace(
          'Require(g.PilotId == pilot && g.FishingScopeCurrent()',
          'Require(g.PilotId != pilot && g.FishingScopeCurrent()',
        ),
        view,
      ),
    /PilotId/,
  );
  assert.throws(
    () => contract(host, smoke.replace('Time.frameCount > capturedFrame', 'Time.frameCount >= capturedFrame'), view),
    /distinct-frames/,
  );
});

test('travel readiness uses the full bounded route deadline, never the shorter post-cast deadline', () => {
  // Actual build3 refused at Travel+40 while accepted Drift scope was valid.
  // A normal gate flight and its initial geometry must share one bounded deadline.
  assert.match(smoke, /LimitSeconds = 240, TravelLimitSeconds = 155/);
  assert.match(
    smoke,
    /ReadinessLimit\(Stage current\) => current == Stage.Ready \? 75\s*: current == Stage.Travel \? TravelLimitSeconds : 40/,
  );
  assert.match(smoke, /Require\(Now - entered < ReadinessLimit\(stage\),/);
  assert.match(smoke, /Require\(Now - entered < TravelLimitSeconds, "hub-to-drift-normal-gate-timeout"\)/);
  assert.doesNotMatch(smoke, /stage == Stage.Ready \? Now - entered < 75 : Now - entered < 40/);
  for (const field of [
    'flightControlsReady',
    'visualReady',
    'geometryCompleted',
    'geometryTotal',
    'loadingPhase',
    'loadingReady',
  ])
    assert.ok(smoke.includes('["' + field + '"]'), field + ' passive diagnostic missing');
});
