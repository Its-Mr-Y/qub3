'use strict';
// Compile actual Core and run the existing Drift Game/cache oracle under two wrong
// writer-witness implementations. Scratch projects; no golden or production writes.
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const { test } = require('node:test');
const root = path.resolve(__dirname, '../..');
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const dotnet = process.env.DOTNET || 'dotnet';
test('tracked body setters cannot masquerade as accepted world writers', { timeout: 120000 }, () => {
  const drift = process.env.QUB3_SOURCE_DRIFT;
  assert.ok(drift && fs.existsSync(drift), 'current-source Drift fixture required');
  const src = fs.readFileSync(path.join(core, 'NativeFishingSceneCache.cs'), 'utf8');
  const world = fs.readFileSync(path.join(core, 'World.cs'), 'utf8');
  const attempt = 'ChangeWitness = new object();\n            if (m != null';
  assert.equal(world.split(attempt).length, 2, 'unique rejected-read witness anchor');
  const variants = [
    [
      'reintroduce-attempt-as-writer',
      src,
      world.replace(
        attempt,
        'ChangeWitness = new object();\n            WriterWitness = new object();\n            if (m != null',
      ),
    ],
    ['treat-public-setter-as-writer', src.replaceAll('currentWorld.WriterWitness', 'currentWorld.ChangeWitness')],
    [
      'ignore-world-writer',
      src.replace(
        'bool acceptedWriter = !ReferenceEquals(worldWitness, currentWorld.WriterWitness);',
        'bool acceptedWriter = false;',
      ),
    ],
  ];
  const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-writer-mutants-'));
  try {
    for (const [name, candidate, badWorld] of variants) {
      assert.ok(candidate !== src || badWorld !== undefined, name + ': no mutation');
      const dir = path.join(tmp, name);
      fs.mkdirSync(dir);
      fs.writeFileSync(path.join(dir, 'Cache.cs'), candidate);
      if (badWorld !== undefined) fs.writeFileSync(path.join(dir, 'World.cs'), badWorld);
      fs.writeFileSync(
        path.join(dir, 'Test.csproj'),
        `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${core}/*.cs" Exclude="${core}/NativeFishingSceneCache.cs${badWorld === undefined ? '' : `;${core}/World.cs`}"/><Compile Include="Cache.cs"/>${badWorld === undefined ? '' : '<Compile Include="World.cs"/>'}<Compile Include="${path.join(root, 'native/tests/FishingPerformanceChecks.cs')}"/><Compile Include="${path.join(root, 'native/tests/FishingPerformanceChecks/CacheChecks.cs')}"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
      );
      const result = spawnSync(
        dotnet,
        [
          'run',
          '--project',
          path.join(dir, 'Test.csproj'),
          '-c',
          'Release',
          '--',
          drift,
          'core-cache',
          path.join(root, 'native/fixtures/recorded-session.json'),
          path.join(root, 'native/fixtures/recorded-station-current.json'),
        ],
        { encoding: 'utf8', timeout: 45000 },
      );
      const log = result.stdout + result.stderr;
      assert.equal(result.signal, null, name + ': timeout');
      assert.notEqual(result.status, 0, name + ': wrong writer semantics passed');
      assert.match(log, /System.Exception: Cache:/, name + ': must compile then fail semantic test');
      if (badWorld !== undefined)
        assert.match(
          log,
          /Cache: wrong-MID published read grants no accepted-writer permission/,
          'the attempted-read permission assertion must detect the compiled mutant',
        );
      console.log('DETECTED', name, log.match(/Cache: [^\r\n]*/)[0]);
    }
  } finally {
    fs.rmSync(tmp, { recursive: true, force: true });
  }
});
