'use strict';
// Run original shared.js plus native-protocol.cjs world generator in-process only.
// This is NOT a server, fixture service, authenticated session, or player run.
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../../..');
const T = require('three');
const S = require(path.join(root, 'shared.js'))(T);
const Native = require(path.join(root, 'native-protocol.cjs'));
const hub = S.SECTORS.hub;
const field = S.genField(hub.seed, hub);
const hulks = S.genHulks(hub.seed, hub, field);
const hubBodies = S.hubBodies();
if (hub.n !== 0 || field.length !== 0 || hulks.length !== hub.hulks || !hubBodies.length)
  throw Error('source Hub no-asteroid setup changed: stop rather than pin a guessed world');
const hubMatch = {
  id: 41,
  mode: 'hub',
  sector: 'hub',
  rocks: field.concat(hulks, hubBodies),
  clouds: S.genGasClouds('hub'),
  bound: hub.size,
  gates: hub.gates.map(g => ({ p: new T.Vector3(...g.p), to: g.to })),
};
const tutMatch = {
  id: 42,
  mode: 'tut',
  sector: undefined,
  tut: true,
  rocks: [],
  gates: [],
  clouds: [],
  bound: S.ARENA,
};
const protocol = {
  minor: 12,
  features: [
    'hub-flight',
    'account-cookie',
    'world-chunks',
    'ack-replay',
    'hub-docking',
    'hub-services',
    'sector-travel',
    'combat-fire',
    'skill-requests',
    'fishing-intent',
    'mining-intent',
    'sector-social',
    'competitive-match',
    'salvage-intent',
    'race-intent',
    'tutorial-intent',
  ],
};
const hubFrames = [...Native.world(S, hubMatch, protocol)];
const tutFrames = [...Native.world(S, tutMatch, protocol)];
if (
  hubFrames[0].bodyCount !== hubMatch.rocks.length ||
  hubFrames[0].bodyCount <= 0 ||
  hubFrames[0].voxelIntegers <= 0 ||
  !hubFrames.some(m => m.body && m.body.sourceKind === 'hulk') ||
  hubFrames.some(m => m.body && m.body.sourceKind === 'asteroid') ||
  tutFrames[0].bodyCount !== 0 ||
  tutFrames[0].voxelIntegers !== 0
)
  throw Error('source Hub/tutorial world did not match strict generated original world');
const result = {
  hub: hubFrames,
  tut: tutFrames,
  evidence: {
    originalSharedHubN: hub.n,
    originalGeneratedAsteroids: field.length,
    originalGeneratedHulks: hulks.length,
    originalFixedHubBodies: hubBodies.length,
    hubDeclaredBodies: hubFrames[0].bodyCount,
    hubDeclaredVoxels: hubFrames[0].voxelIntegers,
    originalTutorialBodies: tutFrames[0].bodyCount,
    originalTutorialVoxels: tutFrames[0].voxelIntegers,
    sourceMidHub: hubMatch.id,
    sourceMidTut: tutMatch.id,
    originalGenerationOnly: true,
    noServerOrNetwork: true,
  },
};
const output = process.argv[2];
if (!output) throw Error('explicit output path required');
fs.writeFileSync(output, JSON.stringify(result));
console.log(
  'original source Hub fields=0, hulks=' +
    hulks.length +
    ', fixed=' +
    hubBodies.length +
    ', published bodyCount=' +
    hubFrames[0].bodyCount +
    ', voxels=' +
    hubFrames[0].voxelIntegers +
    '; tutorial bodyCount=0; output=' +
    output,
);
