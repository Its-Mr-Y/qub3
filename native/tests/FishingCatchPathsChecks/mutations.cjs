'use strict';
// Scratch replacement of ONE production file; all remaining Core/HUD sources
// compile from the installed checkout. No modifications to live checkout.
const fs = require('node:fs');
const path = require('node:path');
const cp = require('node:child_process');
const root = path.resolve(__dirname, '../../..');
const output = process.argv[2];
const oracle = process.argv[3];
if (
  !output ||
  !path.isAbsolute(output) ||
  !output.includes('/workers/fishing-catch-paths/') ||
  !oracle ||
  !path.isAbsolute(oracle) ||
  !process.env.DOTNET
)
  throw Error('own absolute output, oracle and pinned DOTNET required');
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const hud = path.join(root, 'native/Unity/Assets/QUB3/Runtime/FishingCatchCardText.cs');
const cases = [
  [
    'NativeFishingState.cs',
    'if (catchCounts.TryGetValue(id, out int previous) && count <= previous) return;',
    'if (catchCounts.TryGetValue(id, out int previous) && count < -1) return;',
    'duplicate catch reopens card',
  ],
  ['FishingCatchCardText.cs', '" · in your hold"', '" · in your vault"', 'wrong kept outcome'],
  ['NativeFishingState.cs', 'RetiredCatchTag = tag;', 'RetiredCatchTag = null;', 'accepted trail fails to retire card'],
  [
    'FishingCatchCardText.cs',
    'return retiredCatchTag.HasValue && card?["tag"]?.Type',
    'return false && card?["tag"]?.Type',
    'retirement helper ignores trail',
  ],
];
for (const [file, anchor, replacement, description] of cases) {
  const originalFile = file === 'FishingCatchCardText.cs' ? hud : path.join(core, file);
  const source = fs.readFileSync(originalFile, 'utf8');
  if (source.split(anchor).length !== 2) throw Error('mutation anchor changed: ' + file);
  const target = path.join(output, description.replace(/[^A-Za-z0-9]+/g, '-'));
  fs.mkdirSync(target, { recursive: true });
  const changed = path.join(target, file);
  fs.writeFileSync(changed, source.replace(anchor, replacement));
  const project = `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup><ItemGroup><Compile Include="${core}/*.cs"${file === 'NativeFishingState.cs' ? ` Exclude="${originalFile}"` : ''}/><Compile Include="${file === 'FishingCatchCardText.cs' ? changed : hud}"/><Compile Include="${path.join(__dirname, 'FishingCatchPathsChecks.cs')}"/>${file === 'NativeFishingState.cs' ? `<Compile Include="${changed}"/>` : ''}<PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`;
  const csproj = path.join(target, 'Mutation.csproj');
  fs.writeFileSync(csproj, project);
  const runLimited =
    '/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/unity-lead-20261212-69ba9a/run-limited.py';
  const result = cp.spawnSync(
    'python3',
    [runLimited, process.env.DOTNET, 'run', '--project', csproj, '-p:UseSharedCompilation=false', '--', oracle],
    {
      encoding: 'utf8',
      timeout: 120000,
      env: { ...process.env, DOTNET_PROCESSOR_COUNT: '1', MSBUILDDISABLENODEREUSE: '1' },
    },
  );
  const log = (result.stdout || '') + (result.stderr || '');
  fs.writeFileSync(path.join(target, 'result.log'), log);
  if (result.status === 0 || !log.includes('Fishing catch regression:') || log.includes('error CS'))
    throw Error(
      `Mutant was not caught by semantic test: ${description}; status ${result.status}\n${log.slice(0, 1600)}`,
    );
  console.log('DETECTED', description);
}
