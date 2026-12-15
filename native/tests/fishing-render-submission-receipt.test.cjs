const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const cp = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const view = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFishingView.cs'), 'utf8');
const smoke = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFishingSmoke.cs'), 'utf8');
const receipt = fs.readFileSync(
  path.join(root, 'native/Unity/Assets/QUB3/Core/FishingDrawSubmissionReceipt.cs'),
  'utf8',
);
const browser = fs.readFileSync(path.join(root, 'public/_partA.js'), 'utf8');
const project = path.join(root, 'native/tests/FishingDrawSubmissionChecks.csproj');
const dotnet = process.env.DOTNET || 'dotnet';
function contract(v, s) {
  assert.match(
    browser,
    /f\.group\.visible = !!route && !s\.hid;[\s\S]*?if \(!route\) continue;[\s\S]*?const visible = !s\.hid,\s*near = cam\.position\.distanceTo\(pos\) < 500;\s*f\.group\.visible = visible;\s*f\.links\.visible = near;\s*f\.line\.visible = !near;/,
  );
  assert.match(
    v,
    /ReferenceEquals\(owner, game\)[\s\S]*?ReferenceEquals\(world, game\.World\)[\s\S]*?generation != game\.Generation[\s\S]*?mid != game\.MatchMid \|\| epoch != game\.WorldEpoch \|\| spawn != game\.Predictor\.Spawn/,
  );
  assert.match(
    v,
    /!game\.LocalAlive[\s\S]*?actor\.Hidden[\s\S]*?visual\.Group\.activeInHierarchy[\s\S]*?ReferenceEquals\(visual\.Line\.Owner, actor\)[\s\S]*?ReferenceEquals\(game\.Fishing\.LocalLine\(game\.You\), visual\.Line\)/,
  );
  assert.match(v, /visual\.Receipt\.Read\(frame, actor, visual\.Line\)/);
  assert.match(
    v,
    /DrawRoute\(visual, line\.Rope, view\);\s*#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR\s*visual\.Receipt\.AfterFarRendererUpdate\(Time\.frameCount,[\s\S]*?visual\.Group\.activeInHierarchy && visual\.RouteRenderer\.enabled && line\.Rope\.LineVisible,[\s\S]*?visual\.Route\.vertexCount\)/,
  );
  assert.match(
    v,
    /Graphics\.DrawMeshInstanced\(chain, 0, chainMaterial, matrices, line\.Rope\.LinkCount,[\s\S]*?view\.FlightCamera\);\s*#if DEVELOPMENT_BUILD \|\| UNITY_EDITOR\s*visual\.Receipt\.AfterNearSubmission\(Time\.frameCount, line\.Rope\.LinkCount\)/,
  );
  assert.match(s, /g\.Predictor\.LastAck < castSequence \|\| !draw\.HasCurrentSubmission/);
  assert.match(s, /Require\(g\.Fishing\.LocalLine\(g\.You\) != null, "line-lost-before-reel-input"\)/);
  assert.match(s, /retiredDraw\.NearSubmittedLinks == 0 && retiredDraw\.FarEnabledVertices == 0/);
  assert.match(
    s,
    /\["ownNearSubmittedLinks"\][\s\S]*?\["ownFarEnabledVertices"\][\s\S]*?\["ownDrawSubmissionCurrent"\]/,
  );
  assert.doesNotMatch(s, /OwnRouteRendererEnabledForSmoke|route-renderer-enabled/);
}
test('original near chain vs far line and dev observer current accepted draw contract', () => {
  contract(view, smoke);
  assert.throws(
    () =>
      contract(view.replace('visual.Receipt.AfterNearSubmission(Time.frameCount, line.Rope.LinkCount);', ''), smoke),
    /AfterNearSubmission/,
  );
  // A predicted near count immediately BEFORE Unity's draw returns is not a submission receipt.
  const afterDraw = `Graphics.DrawMeshInstanced(chain, 0, chainMaterial, matrices, line.Rope.LinkCount,
                        null, ShadowCastingMode.Off, false, 0, view.FlightCamera);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    visual.Receipt.AfterNearSubmission(Time.frameCount, line.Rope.LinkCount);
#endif`;
  const beforeDraw = `#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    visual.Receipt.AfterNearSubmission(Time.frameCount, line.Rope.LinkCount);
#endif
                    Graphics.DrawMeshInstanced(chain, 0, chainMaterial, matrices, line.Rope.LinkCount,
                        null, ShadowCastingMode.Off, false, 0, view.FlightCamera);`;
  assert.ok(view.includes(afterDraw), 'actual Unity after-call placement');
  assert.throws(() => contract(view.replace(afterDraw, beforeDraw), smoke), /AfterNearSubmission/);
  assert.throws(() => contract(view.replace('visual.Route.vertexCount);', '1);'), smoke), /vertexCount/);
  assert.throws(() => contract(view.replace('|| actor.Hidden', ''), smoke), /actor/);
  assert.throws(
    () => contract(view.replace('ReferenceEquals(game.Fishing.LocalLine(game.You), visual.Line)', 'true'), smoke),
    /LocalLine/,
  );
  assert.throws(
    () => contract(view, smoke.replace('!draw.HasCurrentSubmission', '!draw.FarEnabledVertices')),
    /HasCurrentSubmission/,
  );
  assert.throws(
    () =>
      contract(
        view,
        smoke.replace(
          'retiredDraw.NearSubmittedLinks == 0 && retiredDraw.FarEnabledVertices == 0',
          'retiredDraw.FarEnabledVertices == 0',
        ),
      ),
    /NearSubmittedLinks/,
  );
});
test(
  'actual dev receipt compiles and rejects zero links, disabled far, stale frame and wrong identities; compiled mutants fail',
  { timeout: 120000 },
  () => {
    const env = { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: '1' };
    const baseline = cp.spawnSync(dotnet, ['run', '--project', project, '-v', 'quiet'], { encoding: 'utf8', env });
    assert.equal(baseline.status, 0, baseline.stdout + baseline.stderr);
    assert.match(baseline.stdout, /PASS 14 actual compiled helper checks/);
    const variants = [
      ['lost-positive-near-links', 'submittedLinks > 0', 'submittedLinks < 0'],
      ['one-vertex', 'drawCount >= 2', 'drawCount >= 1'],
      ['stale-frame', 'frame != Frame', 'frame < Frame'],
      ['wrong-actor', '!object.ReferenceEquals(actor, currentActor)', 'false'],
      ['wrong-line', '!object.ReferenceEquals(line, currentLine)', 'false'],
    ];
    const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-fishing-draw-mutants-'));
    try {
      const program = path.join(root, 'native/tests/FishingDrawSubmissionChecks.cs');
      fs.writeFileSync(
        path.join(tmp, 'probe.csproj'),
        `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems><DefineConstants>DEVELOPMENT_BUILD</DefineConstants></PropertyGroup><ItemGroup><Compile Include="receipt.cs"/><Compile Include="${program}"/></ItemGroup></Project>`,
      );
      for (const [label, before, after] of variants) {
        assert.ok(receipt.includes(before), label + ' mutation target');
        fs.writeFileSync(path.join(tmp, 'receipt.cs'), receipt.replace(before, after));
        const result = cp.spawnSync(dotnet, ['run', '--project', path.join(tmp, 'probe.csproj'), '-v', 'quiet'], {
          encoding: 'utf8',
          env,
        });
        assert.notEqual(result.status, 0, label + ' mutant incorrectly passed: ' + result.stdout + result.stderr);
        assert.match(
          result.stdout + result.stderr,
          /InvalidOperationException/,
          label + ' must compile and fail semantic check',
        );
      }
    } finally {
      fs.rmSync(tmp, { recursive: true, force: true });
    }
  },
);
