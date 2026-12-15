'use strict';
// Scratch copied LEAF only. All other Core files are read-only symlinks to actual source.
// Each wrong production variant must fail the actual Game.Accept Core checks.
const fs = require('node:fs'),
  path = require('node:path'),
  os = require('node:os');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../../..');
const core = path.join(root, 'native/Unity/Assets/QUB3/Core');
const source = fs.readFileSync(path.join(core, 'DamageNumberPresentation.cs'), 'utf8');
const dotnet = '/home/freehand/.local/tools/dotnet8/dotnet';
const limit = '/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/unity-lead-20261212-69ba9a/run-limited.py';
const project = path.join(__dirname, 'DamageNumberChecks.csproj');
const oracle = process.argv[2];
if (!oracle || !fs.existsSync(oracle)) throw Error('original browser oracle required');
const cases = [
  ['wrong-source-coalesce-window', 'CoalesceSeconds = .3', 'CoalesceSeconds = .4'],
  ['wrong-source-expiry', 'LifeSeconds = 1.2', 'LifeSeconds = 1.4'],
  ['wrong-source-weak-color', 'WeakColor = 0x93a1ad', 'WeakColor = 0xffd27a'],
  ['wrong-source-alpha', '1.4 - age', '1.2 - age'],
  ['stale-MID-admitted', 'wireMid != game.MatchMid', 'wireMid == game.MatchMid'],
  ['foreign-own-dm-admitted', 'source != game.You', 'source == game.You'],
  ['dead-own-admitted', 'g.LocalAlive && !g.Fatal', 'true && !g.Fatal'],
  [
    'P2-k-before-first-paint',
    'n.TargetSpawn == n.Target.ScopeSpawn && ScopeCurrent(g, n.Owner, n.Target)',
    'n.TargetSpawn == n.Target.ScopeSpawn && Current(g, n.Owner, n.Target)',
  ],
  ['dead-target-ingress', '(target.SnapshotFlags.Value & 1) != 0', '(target.SnapshotFlags.Value & 1) >= 0'],
  ['held-old-spawn', 'n.TargetSpawn == n.Target.ScopeSpawn', 'n.TargetSpawn == n.TargetSpawn'],
];
const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-dm-mutants-'));
try {
  for (let i = 0; i < cases.length; i++) {
    const [name, needle, wrong] = cases[i];
    if (source.split(needle).length !== 2) throw Error(name + ': expected one source seam');
    const dir = path.join(temp, 'core-' + i);
    fs.mkdirSync(dir);
    for (const file of fs.readdirSync(core).filter(f => f.endsWith('.cs')))
      if (file !== 'DamageNumberPresentation.cs') fs.symlinkSync(path.join(core, file), path.join(dir, file));
    fs.writeFileSync(path.join(dir, 'DamageNumberPresentation.cs'), source.replace(needle, wrong));
    const run = spawnSync(
      'python3',
      [limit, dotnet, 'run', '--project', project, '--no-restore', '-p:CoreSource=' + dir, '--', oracle],
      { cwd: root, encoding: 'utf8', timeout: 100000 },
    );
    if (run.error || run.status === 0)
      throw Error(name + ': wrong compiled variant survived: ' + (run.error?.message || run.stdout));
    if (!/DamageNumberChecks\.Check|DamageNumberChecks\.Main|build failed|error CS\d+/.test(run.stderr + run.stdout))
      throw Error(name + ': failed setup, not a semantic detection: ' + (run.stderr + run.stdout).slice(0, 700));
    console.log('REFUSED compiled wrong variant ' + name + ' (exit ' + run.status + ')');
  }
  console.log(
    'PASS ' +
      cases.length +
      ' scratch-compiled wrong production variants detected by actual Game.Accept/source checks; no Unity/player',
  );
} finally {
  fs.rmSync(temp, { recursive: true, force: true });
}
