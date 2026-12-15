'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const protocol = require('../../native-protocol.cjs');
const source = fs.readFileSync(require('node:path').join(__dirname, '../../public/_partB.js'), 'utf8');
const server = fs.readFileSync(require('node:path').join(__dirname, '../../server.js'), 'utf8');
const tutorial = source.slice(source.indexOf('const tutKey ='), source.indexOf('function startTutorial()'));
const ctx = {
  PAD: { active: false },
  BP: {},
  BK: { thrUp: 'thrUp', brake: 'brake', fire1: 'fire1', skill: 'skill' },
  keyName: a => '[' + a + ']',
  SKILLS: { overcharge: { name: 'Overcharge', blurb: 'Test blurb' } },
  SHIPSKILL: { fighter: 'overcharge' },
  P: null,
  esc: x => x,
};
const steps = vm.runInNewContext(tutorial + '\nTUT_STEPS', ctx);
assert.equal(
  Number(fs.readFileSync(require('node:path').join(__dirname, '../../shared.js'), 'utf8').match(/ARENA = (\d+)/)[1]),
  1000,
);
const tdef = vm.runInNewContext(
  server.slice(server.indexOf('const TUT ='), server.indexOf('// line-ups bots')) + '\nTUT',
  {},
);
function vector(x, y, z) {
  return {
    x,
    y,
    z,
    multiplyScalar(n) {
      this.x *= n;
      this.y *= n;
      this.z *= n;
      return this;
    },
  };
}
const p = n => ({ name: 'qub3-native', major: 1, minor: n });
test('execute original five-step browser source and authoritative server minimum', () => {
  assert.equal(steps.length, 5);
  assert.deepEqual(
    Array.from(steps, s => s.t),
    [
      'Take your first flight',
      'Stop where you want',
      'Take down a drone',
      'Use your ship skill',
      'Ready for your first outing',
    ],
  );
  assert.match(steps[0].p(), /\[thrUp\]/);
  assert.equal(steps[0].mark(vector(0, 0, -1)).z, -160);
  assert.equal(steps[1].brake, true);
  assert.match(steps[1].p(), /\[brake\]/);
  assert.equal(steps[2].kills, 1);
  assert.match(steps[2].p(), /\[fire1\]/);
  assert.equal(steps[3].use, 2);
  assert.match(steps[3].p(), /Overcharge/);
  assert.equal(steps[4].done, true);
  assert.equal(tdef.min, 0);
  assert.equal(tdef.time, 900);
  assert.equal(tdef.kill, 0);
  assert.match(server, /!c\.match \|\| !c\.match\.tut \|\| Date\.now\(\) - c\.match\.tutAt < TUT\.min \* 1000/);
  assert.doesNotMatch(
    server.slice(server.indexOf("if (m.t === 'tutdone')"), server.indexOf("if (['queue'")),
    /\.kills\s*>=|\.step\s*>=/,
  );
});
test('tutorial 1.12 requires all real 7–11 inherited features and legacy guards', () => {
  for (let minor = 0; minor <= 13; minor++) {
    const result = protocol.negotiate(p(minor), true).protocol;
    assert.equal(result.minor, Math.min(minor, 13));
    assert.equal(result.features.includes('tutorial-intent'), minor >= 12);
    assert.equal(protocol.allows(result, 'tutorial'), minor >= 12);
    assert.equal(protocol.allows(result, 'tutdone'), minor >= 12);
    assert.equal(protocol.allows(result, 'tutoffer'), minor >= 12);
    assert.equal(result.features.includes('mining-intent'), minor >= 7);
    for (const [version, feature] of [
      [8, 'sector-social'],
      [9, 'competitive-match'],
      [10, 'salvage-intent'],
      [11, 'race-intent'],
    ])
      assert.equal(result.features.includes(feature), minor >= version);
  }
  assert.equal(protocol.negotiate(undefined, true).legacy, true);
  assert.equal(protocol.negotiate(p(12), false).error, 'Native preview is disabled on this server.');
  assert.equal(protocol.tutorial({ minor: 12, features: [] }), false);
  for (const feature of ['sector-social', 'competitive-match', 'salvage-intent', 'race-intent', 'tutorial-intent']) {
    const incomplete = { ...protocol.negotiate(p(12), true).protocol };
    incomplete.features = incomplete.features.filter(f => f !== feature);
    assert.equal(protocol.tutorial(incomplete), false, `missing ${feature}`);
    assert.equal(protocol.allows(incomplete, 'tutdone'), false, `no implicit ${feature}`);
  }
  assert.equal(protocol.allows({ minor: 12, features: [] }, 'tutdone'), false);
});
test('native tutorial world uses source empty arena, never fake Hub', () => {
  const M = { id: 91, mode: 'tut', tut: true, rocks: [], ships: [], sector: undefined };
  const S = { ARENA: 1000, AST_V: 1.5, RING: { R: 81, r: 13 } };
  const messages = Array.from(protocol.world(S, M, protocol.negotiate(p(12), true).protocol));
  assert.equal(messages.length, 2);
  assert.deepEqual(messages[0], {
    t: 'nw',
    begin: true,
    mid: 91,
    mode: 'tut',
    tutorial: true,
    bodyCount: 0,
    voxelIntegers: 0,
    clouds: [],
    bound: 1000,
    voxelSize: 1.5,
    torus: S.RING,
    gates: [],
  });
  assert.deepEqual(messages[1], { t: 'nw', mid: 91, end: true });
  assert.equal('sector' in messages[0], false);
  assert.equal('panorama' in messages[0], false);
  assert.throws(
    () => Array.from(protocol.world(S, { ...M, tut: false }, protocol.negotiate(p(12), true).protocol)),
    /Unknown native sector/,
  );
});
