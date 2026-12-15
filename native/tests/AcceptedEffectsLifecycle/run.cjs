'use strict';
// Run this Node process through the shared compiler limiter. Output stays outside
// source; no host source substitution, guard waiver, Unity, network or player.
const fs = require('node:fs');
const path = require('node:path');
const cp = require('node:child_process');
const root = path.resolve(__dirname, '../../..');
const args = process.argv.slice(2);
const output = path.resolve(
  args[0] ||
    (() => {
      throw Error('Explicit owned output directory required');
    })(),
);
const sourceCommit = args[1];
const hostPath = 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs';
const source = sourceCommit
  ? cp.execFileSync('git', ['show', sourceCommit + ':' + hostPath], { cwd: root, encoding: 'utf8' })
  : fs.readFileSync(path.join(root, hostPath), 'utf8');
function method(name) {
  const start = source.indexOf('        void ' + name + '(');
  if (start < 0) throw Error('Missing actual host method ' + name);
  const open = source.indexOf('{', start);
  let depth = 1,
    end = open + 1;
  while (depth && end < source.length) {
    if (source[end] === '{') depth++;
    if (source[end] === '}') depth--;
    end++;
  }
  if (depth) throw Error('Unbalanced actual host method');
  return source.slice(start, end);
}
const start = source.indexOf('        bool AcceptedEffectsCurrent =>');
const end = source.indexOf('        void DrawAcceptedEffects()', start);
if (start < 0 || end < start) throw Error('Missing actual scope/lifecycle region');
fs.mkdirSync(output, { recursive: true });
const generated = path.join(output, 'ActualHost.cs');
fs.writeFileSync(
  generated,
  'using System;\nnamespace AcceptedEffectsLifecycle { partial class Probe {\n' +
    source.slice(start, end) +
    '\n' +
    method('OnMiningHarvestAccepted') +
    '\n' +
    method('OnProjectileBlastAccepted') +
    '\n}}\n',
);
fs.writeFileSync(
  path.join(output, 'source.json'),
  JSON.stringify(
    {
      hostPath,
      sourceCommit: sourceCommit || 'working-tree',
      scope:
        'Verbatim actual methods with controlled presentation/session ports, not Game event admission or Unity runtime',
    },
    null,
    2,
  ),
);
const config = path.join(output, 'empty-nuget.config');
fs.writeFileSync(config, '<configuration><packageSources><clear /></packageSources></configuration>\n');
const dotnet = process.env.DOTNET || 'dotnet';
function run(argv) {
  const r = cp.spawnSync(dotnet, argv, { cwd: root, stdio: 'inherit' });
  if (r.error) throw r.error;
  if (r.status !== 0) process.exit(r.status || 1);
}
run([
  'build',
  path.join(__dirname, 'AcceptedEffectsLifecycle.csproj'),
  '--configfile',
  config,
  '-p:UseSharedCompilation=false',
  '-p:HostMethods=' + generated,
  '-p:BaseIntermediateOutputPath=' + path.join(output, 'obj/'),
  '--output',
  path.join(output, 'bin'),
  '-v:q',
]);
run([path.join(output, 'bin/AcceptedEffectsLifecycle.dll')]);
