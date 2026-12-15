'use strict';
// Compiled semantic variants must fail the source-guided actual options checks.
const fs = require('node:fs'),
  os = require('node:os'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..'),
  src = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/NativeInputOptions.cs'), 'utf8');
const cases = [
  [
    'ignore-R-ownership',
    'if (Actions[i] != ignoredAction && keys[i] == code) return true;',
    'if (false && Actions[i] != ignoredAction && keys[i] == code) return true;',
    'remapped R throttle must not reconnect',
  ],
  [
    'silently-clobber-menu',
    'PadMenuReserved(action, binding) ||',
    'false && PadMenuReserved(action, binding) ||',
    'controller Menu reservation',
  ],
  [
    'stale-custom-hint',
    'return label.Replace("D-pad ", "")',
    'return "F" + label.Replace("D-pad ", "")',
    'custom keyboard menu label',
  ],
];
const base = process.env.QUB3_MUTANT_DIR || os.tmpdir(),
  tmp = fs.mkdtempSync(path.join(base, 'qub3-compose-mutants-'));
const d = process.env.QUB3_DOTNET || process.env.DOTNET || 'dotnet';
for (const [name, find, replace, failed] of cases) {
  assert(src.includes(find), name + ' mutation landmark');
  let dir = path.join(tmp, name);
  fs.mkdirSync(dir);
  fs.writeFileSync(path.join(dir, 'MutatedOptions.cs'), src.replace(find, replace));
  fs.writeFileSync(
    path.join(dir, 'Mutant.csproj'),
    `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${root}/native/tests/InputComposeChecks/InputComposeChecks.cs"/><Compile Include="MutatedOptions.cs"/><Compile Include="${root}/native/Unity/Assets/QUB3/Core/ThrottleInput.cs"/><Compile Include="${root}/native/Unity/Assets/QUB3/Core/ControllerCommandMap.cs"/></ItemGroup></Project>`,
  );
  const r = spawnSync(d, ['run', '--project', path.join(dir, 'Mutant.csproj'), '--', '9', 'Escape', '', '1'], {
    encoding: 'utf8',
    timeout: 60000,
  });
  assert.notEqual(r.status, 0, name + ' passed unexpectedly');
  assert(
    (r.stdout + r.stderr).includes('System.Exception: ' + failed),
    name + ' unrelated failure: ' + r.stdout + '\n' + r.stderr,
  );
  console.log(name + ' compiled and refused expected: ' + failed);
}
console.log('PASS three distinct compiled wrong menu/remap/label variants rejected');
