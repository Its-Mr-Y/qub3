'use strict';
// Compile the ACTUAL installed observer enum, Capture/To/Need, and complete
// Practice switch cases with dependency doubles. No Unity/player/network.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const source = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeSocialMatchSmoke.cs'), 'utf8');
const baseline = spawnSync(
  'git',
  ['show', '0f38ccbd2d3d29b8c28188fe8f16c878ab543297:native/Unity/Assets/QUB3/Runtime/NativeSocialMatchSmoke.cs'],
  { cwd: root, encoding: 'utf8' },
);
assert.equal(baseline.status, 0, baseline.stderr);
const dotnet = process.env.DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet';
function extract(src) {
  const take = (a, b) => {
    const i = src.indexOf(a),
      j = src.indexOf(b, i + a.length);
    assert(i >= 0 && j > i, 'extract production observer ' + a);
    return src.slice(i, j).trim();
  };
  return {
    phases: take('        enum Phase {', '\n        const double TotalLimit') + ';',
    need: take('        static void Need(bool condition, string code)', '\n\n        [RuntimeInitializeOnLoadMethod'),
    to: take('        void To(Phase next)', '\n        void Capture(string label)'),
    capture: take('        void Capture(string label)', '\n        // Pure exact-scope predicate:'),
    cases: take('                    case Phase.Practice:', '                    case Phase.Arena:'),
  };
}
const current = extract(source),
  old = extract(baseline.stdout);
