'use strict';
// Compiled semantic negatives against the ACTUAL Core, using scratch copies only.
// No production source or checked-in fixture is mutated.
const fs = require('fs');
const path = require('path');
const cp = require('child_process');
const root = path.resolve(__dirname, '../../Unity/Assets/QUB3/Core');
const test = path.resolve(__dirname, '..');
const out = process.argv[2];
const drift = process.argv[3];
if (!out || !path.isAbsolute(out) || !out.includes('native-parallel-20261212/fishing-performance') || !drift)
  throw Error('Own absolute scratch output and original Drift fixture required');
const mutants = [
  [
    'no-edit-witness',
    'NativeFishingSceneCache.cs',
    '|| !ReferenceEquals(editsWitness, currentWorld.Edits.ChangeWitness);',
    '|| false;',
  ],
  [
    'no-world-witness',
    'NativeFishingSceneCache.cs',
    'bool changed = !ReferenceEquals(worldWitness, currentWorld.ChangeWitness)',
    'bool changed = false',
  ],
  [
    'actor-ref-ignored',
    'NativeFishingSceneCache.cs',
    '|| spawn != game.Predictor.Spawn || !ownKnown || !ReferenceEquals(own, currentOwn)))',
    '|| spawn != game.Predictor.Spawn || !ownKnown))',
  ],
  ['world-ref-ignored', 'NativeFishingSceneCache.cs', '|| !ReferenceEquals(world, currentWorld)', '|| false'],
  [
    'wrong-remote-frame-clock',
    'NativeFishingSceneCache.cs',
    'NativeFishingScene.TryShips(game, frameSeconds, world, own,',
    'NativeFishingScene.TryShips(game, frameSeconds + .1, world, own,',
  ],
  [
    'stale-direct-body-metadata',
    'ProposedFishingWorldRockBridge.cs',
    '|| !Same(b.Position,e.Position) || !Same(b.Half,e.Half)',
    '|| !Same(b.Half,e.Half)',
  ],
  [
    'stale-direct-packed-voxel',
    'ProposedFishingWorldRockBridge.cs',
    'if (b.Voxels[k+j] != e.Packed[k+j] || !hulk && f.Packed[k+j] != e.Packed[k+j])',
    'if (!hulk && f.Packed[k+j] != e.Packed[k+j])',
  ],
  [
    'incorrect-removal-copy',
    'ProposedFishingWorldRockBridge.cs',
    'if (initialize) e.Removed[vi]=removed;',
    'if (initialize) e.Removed[vi]=false;',
  ],
  [
    'revive-after-direct-metadata-undo',
    'ProposedFishingWorldRockBridge.cs',
    'if (retired == WorldRockFailure.None) retired = value;',
    '// WRONG: discard terminal failure',
  ],
];
const dotnet = process.env.DOTNET;
if (!dotnet) throw Error('Set DOTNET host path');
const results = [];
for (const [name, file, before, after] of mutants) {
  const source = fs.readFileSync(path.join(root, file), 'utf8');
  if (source.split(before).length !== 2) throw Error('Nonunique anchor for ' + name);
  const dir = path.join(out, 'mutation-scratch', name);
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, file), source.replace(before, after));
  const project = `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${root}/*.cs" Exclude="${root}/${file}"/><Compile Include="${dir}/${file}"/><Compile Include="${test}/FishingPerformanceChecks.cs"/><Compile Include="${__dirname}/CacheChecks.cs"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`;
  const projectFile = path.join(dir, 'Mutation.csproj');
  fs.writeFileSync(projectFile, project);
  const run = cp.spawnSync(
    dotnet,
    [
      'run',
      '--project',
      projectFile,
      '-c',
      'Release',
      '--',
      drift,
      'core-cache',
      path.resolve(test, '../fixtures/recorded-session.json'),
      path.resolve(test, '../fixtures/recorded-station-current.json'),
    ],
    { encoding: 'utf8', timeout: 100000, env: { ...process.env, DOTNET_CLI_HOME: path.join(dir, 'home') } },
  );
  const log = (run.stdout || '') + (run.stderr || '');
  fs.writeFileSync(path.join(dir, 'result.log'), log);
  if (run.status === 0 || !log.includes('Cache:') || log.includes('error CS'))
    throw Error(name + ' not caught as compiled semantic failure: ' + log.slice(0, 1000));
  results.push({ name, detected: log.match(/Cache: [^\r\n]*/)?.[0], status: run.status });
  console.log('DETECTED', name, results[results.length - 1].detected);
}
fs.writeFileSync(path.join(out, 'mutations-summary.json'), JSON.stringify(results, null, 2) + '\n');
console.log('PASS compiled actual Core semantic wrong variants', results.length);
