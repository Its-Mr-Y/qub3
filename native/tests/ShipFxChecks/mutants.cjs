'use strict';
// Scratch copies only; current Unity source is never patched in place.
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const dest = path.resolve(process.argv[2]);
fs.mkdirSync(dest, { recursive: true });
const original = fs.readFileSync(root + '/native/Unity/Assets/QUB3/Runtime/ShipFxRules.cs', 'utf8');
const checks = fs.readFileSync(__dirname + '/Checks.cs', 'utf8');
const base = fs.readFileSync(__dirname + '/ShipFxChecks.csproj', 'utf8');
const cases = [
  ['boost-clock', 'boosting ? 2 : 1', 'boosting ? 1 : 1'],
  ['pulse-direction', 'index * .7 - time * 7', 'index * .7 + time * 7'],
  ['trail-27', 'TrailPoints = 28', 'TrailPoints = 27'],
  ['clock-250ms', 'Math.Min(.05, rawSeconds)', 'Math.Min(.25, rawSeconds)'],
  ['clock-zero', '.016 : limited', '0 : limited'],
  ['allied-cloak', '(latestFlags.Value & 128) != 0', 'false'],
  ['own-cloak', 'predictedCloakSeconds > 0', 'false'],
  ['cloak-emission', '!engineOff && !cloaked', '!engineOff'],
  ['boost-weak', '(boosting ? .9 : 0)', '(boosting ? .8 : 0)'],
  [
    'no-hull-scale',
    'EngineScale(radius, throttle, boosting, flicker) * hullSize',
    'EngineScale(radius, throttle, boosting, flicker)',
  ],
  ['garden-ez', 'ez * scale + vox', '(ez + 1) * scale + vox'],
  ['plume-power', '5.4 * power', '5.1 * power'],
  ['bits-gaps', '(step + i) % 5 == 0', '(step + i) % 4 == 0'],
  ['stale-remote-flags', 'flags.HasValue && (flags.Value & 1) != 0', 'flags.HasValue'],
];
for (const [name, from, to] of cases) {
  assert(original.includes(from), 'missing mutant anchor ' + name);
  const dir = dest + '/' + name;
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(dir + '/ShipFxRules.cs', original.replace(from, to));
  fs.writeFileSync(dir + '/Checks.cs', checks);
  fs.writeFileSync(
    dir + '/ShipFxChecks.csproj',
    base
      .replace('../../Unity/Assets/QUB3/Runtime/ShipFxRules.cs', 'ShipFxRules.cs')
      .replaceAll('../../Unity/Assets/', root + '/native/Unity/Assets/'),
  );
  const result = spawnSync(
    process.env.DOTNET,
    [
      'run',
      '--project',
      dir + '/ShipFxChecks.csproj',
      '--',
      dest + '/fixtures.json',
      root + '/native/Unity/Assets/Resources/OriginalArt/catalog.json',
    ],
    { encoding: 'utf8', timeout: 70000 },
  );
  assert(result.status !== 0, 'mutant unexpectedly accepted: ' + name);
  assert(
    (result.stderr + result.stdout).includes('Exception:'),
    'mutation failed before semantic assertions: ' + name + '\n' + result.stderr + '\n' + result.stdout,
  );
  fs.writeFileSync(dir + '/result.log', result.stdout + result.stderr);
  console.log('PASS rejected scratch mutant ' + name);
}
