'use strict';
// Rebuild scratch copies only; shipping Core and original source remain immutable.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../../..'),
  out = path.resolve(process.argv[2]),
  oracle = process.argv[3];
assert(process.env.DOTNET && oracle && fs.existsSync(oracle));
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const shield = fs.readFileSync(path.join(core, 'ShipShieldPulse.cs'), 'utf8');
const livery = fs.readFileSync(path.join(core, 'ShipLiveryCoordinates.cs'), 'utf8');
const cases = [
  ['wrong-drop-direction', 'shield', 'shield.Value < LastShield.Value - .5', 'shield.Value > LastShield.Value - .5'],
  ['wrong-hit-cooldown', 'shield', 'now - HitAt > .12', 'now - HitAt > .5'],
  ['wrong-pulse-lifetime', 'shield', '(now - HitAt) / .8', '(now - HitAt) / 1.0'],
  ['wrong-paint-strip', 'livery', '.96 * (point.X - box.Min.X)', '.80 * (point.X - box.Min.X)'],
  ['wrong-bare-uv', 'livery', 'bare ? .99 :', 'bare ? .95 :'],
  ['wrong-shade', 'livery', "shade == 'd' ? .78", "shade == 'd' ? 1"],
  ['wrong-bow-orientation', 'livery', '(box.Max.Z - point.Z) / dz', '(point.Z - box.Min.Z) / dz'],
];
const localExclude = `${core}/ShipShieldPulse.cs;${core}/ShipLiveryCoordinates.cs`;
for (const [id, which, a, b] of cases) {
  const dir = path.join(out, 'wrong-' + id);
  fs.mkdirSync(dir, { recursive: true });
  assert((which === 'shield' ? shield : livery).includes(a), id + ' site');
  fs.writeFileSync(path.join(dir, 'ShipShieldPulse.cs'), which === 'shield' ? shield.replace(a, b) : shield);
  fs.writeFileSync(path.join(dir, 'ShipLiveryCoordinates.cs'), which === 'livery' ? livery.replace(a, b) : livery);
  fs.copyFileSync(path.join(__dirname, 'ShipFinishSourceChecks.cs'), path.join(dir, 'ShipFinishSourceChecks.cs'));
  fs.writeFileSync(
    path.join(dir, 'ShipFinishSourceChecks.csproj'),
    `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="ShipFinishSourceChecks.cs;ShipShieldPulse.cs;ShipLiveryCoordinates.cs"/><Compile Include="${core}/*.cs" Exclude="${localExclude}"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
  );
  const r = spawnSync(
    process.env.DOTNET,
    ['run', '--project', path.join(dir, 'ShipFinishSourceChecks.csproj'), '--', oracle],
    { encoding: 'utf8', timeout: 90000 },
  );
  fs.writeFileSync(path.join(dir, 'result.log'), r.stdout + r.stderr);
  assert(
    r.status !== 0 && (r.stdout + r.stderr).includes('Source comparison:'),
    `${id} was not semantically rejected: ${r.stdout + r.stderr}`,
  );
  console.log('PASS semantic wrong source variant ' + id);
}
