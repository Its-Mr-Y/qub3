'use strict';
// Scratch-only separately compiled semantic wrong variants of the real Core.
// Shipping Game/NativeSalvage are never copied into tests as their own oracle.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const root = path.join(__dirname, '../../..');
const output = process.env.QUB3_SALVAGE10_OUTPUT;
assert(output && fs.existsSync(output), 'own output directory required');
const dotnet = process.env.DOTNET;
assert(dotnet && fs.existsSync(dotnet), 'installed .NET SDK path required');
const originals = {
  NativeSalvage: fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/NativeSalvage.cs'), 'utf8'),
  Game: fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/Game.cs'), 'utf8'),
};
const variants = [
  {
    id: 'wrong-scramble',
    base: 'NativeSalvage',
    from: 'p.Rotation[order[i]] = 1 + (int)(p.Next() * 3);',
    to: 'p.Rotation[order[i]] = 1;',
    failed: 'source scramble',
  },
  {
    id: 'missing-left-source',
    base: 'NativeSalvage',
    from: 'p.Mask[p.Source] |= 8;',
    to: 'p.Mask[p.Source] |= 1;',
    failed: 'source tree masks',
  },
  {
    id: 'wrong-target-hint-distance',
    base: 'NativeSalvage',
    from: 'distance <= 45 + 60 ? best : null',
    to: 'distance <= 45 ? best : null',
    failed: 'executed browser nearest',
  },
  {
    id: 'wrong-stale-puzzle-spawn',
    base: 'NativeSalvage',
    from: 'Integer(m["sp"]) != spawn\n                || Integer(m["id"])',
    to: 'false\n                || Integer(m["id"])',
    failed: 'stale spawn puzzle withheld',
  },
  {
    id: 'wrong-stale-outcome-mid',
    base: 'NativeSalvage',
    from: 'Integer(m["mid"]) != match || Integer(m["sp"]) != spawn) return false;',
    to: 'false || Integer(m["sp"]) != spawn) return false;',
    failed: 'stale MID outcome withheld',
  },
  {
    id: 'wrong-stale-wreck-event-mid',
    base: 'Game',
    from: '&& WireInteger(m["mid"]) == MatchMid)\n                            Salvage.Event',
    to: '&& true)\n                            Salvage.Event',
    failed: 'stale MID wreck removal withheld',
  },
];
const receipts = [];
for (const v of variants) {
  const source = originals[v.base];
  assert(source.includes(v.from), 'source mutation seam exists: ' + v.id);
  const dir = path.join(output, 'wrong-variants', v.id);
  fs.mkdirSync(dir, { recursive: true });
  const override = path.join(dir, v.base + '.cs');
  fs.writeFileSync(override, source.replace(v.from, v.to));
  const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
  const project = path.join(dir, 'Salvage10Mutant.csproj');
  fs.writeFileSync(
    project,
    `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${core}/*.cs" Exclude="${core}/${v.base}.cs"/><Compile Include="${override}"/><Compile Include="${root}/native/tests/Salvage10/Salvage10Checks.cs"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
  );
  const args = [
    'run',
    '--project',
    project,
    '--',
    path.join(output, 'original-puzzle-and-browser.json'),
    path.join(root, 'native/fixtures/recorded-session.json'),
    path.join(root, 'native/fixtures/recorded-station-current.json'),
  ];
  const result = spawnSync(dotnet, args, { cwd: root, encoding: 'utf8', timeout: 90000, maxBuffer: 4 * 1024 * 1024 });
  const log = (result.stdout || '') + (result.stderr || '');
  fs.writeFileSync(path.join(dir, 'result.log'), log);
  assert(
    result.error == null && result.status !== 0 && log.includes('Salvage10: ' + v.failed),
    `${v.id} did not fail on expected semantic assertion: exit=${result.status}\n${log.slice(-1400)}`,
  );
  receipts.push({ variant: v.id, semanticAssertion: v.failed, exit: result.status });
}
fs.writeFileSync(path.join(output, 'wrong-variants.json'), JSON.stringify(receipts, null, 2) + '\n');
console.log('Salvage10 separately compiled wrong variants caught: ' + receipts.length + ' PASS');
