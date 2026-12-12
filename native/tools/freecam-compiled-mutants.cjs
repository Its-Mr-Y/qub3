'use strict';
const fs = require('node:fs'),
  os = require('node:os'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..'),
  source = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/SourceFreecam.cs'), 'utf8');
const project = path.join(root, 'native/tests/FreecamChecks/FreecamChecks.csproj');
const fixture = process.argv[2],
  dotnet = process.env.DOTNET || 'dotnet',
  out = process.argv[3];
assert(fs.existsSync(fixture));
const mutations = [
  ['slow-boost', '(boost ? 240 : 60)', '(boost ? 120 : 60)'],
  ['reverse-mouse-y', '- dy * .002 * sensitivity', '+ dy * .002 * sensitivity'],
  [
    'no-world-bound',
    'if (Position.Length > bound) Position = Position.Unit * bound;',
    '// if (Position.Length > bound) Position = Position.Unit * bound;',
  ],
  ['no-brake', 'Brake = true, EngineOff = engineOff', 'Brake = false, EngineOff = engineOff'],
  ['wrong-world-epoch', 'WorldEpoch == epoch', 'WorldEpoch != epoch'],
];
const log = [];
let workspace = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-freecam-mutants-'));
try {
  for (const [name, oldText, newText] of mutations) {
    assert.equal(source.split(oldText).length, 2, name + ' mutation seam');
    const dir = path.join(workspace, name);
    fs.mkdirSync(dir);
    const mutant = path.join(dir, 'SourceFreecam.cs');
    fs.writeFileSync(mutant, source.replace(oldText, newText));
    const build = spawnSync(
      dotnet,
      ['build', project, '--no-restore', '-p:FreecamSource=' + mutant, '-p:OutputPath=' + dir + '/bin/', '-v:q'],
      { encoding: 'utf8', timeout: 70000 },
    );
    assert.equal(build.status, 0, name + ' did not compile: ' + build.stdout + ' ' + build.stderr);
    const run = spawnSync(dotnet, [path.join(dir, 'bin/FreecamChecks.dll'), fixture], {
      encoding: 'utf8',
      timeout: 25000,
    });
    assert(
      !run.error && (run.status !== 0 || run.signal) && (run.stderr || '').includes('System.Exception:'),
      name + ' escaped original oracle',
    );
    log.push(
      name +
        ' COMPILED and REJECTED exit=' +
        (run.signal || run.status) +
        ' ' +
        (run.stderr || run.stdout).split('\n').find(x => x.includes('Exception:')),
    );
  }
} finally {
  fs.rmSync(workspace, { recursive: true, force: true });
}
const report = log.join('\n') + '\n';
if (out) fs.writeFileSync(out, report);
console.log(report);
