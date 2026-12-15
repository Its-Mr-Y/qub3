'use strict';
// Scratch-copy ONLY for explicit wrong-variant controls. Current Core remains linked.
const fs = require('fs');
const path = require('path');
const cp = require('child_process');
const root = path.resolve(__dirname, '../../Unity/Assets/QUB3/Core');
const out = process.argv[2];
if (!out || !path.isAbsolute(out) || !out.includes('native-parallel-20261212/mining'))
  throw Error('own absolute output folder required');
const cases = [
  [
    'Game.cs',
    '(Sector == "haven" || Sector == "drift" || Sector == "rim")',
    '(Sector == "haven" || Sector == "drift" || Sector == "rim" || Sector == "hub")',
    'Hub wrongly admitted to fishing',
  ],
  [
    'NativeFishingState.cs',
    'FirstCatchHelp = Flag(m["firstCatchHelp"])\n                        // Original Object.assign',
    'FirstCatchHelp = Flag(m["firstCatchHelp"]), Tension = Phase.Snapshot.Tension\n                        // Original Object.assign',
    'stale miss metric',
  ],
  [
    'FishingPhasePolicy.cs',
    'next.DisplayTension+=(f.Tension.Value-next.DisplayTension)*.35;',
    'next.DisplayTension+=(f.Tension.Value-next.DisplayTension)*.30;',
    'wrong per-draw easing',
  ],
  ['Flight.cs', 'FishingTool && FirePrimary && !FireSecondary', 'FishingTool', 'tool release still32'],
  [
    'NativeFishingState.cs',
    'if (!admitted) command.FirePrimary = false;\n            return command;\n        }\n\n        // Game.Step-only',
    'return command;\n        }\n\n        // Game.Step-only',
    'Host tool mode falls back to gun',
  ],
  [
    'NativeFishingState.cs',
    'if (!admitted) command.FirePrimary = false;\n            return command;\n        }\n\n        public sealed class Line',
    'return command;\n        }\n\n        public sealed class Line',
    'Game.Step denied tool falls back to gun',
  ],
  [
    'FishingProfileFacts.cs',
    '&& value >= 0 && value <= 9007199254740991d)',
    '&& value >= -1 && value <= 9007199254740991d)',
    'negative accepted fishing XP',
  ],
  [
    'FishingProfileFacts.cs',
    'loaded["n"]?.Type != JTokenType.Integer',
    'loaded["n"] == null',
    'untyped accepted bait count',
  ],
];
const dotnet = process.env.DOTNET;
if (!dotnet) throw Error('source /tmp/qub3-lead-env.sh before calling');
let passed = 0;
for (const [file, before, after, name] of cases) {
  const text = fs.readFileSync(path.join(root, file), 'utf8');
  if (text.split(before).length !== 2) throw Error('source variant anchor changed: ' + name);
  const dir = path.join(out, 'mutation-scratch-followup', name.replace(/[^A-Za-z0-9]+/g, '-'));
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, file), text.replace(before, after));
  const csproj = `<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="${root}/*.cs" Exclude="${root}/${file}"/><Compile Include="${dir}/${file}"/><Compile Include="${path.resolve(__dirname, '../FishingRuntimeChecks.cs')}"/><PackageReference Include="Newtonsoft.Json" Version="13.0.3"/></ItemGroup></Project>`;
  fs.writeFileSync(path.join(dir, 'Mutation.csproj'), csproj);
  const r = cp.spawnSync(
    dotnet,
    [
      'run',
      '--project',
      path.join(dir, 'Mutation.csproj'),
      '--',
      path.join(__dirname, 'original-trace.json'),
      path.join(__dirname, 'original-rope.json'),
      path.resolve(__dirname, '../../fixtures/recorded-session.json'),
      path.resolve(__dirname, '../../fixtures/recorded-station-current.json'),
    ],
    { encoding: 'utf8', timeout: 90000, env: { ...process.env, DOTNET_CLI_HOME: path.join(dir, 'home') } },
  );
  const output = (r.stdout || '') + (r.stderr || '');
  fs.writeFileSync(path.join(dir, 'negative.log'), output);
  if (
    r.status === 0 ||
    !(
      output.includes('Fishing check:') ||
      output.includes('System.InvalidCastException:') ||
      (output.includes('Can not convert Object to Double.') && output.includes('FishingProfileFacts.Read'))
    ) ||
    output.includes('error CS')
  )
    throw Error(name + ' not detected as semantic failure; status=' + r.status + '\n' + output.slice(0, 1500));
  console.log('DETECTED', name, 'compiled actual all-Core + mutated ' + file);
  passed++;
}
console.log('PASS semantic wrong variants', passed, '/', cases.length);
