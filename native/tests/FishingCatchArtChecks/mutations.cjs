'use strict';
// Compile all installed Core plus one wrong production leaf in isolated output.
const fs = require('node:fs');
const path = require('node:path');
const cp = require('node:child_process');
const root = path.resolve(__dirname, '../../..');
const out = process.argv[2],
  oracle = process.argv[3];
if (
  !out ||
  !path.isAbsolute(out) ||
  !out.includes('/workers/fishing-catch-paths/') ||
  !oracle ||
  !path.isAbsolute(oracle) ||
  !process.env.DOTNET
)
  throw Error('own output, source oracle and pinned DOTNET required');
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const runtime = path.join(root, 'native/Unity/Assets/QUB3/Runtime');
const cases = [
  ['FishingCatchArtFacts.cs', '!Same(model, "name", fish.Name)', 'false', 'ignore-art-species-identity'],
  [
    'FishingCatchArtFacts.cs',
    '(string)source["f"], (string)source["x"]',
    '(string)source["x"], (string)source["f"]',
    'swap-source-flavor-fact',
  ],
  [
    'FishingCatchCardLayout.cs',
    'height - top - buttonHeight - 18',
    'height - top - buttonHeight + 2',
    'card-overlaps-action-buttons',
  ],
];
const runLimited = '/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/unity-lead-20261212-69ba9a/run-limited.py';
for (const [file, before, after, name] of cases) {
  const source = fs.readFileSync(path.join(runtime, file), 'utf8');
  if (source.split(before).length !== 2) throw Error('Unreviewed source variant anchor: ' + name);
  const dir = path.join(out, name);
  fs.mkdirSync(dir, { recursive: true });
  const mutant = path.join(dir, file);
  fs.writeFileSync(mutant, source.replace(before, after));
  const files = ['FishingCatchArtFacts.cs', 'FishingCatchCardLayout.cs']
    .map(f => `<Compile Include="${f === file ? mutant : path.join(runtime, f)}"/>`)
    .join('');
  const project = path.join(dir, 'Mutation.csproj');
  fs.writeFileSync(
    project,
    `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup><ItemGroup><Compile Include="${core}/*.cs"/>${files}<Compile Include="${path.join(__dirname, 'FishingCatchArtChecks.cs')}"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`,
  );
  const result = cp.spawnSync(
    'python3',
    [
      runLimited,
      process.env.DOTNET,
      'run',
      '--project',
      project,
      '-p:UseSharedCompilation=false',
      '--',
      oracle,
      path.join(root, 'native/Unity/Assets/Resources/service-catalog.json'),
      path.join(root, 'native/Unity/Assets/Resources/OriginalCreatures/catalog.json'),
    ],
    {
      encoding: 'utf8',
      timeout: 120000,
      env: { ...process.env, DOTNET_PROCESSOR_COUNT: '1', MSBUILDDISABLENODEREUSE: '1' },
    },
  );
  const log = (result.stdout || '') + (result.stderr || '');
  fs.writeFileSync(path.join(dir, 'negative.log'), log);
  if (result.status === 0 || !log.includes('Fishing catch art:') || log.includes('error CS'))
    throw Error('Mutant not detected as semantic failure ' + name + ': ' + log.slice(0, 1200));
  console.log('DETECTED', name);
}
