const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { execFileSync, spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const view = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFishingView.cs'), 'utf8');
const bridge = fs.readFileSync(path.join(core, 'ProposedFishingWorldRockBridge.cs'), 'utf8');
const oldBridge = execFileSync(
  'git',
  [
    '-C',
    root,
    'show',
    '3b921ac20ef92ac85190fb691b44d06e65c0e41c:native/Unity/Assets/QUB3/Core/ProposedFishingWorldRockBridge.cs',
  ],
  { encoding: 'utf8' },
);
const dotnet = process.env.DOTNET || 'dotnet';
function variant(source, original, changed) {
  assert.equal(source.split(original).length, 2, 'nonunique or missing source anchor: ' + original);
  return source.replace(original, changed);
}
function hookContract(source) {
  const draw = source.slice(source.indexOf('public void Draw(Game game,'));
  assert.match(draw, /!game.Fishing.HasLines\) \{ Clear\(\); return; \}/);
  assert.match(draw, /bool resourcesReady = chain;/);
  assert.match(draw, /if \(!sceneCache.TryFrame\(game, frameSeconds,/);
  assert.match(draw, /if \(!resourcesReady\) EnsureResources\(\);/);
  assert.match(
    draw,
    /bool firstLine = true;[\s\S]*?\(!firstLine \|\| !resourcesReady\)[\s\S]*?!capture.TryGetRocks\(out rocks, out _\)/,
  );
  assert.match(draw, /firstLine = false;[\s\S]*?KnownRopePresentation.Prepare/);
  assert.match(draw, /Receipt.AfterFarRendererUpdate\(Time.frameCount/);
  assert.match(draw, /Graphics.DrawMeshInstanced\([\s\S]*?Receipt.AfterNearSubmission\(Time.frameCount/);
  assert.match(draw, /foreach \(var line in game.Fishing.Lines\)/);
}
function instrument(text) {
  return variant(
    variant(
      text,
      'public sealed class FishingWorldRockCapture\n    {',
      'public sealed class FishingWorldRockCapture\n    {\n        public static long FullScans;',
    ),
    'bool CheckEntries(bool initialize, out WorldRockFailure failure)\n        {',
    'bool CheckEntries(bool initialize, out WorldRockFailure failure)\n        {\n            if (!initialize) FullScans++;',
  );
}
test(
  'source-generated Drift exact parent vs warm fishing full scans and compiled negatives',
  { timeout: 190000 },
  () => {
    const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-fishing-scan-'));
    try {
      const S = require(path.join(root, 'shared.js'))(require('three'));
      const wire = require(path.join(root, 'native-protocol.cjs'));
      const T = require('three');
      const cfg = S.SECTORS.drift;
      const field = S.genField(cfg.seed, cfg);
      const hulks = S.genHulks(cfg.seed, cfg, field);
      const match = {
        id: 77,
        mode: 'drift',
        sector: 'drift',
        bound: cfg.size,
        rocks: [...field, ...hulks],
        clouds: [],
        gates: cfg.gates.map(g => ({ p: new T.Vector3(...g.p), to: g.to })),
      };
      const frames = [...wire.world(S, match, { name: wire.NAME, major: 1, minor: 5, features: ['sector-travel'] })];
      assert.equal(field.length, 110);
      assert.equal(hulks.length, 3);
      assert.equal(frames.length, 855);
      const fixture = path.join(tmp, 'drift.json');
      fs.writeFileSync(
        fixture,
        JSON.stringify({
          source: 'current checked-out original JS generators',
          counts: { fields: 110, bodies: 113 },
          frames,
        }),
      );
      const files = fs
        .readdirSync(core)
        .filter(p => p.endsWith('.cs') && p !== 'ProposedFishingWorldRockBridge.cs')
        .map(p => `<Compile Include="${path.join(core, p)}"/>`)
        .join('');
      function run(label, candidate, baseline = false) {
        const dir = path.join(tmp, label);
        fs.mkdirSync(dir);
        fs.writeFileSync(path.join(dir, 'WorldRocks.cs'), instrument(candidate));
        fs.writeFileSync(
          path.join(dir, 'Checks.csproj'),
          `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
        <OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><Nullable>disable</Nullable>
        <LangVersion>9.0</LangVersion><DefineConstants>FISH_SCAN_COUNTER${baseline ? ';BASELINE' : ''}</DefineConstants>
        <EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup>${files}
        <Compile Include="WorldRocks.cs"/><Compile Include="${path.join(root, 'native/tests/FishingScanChecks.cs')}"/>
        <PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
        );
        return spawnSync(
          dotnet,
          ['run', '--project', path.join(dir, 'Checks.csproj'), '-c', 'Release', '--', fixture],
          { cwd: dir, encoding: 'utf8', timeout: 35000 },
        );
      }
      const parent = run('parent', oldBridge, true);
      assert.equal(parent.status, 0, parent.stdout + parent.stderr);
      assert.match(parent.stdout, /warmDraws=5 fullScans=10/);
      const fixed = run('fixed', bridge);
      assert.equal(fixed.status, 0, fixed.stdout + fixed.stderr);
      assert.match(fixed.stdout, /warmDraws=5 fullScans=5/);
      assert.match(fixed.stdout, /PASS fishing source-Drift full scan assertions=34/);
      hookContract(view);
      assert.throws(() => hookContract(view.replace('bool firstLine = true;', 'bool firstLine = false;')));
      assert.throws(() => hookContract(view.replace('!firstLine || !resourcesReady', 'false || !resourcesReady')));
      assert.throws(() => hookContract(view.replace('if (!resourcesReady) EnsureResources();', '')));
      const wrong = [
        ['fake-occupancy', variant(bridge, 'if (b.Solid.Contains((x,y,z)) == removed)', 'if (false)')],
        ['fake-removals', variant(bridge, 'bool removed=!hulk && f.Removed.Contains(vi);', 'bool removed=false;')],
        [
          'revive-observed-undo',
          variant(bridge, 'if (retired == WorldRockFailure.None) retired = value;', '// disabled retirement'),
        ],
        [
          'callback-after-scan',
          variant(
            bridge,
            'return Published(out failure) && Published(out failure)\n                && CheckEntries(false,out failure) && Published(out failure, false);',
            'return Published(out failure) && CheckEntries(false,out failure) && Published(out failure);',
          ),
        ],
        [
          'stale-direct-metadata',
          variant(bridge, '|| !Same(b.Position,e.Position) || !Same(b.Half,e.Half)', '|| !Same(b.Half,e.Half)'),
        ],
      ];
      for (const [label, candidate] of wrong) {
        const rejected = run(label, candidate);
        assert.equal(rejected.signal, null, label + ': timed out');
        assert.notEqual(rejected.status, 0, label + ': wrong semantics passed');
        assert.match(
          rejected.stdout + rejected.stderr,
          /Unhandled exception|System.Exception/,
          label + ': variant must compile then fail source/Core semantics',
        );
      }
      console.log('exact parent ' + parent.stdout.match(/source-Drift warmDraws=[^\n]*/)[0]);
      console.log('optimized ' + fixed.stdout.match(/source-Drift warmDraws=[^\n]*/)[0]);
    } finally {
      fs.rmSync(tmp, { recursive: true, force: true });
    }
  },
);
