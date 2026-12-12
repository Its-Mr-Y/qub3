'use strict';
// Source-bound development observer checks; actual player/server acceptance is separate.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const runtime = path.resolve(__dirname, '../Unity/Assets/QUB3/Runtime');
const smoke = fs.readFileSync(path.join(runtime, 'NativeDeathSmoke.cs'), 'utf8');
const host = fs.readFileSync(path.join(runtime, 'NativeApp.cs'), 'utf8');
test('death observer is development-only and uses normal movement, not outcomes', () => {
  assert.ok(smoke.startsWith('#if DEVELOPMENT_BUILD || UNITY_EDITOR'));
  const drive = smoke.slice(smoke.indexOf('public Command Drive('), smoke.indexOf('void Finish('));
  assert.match(drive, /NativeSectorSmoke\.Steer\(input, g\.Predictor\.State,/);
  assert.match(drive, /g\.TryRemotePose\(other\.Id, remoteFrameSeconds, out var pose\)/);
  assert.doesNotMatch(drive, /\.Pose\(|\.Send\(|\.Step\(|\.Flush\(|input\.Fire\w*\s*=/);
  assert.doesNotMatch(smoke, /g\.(Hp|Shield|LocalAlive|You|PilotId)\s*=(?!=)|Predictor\.State\.\w+\s*=/);
});
test('host preserves one captured remote clock and normal drive command path', () => {
  const at = host.indexOf('GetComponent<NativeDeathSmoke>()?.Observe(game,');
  assert.ok(at > host.indexOf('double remoteFrameSeconds = Time.realtimeSinceStartupAsDouble;'));
  assert.ok(at > host.indexOf('game.Pump(remoteFrameSeconds)'));
  assert.match(host.slice(at, at + 180), /Risks\.ActivateForSmoke, remoteFrameSeconds/);
  assert.match(host, /if \(deathSmoke && enabled\)\s+cmd = deathSmoke\.Drive\(cmd\);/);
});
test('death gate requires received countdown and new Hub match, not kill text or reconnect', () => {
  for (const guard of [
    'g.Death.HasCountdown && !g.Death.Alive && g.Hp == 0',
    'g.Death.Seconds >= 4.5 && g.Death.Seconds <= 6.5',
    'g.MatchMid != rimMid && g.WorldEpoch > rimEpoch',
    'g.Predictor.LastAck > resumeSequence',
    'g.Session.Generation == generation && g.PilotId == pilot',
  ])
    assert.ok(smoke.includes(guard), guard);
  assert.doesNotMatch(smoke, /\.Reconnect\(|\.Receive\(|\.Accept\(|\.Send\(/);
  assert.match(smoke, /countdownDecreased,\s+"Hub return before second distinct received s countdown"/);
});
test('Rim warning acceptance is current visible semantic UI, never raw rimok', () => {
  assert.match(smoke, /ReferenceEquals\(warning, currentWarning\)/);
  assert.match(smoke, /Now - warningAt >= 1/);
  assert.match(smoke, /riskAction\("rim.accept"\)/);
  assert.match(smoke, /\["physicalConsentOrInputTested"\] = false/);
});
