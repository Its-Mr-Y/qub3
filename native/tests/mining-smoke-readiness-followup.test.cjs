// Compile the actual installed observer's bounded helper in disposable scratch for
// explicit semantic-mutation controls. This is NOT a Unity player/load test.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const smoke = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeMiningSmoke.cs'), 'utf8');
const core = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/MiningSmokeAdmission.cs'), 'utf8');
function contract(source) {
  assert.match(source, /const double Limit = 475, GateLimit = 205;/);
  assert.match(
    source,
    /static double ReadinessLimit\(Phase current\) => current == Phase.Hub \? 70\s*: current == Phase.Gate \? GateLimit : 35;/,
  );
  assert.match(source, /Require\(Now - started < Limit, "overall-475s-timeout"\)/);
  assert.match(source, /Require\(Now - entered < ReadinessLimit\(phase\), "match-world-or-flight-not-ready"\)/);
  assert.match(source, /Require\(Now - entered < GateLimit, "ordinary-haven-gate-timeout"\)/);
  assert.match(source, /!app\.FlightControlsReady \|\| !g\.World\.Ready \|\| app\.IsOverlayOpen\)/);
  assert.match(source, /MiningSmokeAdmission\.TryTake\(g, out _\)/);
  assert.match(core, /g\.Session\.RequestedMinor != 7[\s\S]*?!g\.MiningInputAllowed/);
  for (const field of [
    'flightControlsReady',
    'visualReady',
    'geometryCompleted',
    'geometryTotal',
    'loadingPhase',
    'loadingReady',
  ])
    assert.ok(source.includes(`facts["${field}"]`), `${field} missing from lastScopeFacts`);
  assert.match(source, /latestScopeFacts = ObservedScopeFacts\(app\?\.CurrentGame\)/);
}
test('Gate flight and initial geometry share bounded 205s, other phases keep 70/35/475', () => {
  contract(smoke);
  const helper = smoke.match(
    /        const double Limit = 475, GateLimit = 205;\s+static double ReadinessLimit\(Phase current\) =>[^;]+;/,
  )?.[0];
  assert.ok(helper, 'extract exact current source helper, not a copied implementation');
  const original = smoke.match(/enum Phase \{ ([^}]+) \}/)?.[1];
  assert.ok(original, 'compile actual current phase labels');
  function run(source, label) {
    const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-mining-readiness-'));
    try {
      const text = source.match(
        /        const double Limit = 475, GateLimit = \d+;\s+static double ReadinessLimit\(Phase current\) =>[^;]+;/,
      )?.[0];
      assert.ok(text, `${label}: exact extracted method expected`);
      fs.writeFileSync(
        path.join(dir, 'Readiness.csproj'),
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable></PropertyGroup></Project>',
      );
      fs.writeFileSync(
        path.join(dir, 'Program.cs'),
        `using System; class Program { enum Phase { ${original} } ${text}
        static int Main() {
          if (ReadinessLimit(Phase.Hub) != 70 || ReadinessLimit(Phase.Gate) != 205
              || ReadinessLimit(Phase.Select) != 35 || ReadinessLimit(Phase.Hold) != 35
              || !(42 < ReadinessLimit(Phase.Gate)) || !(175 < ReadinessLimit(Phase.Gate))
              || 205 < ReadinessLimit(Phase.Gate) || Limit != 475)
            throw new Exception("bounded-readiness-semantic-mismatch");
          Console.WriteLine("PASS compiled current C#9 helper 70/205/35 and 475 overall"); return 0;
        }
      }`,
      );
      return spawnSync(
        process.env.DOTNET || 'dotnet',
        ['run', '--project', path.join(dir, 'Readiness.csproj'), '-c', 'Release'],
        { cwd: dir, encoding: 'utf8', timeout: 60000 },
      );
    } finally {
      fs.rmSync(dir, { recursive: true, force: true });
    }
  }
  const current = run(smoke, 'current');
  assert.equal(current.status, 0, current.stderr + current.stdout);
  assert.match(current.stdout, /PASS compiled current C#9 helper/);
  const shortGate = run(
    smoke.replace('current == Phase.Gate ? GateLimit : 35', 'current == Phase.Gate ? 35 : 35'),
    'short gate',
  );
  assert.notEqual(shortGate.status, 0, 'compiled wrong gate readiness must fail semantic assertion');
  assert.match(shortGate.stderr, /bounded-readiness-semantic-mismatch/);
  const unlimited = run(smoke.replace('GateLimit = 205', 'GateLimit = 475'), 'overlong gate');
  assert.notEqual(unlimited.status, 0, 'compiled overlong gate readiness must fail semantic assertion');
  assert.match(unlimited.stderr, /bounded-readiness-semantic-mismatch/);
});
test('source wrong variants cannot override readiness or weaken permission gates', () => {
  assert.throws(
    () => contract(smoke.replace('ReadinessLimit(phase),', '(phase == Phase.Hub ? 70 : 35),')),
    /ReadinessLimit/,
  );
  assert.throws(() => contract(smoke.replace('GateLimit = 205', 'GateLimit = 475')), /GateLimit/);
  assert.throws(
    () => contract(smoke.replace('!app.FlightControlsReady || !g.World.Ready', '!g.World.Ready')),
    /FlightControlsReady/,
  );
  assert.throws(() => contract(smoke.replace('facts["loadingPhase"]', 'facts["rawProfile"]')), /loadingPhase/);
});
