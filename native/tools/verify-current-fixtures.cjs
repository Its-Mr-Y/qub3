'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');
const { root, create } = require('./current-world-source.cjs');
const read = file => JSON.parse(fs.readFileSync(path.join(root, 'native/fixtures', file), 'utf8'));
const { receipts } = create();
for (const file of [
  'movement-v325.json',
  'docking-v325.json',
  'reverse-limit-v325.json',
  'sector-movement-v325.json',
  'sector-collision-haven-v325.json',
  'sector-collision-drift-v325.json',
  'sector-collision-rim-v325.json',
  'skill-flight-v325.json',
])
  assert.deepEqual(read(file).sourceHashes, receipts, file + ' exact current receipts');
const movement = read('movement-v325.json');
const replacement = {
  corecollision: 'cube-beam-collision',
  halocollision: 'disc-spire-collision',
  boxcollision: 'disc-deck-collision',
  collision: 'disc-pylon-collision',
};
for (const old of read('movement.json').cases) {
  const actual = movement.cases.find(c => c.name === (replacement[old.name] || old.name));
  assert(actual, 'all previous movement input profiles retained: ' + old.name);
  assert.deepEqual(actual.commands, old.commands, 'unchanged movement input coverage: ' + old.name);
}
const docking = read('docking-v325.json');
assert.equal(docking.cases.length, 139);
const hulls = require('../../shared.js')(require('three')).HULLS;
for (const hull of Object.keys(hulls))
  for (const skin of ['', 'frog', 'bee', 'strawberry', 'carrot', 'eggplant', 'pea-pod']) {
    const c = docking.cases.find(c => c.name === `settle/${hull}/${skin}`);
    assert(c && c.dockedSteps > 0 && c.noGearDiverged, 'all hull/skin docking coverage');
  }
for (let i = 0; i < 6; i++) assert(docking.cases.find(c => c.name === `orbit-follow/${i}`).dockedSteps > 0);
for (const c of movement.cases.filter(c => c.name.includes('collision')))
  assert(c.collisionCorrections > 0, c.name + ' physical terrain coverage');
const skills = read('skill-flight-v325.json');
for (const old of read('skill-flight.json')) {
  const actual = skills.cases.find(c => c.id === old.id);
  assert(actual, 'all prior skill scenarios retained');
  assert.deepEqual(
    actual.commands.map(c => c.in),
    old.commands.map(c => c.in),
    old.id + ' input coverage',
  );
}
for (const args of [
  ['native/tools/generate-current-parity.cjs', '--verify'],
  ['native/tools/generate-current-parity.cjs', '--docking', '--verify'],
  ['native/tools/generate-current-parity.cjs', '--reverse-limit', '--verify'],
  ['native/tools/current-sector-movement-oracle.cjs', '--verify'],
  ['native/tools/current-sector-collision-oracle.cjs', '--verify', '--negative-controls'],
  ['tests/SkillFlightChecks/tools/current-skill-flight-oracle.cjs', '--verify'],
  [
    'native/tools/verify-station-recording.cjs',
    !process.env.QUB3_ORACLE_SOURCE || process.env.QUB3_ORACLE_SOURCE === 'current-v32.5-3'
      ? 'native/fixtures/recorded-station-v325-3.json'
      : 'native/fixtures/recorded-station-v325.json',
  ],
]) {
  const run = spawnSync(process.execPath, args, { cwd: root, stdio: 'inherit' });
  assert.equal(run.status, 0, args.join(' '));
}
console.log(
  'PASS independently re-executed v325 fixtures, all prior movement/skill inputs and hull/skin coverage; historical files untouched',
);
