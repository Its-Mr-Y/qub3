'use strict';
// Two deliberately wrong compiled variants must be rejected by the same
// browser-derived C# fixture. Runs only offline tests in the output directory.
const fs = require('node:fs'),
  path = require('node:path'),
  cp = require('node:child_process');
const repo = path.resolve(__dirname, '../../..'),
  out = process.env.QUB3_TEST_OUTPUT;
if (!out || !process.env.QUB3_COMPILER_LIMITER || !process.env.QUB3_DOTNET)
  throw new Error('Set output, compiler limiter and dotnet env');
const base = fs.readFileSync(path.join(repo, 'native/Unity/Assets/QUB3/Core/OwnGunVisualState.cs'), 'utf8');
const candidates = [
  {
    id: 'wrong-negative-fire-clamp',
    before: 'Math.Max(gun.FireT,-StepSeconds)+rate',
    after: 'Math.Max(gun.FireT,0)+rate',
    expected: 'cd1',
  },
  {
    id: 'wrong-mulberry-seed',
    before: '(slot==1?0x9e3779b9u:0x85ebca6bu)',
    after: '(slot==1?0x9e3779b9u:0x85ebca6cu)',
    expected: 'JS imul/Mulberry32',
  },
];
for (const { id, before, after, expected } of candidates) {
  if (!base.includes(before) || base.split(before).length != 2) throw new Error('mutation anchor is not unique: ' + id);
  const dir = path.join(out, 'mutants', id);
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'OwnGunVisualState.cs'), base.replace(before, after));
  const proj = `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><Nullable>disable</Nullable><LangVersion>latest</LangVersion></PropertyGroup><ItemGroup><Compile Include="${path.join(repo, 'native/Unity/Assets/QUB3/Core/MathD.cs')}"/><Compile Include="${path.join(repo, 'native/Unity/Assets/QUB3/Core/OwnGunSourceCatalog.cs')}"/><Compile Include="${path.join(dir, 'OwnGunVisualState.cs')}"/><Compile Include="${path.join(__dirname, 'Program.cs')}"/></ItemGroup></Project>`;
  fs.writeFileSync(path.join(dir, 'Probe.csproj'), proj);
  const res = cp.spawnSync(
    'python3',
    [
      process.env.QUB3_COMPILER_LIMITER,
      process.env.QUB3_DOTNET,
      'run',
      '--project',
      path.join(dir, 'Probe.csproj'),
      '--configuration',
      'Release',
      '--',
      path.join(out, 'original-gun-oracle.json'),
    ],
    { encoding: 'utf8', timeout: 120000, maxBuffer: 1 << 20 },
  );
  fs.writeFileSync(path.join(dir, 'result.log'), res.stdout + res.stderr);
  const compiled = !res.stdout.includes('error CS') && !res.stderr.includes('error CS');
  const observed = (res.stdout + res.stderr).includes(expected);
  console.log(id, 'compiled=' + compiled, 'rejected=' + observed, 'exit=' + res.status);
  if (res.status === 0 || !compiled || !observed) process.exitCode = 1;
}
