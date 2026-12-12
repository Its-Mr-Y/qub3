'use strict';
// Compile actual semantic wrong variants outside the checkout; a passing variant is a test failure.
const fs = require('node:fs'),
  os = require('node:os'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..'),
  tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-input-mutants-'));
const dotnet = process.env.QUB3_DOTNET || '/home/freehand/.local/tools/dotnet8/dotnet';
const source = p => fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3', p), 'utf8');
const original = source('Core/NativeInputOptions.cs');
const cases = [
  [
    'wrong-pad-deadzone',
    original.replace('PadDeadzone = .15', 'PadDeadzone = .35'),
    source('Core/ControllerCommandMap.cs'),
  ],
  [
    'wrong-controller-sensitivity-bound',
    original.replace(
      'PadSensitivity = Bound(PadSensitivity, .4, 2, 1)',
      'PadSensitivity = Bound(PadSensitivity, .4, 1, 1)',
    ),
    source('Core/ControllerCommandMap.cs'),
  ],
  [
    'wrong-mouse-pitch-sign',
    original,
    source('Core/ControllerCommandMap.cs').replace(
      'Pitch = -ny * (globalInvert ? -1 : 1)',
      'Pitch = ny * (globalInvert ? -1 : 1)',
    ),
  ],
];
const originals = [source('Core/ControllerCommandMap.cs'), original];
const expected = [['pad dead default'], ['pad persistence'], ['default mouse signs']];
for (let c = 0; c < cases.length; c++) {
  const [name, option, map] = cases[c],
    dir = path.join(tmp, name);
  fs.mkdirSync(dir);
  assert(option !== original || map !== originals[0]);
  fs.writeFileSync(path.join(dir, 'NativeInputOptions.cs'), option);
  fs.writeFileSync(path.join(dir, 'ControllerCommandMap.cs'), map);
  fs.writeFileSync(
    path.join(dir, 'Mutant.csproj'),
    `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${root}/native/tests/InputOptionsChecks/Program.cs"/><Compile Include="${root}/native/Unity/Assets/QUB3/Core/ThrottleInput.cs"/><Compile Include="NativeInputOptions.cs"/><Compile Include="ControllerCommandMap.cs"/></ItemGroup></Project>`,
  );
  const base = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
  let body = base.slice(base.indexOf('const ACTIONS = ['), base.indexOf('const PADNAMES = ['));
  const actions = require('node:vm').runInNewContext(body + '\nACTIONS');
  function dead(x, y) {
    let m = Math.hypot(x, y),
      d = 0.25;
    if (m < d) return [0, 0];
    let k = Math.min(1, (m - d) / (1 - d)) ** 1.5 / m;
    return [x * k, y * k];
  }
  let [aimX, aimY] = dead(0.6, 0.4),
    [lx, ly] = dead(-0.8, 0.2);
  let px = aimX * 1.7,
    py = aimY * -1.7,
    mag = Math.hypot(px, py);
  if (mag > 1) {
    px /= mag;
    py /= mag;
  }
  const args = [
    actions.map(a => a[2]).join('|'),
    actions.map(a => (a[3] == null ? '' : Array.isArray(a[3]) ? a[3].join('+') : a[3])).join('|'),
    px.toString(),
    py.toString(),
    lx.toString(),
    ly.toString(),
  ];
  const result = spawnSync(dotnet, ['run', '--project', path.join(dir, 'Mutant.csproj'), '--', ...args], {
    encoding: 'utf8',
    timeout: 45000,
  });
  assert.notEqual(result.status, 0, name + ' unexpectedly passed');
  const output = result.stderr + result.stdout;
  assert(
    output.includes('System.Exception') && expected[c].some(x => output.includes(x)),
    name + ' failed for unrelated reason: ' + output,
  );
  console.log(name + ' compiled semantic variant rejected: ' + output.match(/System.Exception: ([^\n]+)/)[1]);
}
console.log('all 3 compiled wrong variants rejected; temp ' + tmp);
