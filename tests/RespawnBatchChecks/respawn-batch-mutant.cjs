'use strict';
// Compile the genuine Core with exactly one wrong production Game.cs line and
// prove the actual Game/Session regression rejects the old-spawn wire leak.
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const { test } = require('node:test');
const root = path.resolve(__dirname, '../..');
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const limiter = process.env.QUB3_COMPILER_LIMITER;
const fixture = process.env.QUB3_STRICT_WORLDS;
const dotnet = process.env.DOTNET || 'dotnet';
test('compiled Game mutant leaks old-spawn odd command into a new wire batch', { timeout: 150000 }, () => {
  assert.ok(limiter && fs.existsSync(limiter), 'lead four-slot compiler limiter required');
  assert.ok(fixture && fs.existsSync(fixture), 'current original-exporter strict world fixture required');
  const src = fs.readFileSync(path.join(core, 'Game.cs'), 'utf8');
  const anchor =
    'if (previousSkillSpawn != Predictor.Spawn)\n                        {\n                            batch.Clear();';
  assert.equal(src.split(anchor).length, 2, 'unique accepted new-spawn batch retirement anchor');
  const bad = src.replace(
    anchor,
    'if (previousSkillSpawn != Predictor.Spawn)\n                        {\n                            // MUTANT: allow old-spawn odd command to escape',
  );
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-spawn-batch-mutant-'));
  try {
    fs.writeFileSync(path.join(dir, 'Game.cs'), bad);
    fs.writeFileSync(
      path.join(dir, 'Mutant.csproj'),
      `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable><UseSharedCompilation>false</UseSharedCompilation><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${core}/*.cs" Exclude="${core}/Game.cs"/><Compile Include="Game.cs"/><Compile Include="${path.join(root, 'tests/RespawnBatchChecks/Program.cs')}"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
    );
    const env = { ...process.env, DOTNET_PROCESSOR_COUNT: '1' };
    const build = spawnSync(
      'python3',
      [
        limiter,
        dotnet,
        'build',
        path.join(dir, 'Mutant.csproj'),
        '-c',
        'Release',
        '-m:1',
        '-p:UseSharedCompilation=false',
      ],
      { encoding: 'utf8', timeout: 85000, env },
    );
    assert.equal(build.status, 0, 'mutant must compile genuine Core: ' + build.stdout + build.stderr);
    const exe = path.join(dir, 'bin/Release/net8.0/Mutant.dll');
    const result = spawnSync('python3', [limiter, dotnet, exe, root, fixture], {
      encoding: 'utf8',
      timeout: 50000,
      env,
    });
    const log = result.stdout + result.stderr;
    assert.equal(result.signal, null, 'mutant timed out');
    assert.notEqual(result.status, 0, 'wrong Game implementation unexpectedly passed');
    assert.match(
      log,
      /SpawnBatch: new spawn first command stays odd, old command did not fill batch/,
      'must fail precise wire-scope policy, not an unrelated fixture exception',
    );
    console.log('DETECTED old-odd-command mutant: ' + log.match(/SpawnBatch: [^\r\n]*/)[0]);
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
});
