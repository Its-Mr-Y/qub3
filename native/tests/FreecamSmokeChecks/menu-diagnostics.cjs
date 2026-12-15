'use strict';
// Actual source-contract guard: instrumentation must retain the build8 refusal.
// It may explain a failed field, NEVER redefine freecam or menu neutrality.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const observer = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFreecamSmoke.cs'), 'utf8');
const host = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
const guard = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/NativeFreecamSmokeGuard.cs'), 'utf8');
const fire = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/FireInput.cs'), 'utf8');
const wire = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/Flight.cs'), 'utf8');
assert.match(
  host,
  /if \(freecam\.Active \|\| freecamFrameOwned\)\s*cmd = SourceFreecam\.Neutral\(engineOff, gearDown\);[^\n]*\n\s*LastCommand = cmd;/,
);
assert.match(host, /cmd\.FireTimeMs = fire\.ClientMilliseconds;/);
assert.match(fire, /ClientMilliseconds =\s*!double\.IsNaN\(nowMs\)/);
assert.match(wire, /if \(FirePrimary \|\| FireSecondary\)\s*\{[\s\S]*?a\.Add\(FireTimeMs\);/);
assert.match(guard, /&& c\.Lift == 0 && c\.Throttle == 0 && c\.FireTimeMs == 0;/);
assert.match(
  observer,
  /case Phase\.Menu:[\s\S]*?Need\(MenuCommandNeutral\(app\.LastCommand, g\.Predictor\.State\.EngineOff,[\s\S]*?"menu-exit-not-neutral"\);/,
);
assert.match(
  observer,
  /if \(sampled\.FirePrimary \|\| sampled\.FireSecondary \|\| sampled\.FireTimeMs < 0[\s\S]*?double\.IsNaN\(sampled\.FireTimeMs\) \|\| double\.IsInfinity\(sampled\.FireTimeMs\)\)/,
);
assert.match(
  observer,
  /sampled\.FireTimeMs = 0;[^\n]*\n\s*return NativeFreecamSmokeGuard\.Neutral\(sampled, engineOff, gearDown\);/,
);
assert.match(observer, /case Phase\.Move:[\s\S]*?Need\(NativeFreecamSmokeGuard\.Neutral\(app\.LastCommand/);
assert.match(observer, /ObserveCommand\(g, previousSeq\);[\s\S]*?switch \(phase\)/);
for (const key of [
  'phase',
  'frame',
  'menu',
  'overlay',
  'sourceFreecamActive',
  'hostDrawSeconds',
  'sequenceBeforeHostFrame',
  'sequenceAfterHostFrame',
  'commandFlags',
  'commandBrake',
  'commandStop',
  'commandFirePrimary',
  'commandFireSecondary',
  'commandSkillMask',
  'commandThrottle',
  'commandFireTimeMs',
  'predictedEngineOff',
  'predictedGearDown',
  'hostEngineOff',
  'hostGearDown',
  'sampledNeutralForPredictedFlags',
  'sampledNeutralForHostFlags',
  'fireMetadataSerialized',
])
  assert.match(observer, new RegExp(`\\["${key}"\\]\\s*=`));
assert.match(observer, /if \(commandTrace\.Count > 24\) commandTrace\.RemoveAt\(0\);/);
assert.match(observer, /\["failureCommand"\] = commandTrace\.Count > 0/);
assert.doesNotMatch(observer, /\.Step\(|\.Predict\(|\.Stop\(\)|\.Send\(|\.LastCommand\s*=/);
console.log('PASS build8 refusal reason and strict input denials retained, menu-only metadata seam verified');