const sourceGate = /Need\(Time\.frameCount > frameCaptured, "captures-must-use-distinct-frames"\)/;
assert.match(current.capture, sourceGate, 'strict guard retained');
assert.match(
  current.cases,
  /Capture\("hub-match-panel-request"\);[\s\S]*To\(Phase\.PracticeCapture\);[\s\S]*case Phase\.PracticeCapture:/,
);
const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-social-distinct-captures-'));
function build(variant, mode) {
  const { phases, need, to, capture, cases } = variant;
  fs.writeFileSync(
    path.join(dir, 'Program.cs'),
    `using System; using System.IO; using System.Reflection; using Newtonsoft.Json.Linq;
static class Time { public static int frameCount; }
static class ScreenCapture { public static void CaptureScreenshot(string path) {} }
sealed class Game { public bool Ready=true; public int MatchMid=1, You=2; public string Sector="hub"; public Predictor Predictor=new Predictor(); }
sealed class Predictor { public int Spawn=3; }
sealed class NativeMatchPanel { public int Requested; public bool Allowed=true;
    public bool ActivatePracticeForSmoke(Game g) { Requested++; return Allowed; } }
sealed class NativeApp { public bool MenuOpenForSocial=true; public Game CurrentGame=new Game();
    NativeMatchPanel matchPanel=new NativeMatchPanel(); public NativeMatchPanel Panel => matchPanel; }
sealed class Observer {
  ${phases}
  enum Key { None, Escape }
  ${need}
  public readonly NativeApp app=new NativeApp();
  public readonly JArray checks=new JArray(), captures=new JArray();
  public int frameCaptured=-1, hubMid=1, hubSpawn=3, ownShip=2;
  public string dir="/tmp"; public bool scrollRequested=true, practiceSent;
  double entered; public double Now=0.9; Phase phase=Phase.Practice;
  public string PhaseName => phase.ToString();
  bool Neutral() => true; bool Hub(Game g) => g.Ready;
  void Queue(Key key=Key.None, float scroll=0, bool socialShoulder=false) {}
  ${to}
  ${capture}
  public void Tick() { Game g=app.CurrentGame; double age=Now-entered;
    switch(phase) { ${cases} default:break; }
  }
}
static class Program {
  static void Check(bool ok,string name) { if(!ok) throw new Exception(name); }
  static void Main() { var o=new Observer(); var g=o.app.CurrentGame; Time.frameCount=133;
    if("${mode}"=="baseline") {
      try { o.Tick(); throw new Exception("baseline-missed-same-frame-refusal"); }
      catch(InvalidOperationException ex) { Check(ex.Message=="captures-must-use-distinct-frames","wrong-baseline-refusal"); }
      Check(o.captures.Count==1 && o.app.Panel.Requested==1,"baseline-must-request-twice-same-frame");
      Console.WriteLine("BASELINE genuine-cases REFUSED same-frame second screenshot"); return;
    }
    o.Tick(); Check(o.PhaseName=="PracticeCapture" && o.captures.Count==1 && o.app.Panel.Requested==0,
      "first-frame-hub-capture-must-precede-request");
    o.Tick(); Check(o.captures.Count==1 && o.app.Panel.Requested==0,
      "same-frame-reentry-must-not-activate-or-capture");
    Time.frameCount=134; o.Now=0.92;
    o.Tick(); Check(o.PhaseName=="Arena" && o.app.Panel.Requested==1 && o.practiceSent
      && o.captures.Count==2 && (int)o.captures[0]["frame"]==133 && (int)o.captures[1]["frame"]==134
      && (string)o.captures[0]["file"]=="native-social-match-hub-match-panel-request.png"
      && (string)o.captures[1]["file"]=="native-social-match-practice-ui-request.png",
      "distinct-frames-and-both-original-capture-labels");
    Check(o.checks.ToString().Contains("practice-ui-semantic-fallback-no-navigation"),
      "semantic-fallback-evidence-retained");
    // Re-enter phase on a new observer and change admission before the request.
    var stale=new Observer(); Time.frameCount=233; stale.Tick(); stale.app.CurrentGame.Ready=false;
    Time.frameCount=234;
    try { stale.Tick(); throw new Exception("stale-scope-accepted-request"); }
    catch(InvalidOperationException ex) { Check(ex.Message=="hub-menu-not-original-scope-or-input-leak", "wrong-stale-scope-refusal"); }
    Check(stale.app.Panel.Requested==0 && stale.captures.Count==1,
      "stale-current-Hub-must-not-request-or-capture");
    Console.WriteLine("PASS genuine phase+capture distinct frames, scope revalidation, strict guard");
  }
}`,
  );
  return spawnSync(dotnet, ['run', '--project', path.join(dir, 'Check.csproj'), '-c', 'Release', '--no-restore'], {
    encoding: 'utf8',
    timeout: 40000,
  });
}
try {
  fs.writeFileSync(
    path.join(dir, 'Check.csproj'),
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable></PropertyGroup><ItemGroup><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>',
  );
  const restore = spawnSync(
    dotnet,
    ['restore', path.join(dir, 'Check.csproj'), '--ignore-failed-sources', '-p:NuGetAudit=false'],
    { encoding: 'utf8', timeout: 40000 },
  );
  assert.equal(restore.status, 0, restore.stdout + restore.stderr);
  test('baseline 0f38 actual C# observer refuses two screenshots in frame133', () => {
    const run = build(old, 'baseline');
    assert.equal(run.status, 0, run.stdout + run.stderr);
    assert.match(run.stdout, /BASELINE genuine-cases REFUSED same-frame second screenshot/);
  });
  test('actual patched observer defers semantic fallback and captures to frame134', () => {
    const run = build(current, 'fixed');
    assert.equal(run.status, 0, run.stdout + run.stderr);
    assert.match(run.stdout, /PASS genuine phase\+capture distinct frames/);
  });
  test('negative controls reject omitted frame wait, omitted first capture and stale scope bypass', () => {
    for (const [name, mutate] of [
      [
        'no frame wait',
        v => ({ ...v, cases: v.cases.replace('if (Time.frameCount <= frameCaptured) break;', '/* no frame wait */') }),
      ],
      [
        'no Hub screenshot',
        v => ({ ...v, cases: v.cases.replace('Capture("hub-match-panel-request");', '/* no screenshot */') }),
      ],
      [
        'no scope revalidation',
        v => ({
          ...v,
          cases: v.cases.replace(
            'case Phase.PracticeCapture:\n                        Need(app.MenuOpenForSocial && Neutral() && Hub(g)',
            'case Phase.PracticeCapture:\n                        Need(app.MenuOpenForSocial && Neutral() && true',
          ),
        }),
      ],
    ]) {
      const changed = mutate(current);
      assert.notEqual(changed.cases, current.cases, name + ' mutation seam');
      const run = build(changed, 'fixed');
      assert.notEqual(run.status, 0, name + ' unexpectedly accepted');
      assert.match(
        run.stderr,
        /captures-must-use-distinct-frames|same-frame-reentry-must-not-activate-or-capture|first-frame-hub-capture-must-precede-request|stale-current-Hub-must-not-request-or-capture|wrong-stale-scope-refusal|stale-scope-accepted-request/,
        name,
      );
    }
    assert.match(current.capture, sourceGate, 'capture guard remains strict');
  });
} finally {
  process.on('exit', () => fs.rmSync(dir, { recursive: true, force: true }));
}
