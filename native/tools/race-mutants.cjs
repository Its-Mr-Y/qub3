#!/usr/bin/env node
'use strict';
// Build each isolated wrong C# variant with the same actual all-Core checker.
const fs = require('node:fs'),
  path = require('node:path'),
  { spawnSync } = require('node:child_process'),
  assert = require('node:assert/strict');
const repo = path.resolve(__dirname, '../..'),
  out = path.resolve(process.argv[2]),
  dotnet = process.env.DOTNET;
if (!dotnet || !out.startsWith('/mnt/c/') || out.startsWith(repo))
  throw Error('Explicit external output and DOTNET are required');
fs.mkdirSync(out, { recursive: true });
const core = path.join(repo, 'native/Unity/Assets/QUB3/Core'),
  checks = path.join(repo, 'native/tests/RaceChecks.cs');
const oracle = path.join(path.dirname(out), 'source-oracle.json'),
  recorded = path.join(repo, 'native/fixtures/recorded-session.json');
const cases = [
  ['premature-finish', 'SourceRace.cs', 'Next != 0', 'Next == 0'],
  ['truncated-milliseconds', 'SourceRace.cs', 'seconds.Value * 1000 + .5', 'seconds.Value * 1000'],
  [
    'skip-spawn-scope',
    'Game.cs',
    '&& WireInteger(m["sp"]) == Predictor.Spawn)\n                    {',
    '&& WireInteger(m["sp"]) != Predictor.Spawn)\n                    {',
  ],
  ['skip-sector-scope', 'Game.cs', '(string)m["sector"] == Sector', '(string)m["sector"] != Sector'],
];
for (const [name, file, oldText, newText] of cases) {
  const dir = path.join(out, name);
  fs.mkdirSync(dir, { recursive: true });
  const original = fs.readFileSync(path.join(core, file), 'utf8');
  assert.equal(original.split(oldText).length, 2, 'mutation anchor unique: ' + name);
  fs.writeFileSync(path.join(dir, file), original.replace(oldText, newText));
  const escaped = s => s.replace(/&/g, '&amp;').replace(/"/g, '&quot;');
  const project = `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${escaped(core)}/*.cs" Exclude="${escaped(path.join(core, file))}"/><Compile Include="${escaped(path.join(dir, file))}"/><Compile Include="${escaped(checks)}"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`;
  const projectPath = path.join(dir, 'RaceVariant.csproj');
  fs.writeFileSync(projectPath, project);
  const built = spawnSync(dotnet, ['build', projectPath, '-v:q'], { encoding: 'utf8', timeout: 60000 });
  fs.writeFileSync(path.join(dir, 'build.log'), built.stdout + built.stderr);
  if (built.status !== 0)
    throw Error('Variant did not compile semantically: ' + name + '\n' + (built.stdout + built.stderr).slice(-500));
  const run = spawnSync(dotnet, ['run', '--no-build', '--project', projectPath, '--', oracle, recorded], {
    encoding: 'utf8',
    timeout: 60000,
  });
  fs.writeFileSync(path.join(dir, 'test.log'), run.stdout + run.stderr);
  if (run.status === 0 || !(run.stderr + run.stdout).includes('Exception:'))
    throw Error('Wrong variant was not caught: ' + name);
  console.log('PASS semantic negative ' + name + ': compiled, rejected by actual all-Core checks');
}
