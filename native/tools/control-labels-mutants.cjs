'use strict';
// Each wrong variant is compiled as actual C# outside the checkout and must fail
// the browser-executed matrix for the intended semantic reason.
const fs = require('node:fs'),
  os = require('node:os'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const { matrix } = require('./control-labels-oracle.cjs');
const root = path.resolve(__dirname, '../..');
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const original = fs.readFileSync(path.join(core, 'SourceControlLabels.cs'), 'utf8');
const cases = [
  ['wrong-action-text', '"Roll left", "Roll right"', '"Roll right", "Roll left"', 'default', 'rollL action'],
  [
    'wrong-mouse-order',
    'NativeInputOptions.KeyLabel(code)',
    'code == "Mouse2" ? "Middle mouse" : NativeInputOptions.KeyLabel(code)',
    'default',
    'fire2 key',
  ],
  ['wrong-chord-join', '.Replace(" + ", "+")', '.Replace(" + ", "/")', 'default', 'engine compact pad'],
  [
    'wrong-swapped-stick',
    'options.PadSwap ? "RS" : "LS"',
    'options.PadSwap ? "LS" : "RS"',
    'swap',
    'thrUp compact pad',
  ],
  [
    'wrong-unbound-key',
    'string.IsNullOrEmpty(code) ? "—"',
    'string.IsNullOrEmpty(code) ? "Unbound"',
    'unbound',
    'fire1 key',
  ],
];
const dotnet = process.env.QUB3_DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet';
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-control-label-mutants-'));
for (const [name, before, after, scenario, marker] of cases) {
  assert(original.includes(before), name + ' mutation target missing');
  const dir = path.join(tmp, name);
  fs.mkdirSync(dir);
  fs.writeFileSync(path.join(dir, 'SourceControlLabels.cs'), original.replace(before, after));
  const other = ['NativeInputOptions.cs', 'ControllerCommandMap.cs', 'ThrottleInput.cs'];
  fs.writeFileSync(
    path.join(dir, 'Mutant.csproj'),
    `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${root}/native/tests/ControlLabelsChecks/Program.cs"/><Compile Include="SourceControlLabels.cs"/>${other.map(x => `<Compile Include="${core}/${x}"/>`).join('')}</ItemGroup></Project>`,
  );
  const rows = matrix(scenario)
    .map(r => r.map(String).join('~'))
    .join('|');
  const run = spawnSync(dotnet, ['run', '--project', path.join(dir, 'Mutant.csproj'), '--', scenario, rows], {
    encoding: 'utf8',
    timeout: 60000,
  });
  const output = run.stdout + run.stderr;
  assert.notEqual(run.status, 0, name + ' survived');
  assert(output.includes('System.Exception: ' + marker + ':'), name + ' failed for unrelated reason: ' + output);
  console.log(name + ' compiled and rejected: ' + output.match(/System.Exception: ([^\n]+)/)[1]);
}
console.log('5/5 compiled semantic label variants rejected');
