'use strict';
const fs = require('node:fs'),
  os = require('node:os'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..'),
  source = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/NativeSocialAim.cs'), 'utf8');
const rows = JSON.parse(fs.readFileSync(process.env.QUB3_SOCIAL_ROWS, 'utf8'));
assert(rows.length > 250);
const cases = [
  ['wide-invite-cone', 'angle < .26 && distance < 600', 'angle < .56 && distance < 600', 'source invite row'],
  ['long-range-fallback', 'distance < 120 ? 1000 + distance', 'distance < 600 ? 1000 + distance', 'source invite row'],
  [
    'unavailable-presence',
    '!pilot.Present || !pilot.Scoped',
    'false || !pilot.Scoped',
    'unavailable server presence cannot win',
  ],
  ['stale-actor-scope', '!pilot.Present || !pilot.Scoped', '!pilot.Present || false', 'stale actor scope cannot win'],
];
const parent = process.env.QUB3_MUTANT_DIR || os.tmpdir(),
  temp = fs.mkdtempSync(path.join(parent, 'qub3-social-aim-mutants-'));
const dotnet = process.env.QUB3_DOTNET || process.env.DOTNET || 'dotnet';
for (const [name, a, b, expect] of cases) {
  assert(source.includes(a), name + ' landmark');
  const folder = path.join(temp, name);
  fs.mkdirSync(folder);
  fs.writeFileSync(path.join(folder, 'NativeSocialAim.cs'), source.replace(a, b));
  fs.writeFileSync(
    path.join(folder, 'SocialAimMutant.csproj'),
    `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${root}/native/tests/InputSocialAimChecks/InputSocialAimChecks.cs"/><Compile Include="NativeSocialAim.cs"/><Compile Include="${root}/native/Unity/Assets/QUB3/Core/MathD.cs"/><Compile Include="${root}/native/Unity/Assets/QUB3/Core/NativeInputOptions.cs"/><Compile Include="${root}/native/Unity/Assets/QUB3/Core/ThrottleInput.cs"/></ItemGroup></Project>`,
  );
  const result = spawnSync(dotnet, ['run', '--project', path.join(folder, 'SocialAimMutant.csproj'), '--', ...rows], {
    encoding: 'utf8',
    timeout: 70000,
  });
  assert.notEqual(result.status, 0, name + ' unexpectedly passed');
  const text = result.stdout + result.stderr;
  assert(text.includes('System.Exception: ' + expect), name + ' unrelated failure: ' + text.slice(0, 900));
  console.log(name + ' compiled wrong selector rejected: ' + text.match(/System.Exception: ([^\n]+)/)[1]);
}
console.log('PASS all four compiled wrong source invite/presence/scope selectors refused');
