'use strict';
// Compile the ACTUAL NativeApp clock gate and CompleteAfterSteps call, extracted
// verbatim into an offline harness with a fake Unity Time and a recording adapter.
// All current shipping Core files compile into the harness; no Editor/player is run.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const output = path.resolve(process.argv[2] || '/tmp/qub3-target-host-clock');
const app = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
function one(source, regex, name) {
  const matches = [...source.matchAll(regex)];
  assert.equal(matches.length, 1, name + ' must have a unique reviewed source preimage');
  return matches[0][0];
}
const gate = one(
  app,
  /double targetFrameSeconds = 0;\s+bool targetingFrame = nativeTargetingRequested && game\.CombatFireSupported && enabled\s+&& TargetFrameClock\.TrySeconds\(Time\.unscaledDeltaTime, out targetFrameSeconds\);\s+if \(targetingFrame\)\s+targetAdapter\.CaptureAfterPump\(\+\+targetFrameNumber, remoteFrameSeconds\);\s+else\s+targetAdapter\?\.Suspend\(\);/g,
  'raw Unity host lock gate',
);
const complete = one(
  app,
  /if \(targetingFrame\)\s+targetAdapter\.CompleteAfterSteps\(targetFrameNumber, targetFrameSeconds\);/g,
  'post-step lock completion',
);
assert(app.indexOf(gate) < app.indexOf('game.Step(cmd);') && app.indexOf('game.Step(cmd);') < app.indexOf(complete));
fs.mkdirSync(output, { recursive: true });
const core = path.join(root, 'native/Unity/Assets/QUB3/Core/*.cs').replaceAll('&', '&amp;');
fs.writeFileSync(
  path.join(output, 'HostClockExtract.csproj'),
  `<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
<ItemGroup><Compile Include="Program.cs" /><Compile Include="${core}" /><PackageReference Include="Newtonsoft.Json" Version="13.0.3" /></ItemGroup>
</Project>\n`,
);
fs.writeFileSync(
  path.join(output, 'Program.cs'),
  `using System;
using Qub3.Native.ProposedTargetAdapter;
static class Time { public static float unscaledDeltaTime; }
sealed class GateGame { public bool CombatFireSupported=true; }
sealed class Recorder {
 public int Captures, Suspends, Completes; public double LastLockSeconds;
 public void CaptureAfterPump(long frame, double sameClock) { Captures++; }
 public void Suspend() { Suspends++; }
 public void CompleteAfterSteps(long frame, double lockSeconds) { Completes++;LastLockSeconds=lockSeconds; }
}
sealed class Host {
 public readonly GateGame game=new GateGame();
 public readonly Recorder targetAdapter=new Recorder();
 public bool nativeTargetingRequested=true; public long targetFrameNumber;
 public double remoteFrameSeconds=4;
 public void Frame(float raw, bool enabled=true) {
  Time.unscaledDeltaTime=raw;
  // Exact source block between host enabled gate and untouched flight poll:
  ${gate}
  // Exact source post-Step call:
  ${complete}
 }
}
static class Program {
 static int checks;
 static void Need(bool yes,string label) { checks++;if(!yes)throw new Exception(label); }
 static void Case(float raw,double expected) {
  var host=new Host();host.Frame(raw);
  Need(host.targetAdapter.Captures==1 && host.targetAdapter.Completes==1
   && host.targetAdapter.Suspends==0,"valid frame captured and completed once");
  Need(Math.Abs(host.targetAdapter.LastLockSeconds-expected)<1e-7,"source lock seconds for "+raw);
 }
 static void Invalid(float raw) {
  var host=new Host();host.Frame(raw);
  Need(host.targetAdapter.Captures==0 && host.targetAdapter.Completes==0
   && host.targetAdapter.Suspends==1,"invalid raw frame suspends before any lock/target step");
 }
 static void Main() {
  Case(.08f,.05);Case(0f,.016);Case(.008f,.008);Case(.3f,.05);
  Invalid(-.001f);Invalid(float.NaN);Invalid(float.PositiveInfinity);
  var overlay=new Host();overlay.Frame(.08f,false);
  Need(overlay.targetAdapter.Captures==0 && overlay.targetAdapter.Completes==0
   && overlay.targetAdapter.Suspends==1,"overlay cannot advance lock");
  var noFeature=new Host();noFeature.game.CombatFireSupported=false;noFeature.Frame(.08f);
  Need(noFeature.targetAdapter.Captures==0 && noFeature.targetAdapter.Completes==0
   && noFeature.targetAdapter.Suspends==1,"missing combat capability cannot advance lock");
  Console.WriteLine("PASS extracted NativeApp host clock: "+checks+" actual-source gate assertions, .08/zero/invalid/overlay/capability; no Unity Editor/player");
 }
}
`,
);
console.log('Extracted current NativeApp clock gate and post-Step completion into owned scratch project:', output);
