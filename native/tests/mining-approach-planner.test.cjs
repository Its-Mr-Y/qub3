// Compile the ACTUAL dev-only Core planner against original JS-generated Haven.
// Each semantic wrong variant compiles and must fail the same source/Core checks.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const source = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/NativeMiningApproachPlanner.cs'), 'utf8');
const observer = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeMiningSmoke.cs'), 'utf8');
const S = require(path.join(root, 'shared.js'))(require('three'));
const dotnet = process.env.DOTNET || 'dotnet';
function replaceOnce(source, oldText, newText) {
  assert.ok(source.includes(oldText), `source change invalidated semantic variant: ${oldText}`);
  return source.replace(oldText, newText);
}
test('source 424242 Haven actual Core selection and compiled semantic wrong variants', { timeout: 150000 }, () => {
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-mining-planner-'));
  try {
    const rocks = S.genField(S.SECTORS.haven.seed, S.SECTORS.haven);
    assert.equal(rocks.length, 100);
    const fixture = path.join(tmp, 'haven.json');
    fs.writeFileSync(
      fixture,
      JSON.stringify({
        start: S.sectorSpot('haven', 'hub').p,
        rocks: rocks.map(a => ({ id: a.id, p: a.c.toArray(), r: a.r, tint: a.tint, vox: Array.from(a.vox) })),
      }),
    );
    const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
    const files = fs
      .readdirSync(core)
      .filter(p => p.endsWith('.cs') && p !== 'NativeMiningApproachPlanner.cs')
      .map(p => `<Compile Include="${path.join(core, p)}"/>`)
      .join('');
    fs.writeFileSync(
      path.join(tmp, 'Checks.csproj'),
      `<Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>
      <LangVersion>9.0</LangVersion><Nullable>disable</Nullable><DefineConstants>DEVELOPMENT_BUILD</DefineConstants>
      <EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>
      <ItemGroup>${files}<Compile Include="Planner.cs"/><Compile Include="${path.join(root, 'native/tests/MiningApproachPlannerChecks.cs')}"/>
      <PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
    );
    function run(text) {
      fs.writeFileSync(path.join(tmp, 'Planner.cs'), text);
      return spawnSync(dotnet, ['run', '--project', path.join(tmp, 'Checks.csproj'), '-c', 'Release', '--', fixture], {
        cwd: tmp,
        encoding: 'utf8',
        timeout: 25000,
      });
    }
    const good = run(source);
    assert.equal(good.status, 0, good.stdout + good.stderr);
    assert.match(good.stdout, /PASS actual Core\/source Haven planner 241 assertions/);
    const wrong = [
      ['radius LOD', replaceOnce(source, 'LiveRadius(b.Field) : b.Radius', 'b.Radius : b.Radius')],
      [
        'source ordinal',
        replaceOnce(source, 'ray.Hit.SourceOrdinal != vi || ray.Hit.Ore != 0', 'false || ray.Hit.Ore != 0'),
      ],
      [
        'source-revision advance',
        replaceOnce(
          source,
          'if (!Current(w, origin, radius)) return Progress.Stale;',
          'if (false) return Progress.Stale;',
        ),
      ],
      [
        'authoritative edit witness',
        replaceOnce(source, '!ReferenceEquals(editWitness, w.Edits.ChangeWitness)', 'false'),
      ],
      ['movement lease', replaceOnce(source, '(start - origin).Length > 1', 'false')],
      [
        'fake clear',
        source
          .replaceAll('!PathClear(start, proposed, body)', 'false')
          .replaceAll('!PathClear(origin, proposed, body)', 'false'),
      ],
    ];
    for (const [label, mutation] of wrong) {
      assert.notEqual(mutation, source, label);
      const result = run(mutation);
      assert.equal(result.signal, null, label + ': compiler timed out');
      assert.notEqual(result.status, 0, label + ': semantic wrong variant unexpectedly passed');
      assert.match(
        result.stdout + result.stderr,
        /Unhandled exception|System.Exception/,
        label + ': must compile, then fail semantic checks',
      );
    }
    assert.match(
      observer,
      /phase == Phase.Select[\s\S]*?PlanningLease\(g\) && \(approachPlan == null \|\| approachPlan.Current/,
    );
    assert.match(
      observer,
      /g.Station.Revision == planningProfileRevision[\s\S]*?g.Fitted.AcceptedFitRevision == planningFitRevision && !app.IsOverlayOpen/,
    );
    assert.match(observer, /ReferenceEquals\(g.World, planningWorld\)[\s\S]*?g.Generation == generation/);
    assert.match(observer, /g.Predictor.Spawn == spawn && g.You == ship && g.PilotId == pilot/);
    assert.match(observer, /MiningSmokeAdmission.TryTake\(g, out _\)/);
    assert.match(observer, /progress == NativeMiningApproachPlanner.Progress.Searching\) return/);
    assert.match(observer, /g.Predictor.State.Velocity.Length > \.2/);
    assert.match(observer, /const double Limit = 475/);
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});
