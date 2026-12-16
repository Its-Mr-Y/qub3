'use strict';
// Separately named current proof gate. pins.cjs and every frozen combat input
// remain unchanged. No history objects, network service or Unity player needed.
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const { verify, releaseReady } = require('./current-receipt.cjs');
const review = require('./current-review-v325.json');
function run(root) {
  for (const name of ['BALANCE_BASELINE', 'BALANCE_MEASURE', 'BALANCE_MAXREW'])
    assert(!process.env[name], 'hit agreement override forbidden: ' + name);
  verify(root, review);
  console.log('PASS ' + review.name + ' exact full files, complete Core inventory and fragments (identity only)');
  const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-current-combat-'));
  const env = { ...process.env, QUB3_SOURCE: root, QUB3_REVIEW_SOURCE: root, QUB3_ORACLE_SOURCE: 'current-v32.5-3' };
  const command = (exe, args) => {
    try {
      const text = execFileSync(exe, args, {
        cwd: root,
        env,
        encoding: 'utf8',
        maxBuffer: 64 * 1024 * 1024,
        timeout: 180000,
      });
      process.stdout.write(text);
      return text;
    } catch (error) {
      // Preserve the failed assertion output as well as the nonzero exit status.
      if (error.stdout) process.stdout.write(error.stdout);
      if (error.stderr) process.stderr.write(error.stderr);
      throw error;
    }
  };
  const node = args => command(process.execPath, args);
  function coreProject(name, args = [], markers = [], directory = name) {
    const project = path.join(root, 'tests', directory, name + '.csproj');
    const obj = path.join(temp, name, 'obj') + path.sep,
      bin = path.join(temp, name, 'bin');
    command(process.env.DOTNET || 'dotnet', [
      'build',
      project,
      '--nologo',
      '-v:q',
      '-p:Qub3Source=' + root,
      '-p:BaseIntermediateOutputPath=' + obj,
      '-p:RestoreIgnoreFailedSources=true',
      '-o',
      bin,
    ]);
    const result = command(process.env.DOTNET || 'dotnet', [path.join(bin, name + '.dll'), ...args]);
    for (const marker of markers) assert(result.includes(marker), 'complete C# proof missing: ' + marker);
  }
  try {
    node(['tests/CombatChecks/tools/oracle.cjs']);
    node(['tests/CombatChecks/tools/geometry.cjs']);
    node(['tests/CombatChecks/tools/clock-oracle.cjs']);
    node(['tests/CombatAudioChecks/tools/combat-audio-source-oracle.cjs']);
    // This seeded practice fixture sends Date.now() command timestamps while
    // stepping simulation faster than real time. Keep unrelated C# compiler load
    // out of its process schedule; its original body and assertions stay exact.
    node(['--test', 'mmo/test-gravlab-bots.cjs']);
    node([
      '--test',
      'tests/CombatChecks/tools/current-fragment-proofs.cjs',
      'native/tools/combat-input.test.cjs',
      'tests/CombatChecks/tools/death-browser.cjs',
      'tests/unit/balance-hitreg.test.cjs',
      'tests/unit/pulse-beam.test.cjs',
      'native/tools/current-sector-consumers.test.cjs',
      'tests/native-client-version.test.cjs',
      'tests/native-bio-menu.test.cjs',
      'tests/FitChecks/tools/fit-catalog.test.cjs',
    ]);
    coreProject(
      'CombatChecks',
      [],
      [
        'PASS 83 pure C# checks',
        'PASS 40 actual C#9 death presentation assertions',
        'PASS 29 actual-source C# checks',
        'PASS 13 browser-clock source-trace assertions',
        'PASS 20 recorded 1.4 frame pump assertions',
        'PASS 16 new source weapon-readout checks',
        'PASS 24 actual Core weapon telemetry/label/recorded-intent checks',
        'PASS integrated portable CombatChecks',
      ],
    );
    coreProject(
      'CombatAudioSoundChecks',
      [],
      ['10 source-derived parts, 72 independent dry sine samples, 20 bounded finite dry renders'],
      'CombatAudioChecks',
    );
    coreProject(
      'CombatAudioEventChecks',
      [],
      ['current Core own/remote/salvo/beam replace, 12 rejected'],
      'CombatAudioChecks',
    );
    coreProject('DiscordOAuthChecks', [], ['PASS Discord loopback']);
    coreProject('PolishCompatibilityChecks', [], ['cancellation, identity and close-approach readout checks']);
    coreProject('DiscordPresenceChecks', [], ['opt-in lifecycle, branded activity']);
    coreProject('FitChecks', [], ['PASS']);
    const gravity = path.join(temp, 'voxel-gravity.json');
    node(['mmo/test-voxel-gravity.cjs', '--fixture', gravity]);
    coreProject('VoxelGravityChecks', [gravity], ['PASS']);
    verify(root, review); // Includes the unchanged test bodies and >=99% hit agreement contract.
    console.log('PASS independently executed current combat proof plan; frozen historical gate remains separate');
    releaseReady(review); // Pending unknown bytes can NEVER be approved by successful math/source checks.
    console.log('PASS independently proven current combat release admission');
  } finally {
    fs.rmSync(temp, { recursive: true, force: true });
  }
}
if (require.main === module) {
  if (process.argv.length !== 2) throw Error('No update/write/waiver switches. Run current-gate.cjs read-only.');
  try {
    run(process.env.QUB3_SOURCE || path.resolve(__dirname, '../../..'));
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}
module.exports = { run };
