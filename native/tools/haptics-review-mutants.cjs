'use strict';
// Compile actual Core source with exactly one wrong production haptic change,
// then execute the installed HapticChecks against it. No Unity or motor device.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const output = process.argv[2];
assert(output && path.isAbsolute(output), 'provide NEW absolute worker evidence directory');
assert(!fs.existsSync(output), 'do not overwrite earlier evidence');
assert(!path.resolve(output).startsWith(root + path.sep), 'evidence outside source checkout');
const dotnet = process.env.DOTNET;
const limited = '/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/unity-lead-20261212-69ba9a/run-limited.py';
assert(dotnet && fs.existsSync(dotnet) && fs.existsSync(limited), 'pinned .NET host and limiter required');
const input = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/SourceHaptics.cs'), 'utf8');
const cases = [
  {
    name: 'old-self-kill-death-only',
    from: 'if (killer == ship)\n                    Push(new HapticPulse("kill", .2f, .5f, 150));',
    to: 'if (killer == ship)\n                    DropPending();',
    expect: 'wrong kill pulse',
  },
  {
    name: 'old-spawn-retains-damage',
    from: 'DropPending();\n                spawn = ownSpawn;',
    to: 'spawn = ownSpawn;',
    expect: 'unexpected pulse',
  },
];
fs.mkdirSync(output, { recursive: true });
const reports = [];
for (const item of cases) {
  assert.equal(input.split(item.from).length, 2, `unique real source anchor: ${item.name}`);
  const dir = path.join(output, item.name);
  fs.mkdirSync(dir);
  fs.writeFileSync(path.join(dir, 'SourceHaptics.cs'), input.replace(item.from, item.to));
  const cs = name => path.join(root, 'native', name).replaceAll('&', '&amp;');
  fs.writeFileSync(
    path.join(dir, 'Mutant.csproj'),
    `<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup>
<ItemGroup><Compile Include="${cs('tests/HapticChecks/Program.cs')}" />
<Compile Include="${path.join(dir, 'SourceHaptics.cs')}" />
<Compile Include="${cs('Unity/Assets/QUB3/Core/DeathPresentation.cs')}" />
<Compile Include="${cs('Unity/Assets/QUB3/Runtime/NativeSettings.cs')}" /></ItemGroup>
</Project>
`,
  );
  const env = { ...process.env, DOTNET_PROCESSOR_COUNT: '1', MSBUILDDISABLENODEREUSE: '1' };
  const build = spawnSync(
    'python3',
    [limited, dotnet, 'build', path.join(dir, 'Mutant.csproj'), '-m:1', '-p:UseSharedCompilation=false', '-v:q'],
    { encoding: 'utf8', env, timeout: 90000 },
  );
  fs.writeFileSync(path.join(dir, 'build.log'), build.stdout + build.stderr);
  assert.equal(build.status, 0, `mutant must compile: ${item.name}: ${build.stderr}`);
  const run = spawnSync('python3', [limited, dotnet, path.join(dir, 'bin/Debug/net8.0/Mutant.dll')], {
    encoding: 'utf8',
    env,
    timeout: 45000,
  });
  fs.writeFileSync(path.join(dir, 'test.log'), run.stdout + run.stderr);
  assert.notEqual(run.status, 0, `semantic mutant escaped: ${item.name}`);
  assert.match(run.stderr, new RegExp(item.expect), `failure must be specific: ${item.name}`);
  reports.push({ mutant: item.name, compiled: true, rejectedByActualCore: true, failure: item.expect });
}
fs.writeFileSync(path.join(output, 'report.json'), `${JSON.stringify(reports, null, 2)}\n`);
console.log(`PASS: ${reports.length} compiled real Core haptic mutants rejected by actual HapticChecks`);
