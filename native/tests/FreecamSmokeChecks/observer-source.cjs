// Boundary test only. Actual camera/ACK/screenshot acceptance belongs to the lead's player.
const fs = require('node:fs');
const assert = require('node:assert/strict');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../../Unity/Assets/QUB3/Runtime/NativeFreecamSmoke.cs'), 'utf8');
const seams = [
  /#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR/,
  /RuntimeInitializeOnLoadMethod\(RuntimeInitializeLoadType.AfterSceneLoad\)/,
  /if \(app != null\) app.enabled = false;.*BEFORE NativeApp.Start/,
  /IEnumerator Start\(\)[\s\S]*?yield return null;[\s\S]*?NativeFreecamSmokeGuard.Admit[\s\S]*?app.SmokeMode = true;[\s\S]*?signIn.Invoke\(app, null\)/,
  /new GamepadState \{ rightStick = look/,
  /new KeyboardState\(Key.W, Key.D, Key.LeftShift\)/,
  /app.View.Freecam.SameScope/,
  /g.World.Edits.WorldEpoch[\s\S]*?own.ScopeGeneration/,
  /remoteFrameSeconds/,
  /app.View.Relative\(app.View.Freecam.Position\)/,
  /app.View.FlightCamera/,
  /NativeFreecamSmokeGuard.Neutral\(app.LastCommand/,
  /g.Predictor.Sequence > startSeq \+ 8 && g.Predictor.LastAck > startAck/,
  /SelectedMenuRow == "reconnect"/,
  /!ReferenceEquals\(g.World, firstWorld\)/,
  /\["physicalInputAccepted"\] = false/,
  /\["passed"\] = passed/,
  /Application.Quit\(passed && errors == 0 \? 0 : 1\)/,
];
for (const seam of seams) assert.match(source, seam);
for (const forbidden of [
  /\.Step\(/,
  /\.Start\(true,/,
  /\.Stop\(\)/,
  /\.Predict\(/,
  /\.Send\(/,
  /\.ReconnectFor/,
  /\.Position\s*=/,
  /\.Rotation\s*=/,
  /\.LastAck\s*=/,
  /\.Sequence\s*=/,
])
  assert.doesNotMatch(source, forbidden);
console.log(`observer source: ${seams.length} boundaries, no step/pose/outcome injection PASS`);
