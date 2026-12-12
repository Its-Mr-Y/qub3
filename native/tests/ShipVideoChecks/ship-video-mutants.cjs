'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../../..'),
  out = path.resolve(process.argv[2]);
const garden = path.resolve(process.argv[3]),
  video = path.resolve(process.argv[4]);
assert(process.env.DOTNET && fs.existsSync(garden) && fs.existsSync(video));
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const installed = {
  policy: fs.readFileSync(path.join(core, 'ShipVideoEffects.cs'), 'utf8'),
  coords: fs.readFileSync(path.join(core, 'ShipLiveryCoordinates.cs'), 'utf8'),
  settings: fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeSettings.cs'), 'utf8'),
};
const cases = [
  ['master-off-ignored', 'policy', 'enhancedGraphics && visibleUncloaked', 'visibleUncloaked'],
  ['cloaked-actor-revealed', 'policy', 'enhancedGraphics && visibleUncloaked', 'enhancedGraphics'],
  ['missing-setting-off', 'settings', 'Prefix + "enhancedGraphics", true', 'Prefix + "enhancedGraphics", false'],
  [
    'off-not-persisted',
    'settings',
    'store.Write(Prefix + "enhancedGraphics", EnhancedGraphics ? "1" : "0");',
    'store.Write(Prefix + "enhancedGraphics", "1");',
  ],
  ['garden-bow-mirrored', 'coords', '(box.Max.Z - point.Z) / dz', '(point.Z - box.Min.Z) / dz'],
  ['garden-paint-wrong-width', 'coords', '.96 * (point.X - box.Min.X)', '.86 * (point.X - box.Min.X)'],
];
for (const [id, which, from, to] of cases) {
  const dir = path.join(out, 'wrong-' + id);
  fs.mkdirSync(dir, { recursive: true });
  assert(installed[which].includes(from), 'missing exact current variant seam ' + id);
  for (const [key, name] of [
    ['policy', 'ShipVideoEffects.cs'],
    ['coords', 'ShipLiveryCoordinates.cs'],
    ['settings', 'NativeSettings.cs'],
  ])
    fs.writeFileSync(path.join(dir, name), key === which ? installed[key].replace(from, to) : installed[key]);
  fs.writeFileSync(
    path.join(dir, 'Check.csproj'),
    `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${path.join(__dirname, 'ShipVideoChecks.cs')}"/><Compile Include="${dir}/*.cs"/><Compile Include="${core}/*.cs" Exclude="${core}/ShipVideoEffects.cs;${core}/ShipLiveryCoordinates.cs"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
  );
  const r = spawnSync(process.env.DOTNET, ['run', '--project', path.join(dir, 'Check.csproj'), '--', garden, video], {
    encoding: 'utf8',
    timeout: 90000,
  });
  const log = r.stdout + r.stderr;
  fs.writeFileSync(path.join(dir, 'result.log'), log);
  assert(
    r.status !== 0 && /Unhandled exception[.:]/.test(log) && !log.includes('error CS'),
    `${id} did not fail semantic source oracle: ${log}`,
  );
  console.log('PASS separately compiled wrong variant ' + id);
}
