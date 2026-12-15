'use strict';
// Source-observed host wiring, not a Unity player invocation. Core clock executes in C# test.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const app = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
function valid(host) {
  return (
    /float dt = Mathf\.Min\(Time\.unscaledDeltaTime, \.1f\);/.test(host) &&
    /TargetFrameClock\.TrySeconds\(Time\.unscaledDeltaTime, out targetFrameSeconds\)/.test(host) &&
    /targetAdapter\.CompleteAfterSteps\(targetFrameNumber, targetFrameSeconds\)/.test(host) &&
    /if \(targetingFrame\)\s+targetAdapter\.CaptureAfterPump\(\+\+targetFrameNumber, remoteFrameSeconds\);\s+else\s+targetAdapter\?\.Suspend\(\);/.test(
      host,
    ) &&
    /if \(targetingFrame\)\s+targetAdapter\.CompleteAfterSteps\(targetFrameNumber, targetFrameSeconds\)/.test(host) &&
    host.indexOf('targetAdapter.CaptureAfterPump(++targetFrameNumber') < host.indexOf('game.Step(cmd);') &&
    host.indexOf('game.Step(cmd);') < host.indexOf('targetAdapter.CompleteAfterSteps(targetFrameNumber')
  );
}
assert(valid(app), 'host must use raw unscaled HUD delta, separate flight accumulator and ordered steps');
assert(
  !valid(
    app.replace(
      'CompleteAfterSteps(targetFrameNumber, targetFrameSeconds)',
      'CompleteAfterSteps(targetFrameNumber, dt)',
    ),
  ),
  'semantic wrong variant reusing .1 flight cap must be rejected',
);
assert(
  !valid(
    app.replace('TrySeconds(Time.unscaledDeltaTime, out targetFrameSeconds)', 'TrySeconds(dt, out targetFrameSeconds)'),
  ),
  'wrong variant feeding already capped flight delta must be rejected',
);
console.log(
  'PASS host clock wiring: raw unscaled seconds, zero-step completion after Step, two wrong variants rejected (source structure only)',
);
