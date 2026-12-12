'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const T = require('three');
const S = require('../../shared.js')(T);
const source = fs.readFileSync(path.join(__dirname, '../../server.js'), 'utf8');
const start = source.indexOf("      if (this.ffa && why !== 'gate' && why !== 'dead' && s.alive) {");
const end = source.indexOf('      // v29: leaving the Drift', start);
assert.ok(start >= 0 && end > start, 'extract actual Black Rim ghost transition');
const branch = source.slice(start, end);
const ZERO = { yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: false, brake: true, thr: 0, stop: true };
function simulate(native, removeFix = false, existingSkill) {
  const c = { native };
  const b = S.newShip({
    id: 2,
    name: 'Synthetic ghost',
    team: 102,
    tok: 'synthetic',
    lo: S.cleanLo({ hull: 'interceptor', wep: 'laser', wep2: 'laser', shd: 'adaptive' }),
    human: c,
    rating: 1000,
  });
  const target = S.newShip({
    id: 3,
    name: 'Synthetic target',
    team: 1,
    lo: S.cleanLo({ hull: 'fighter' }),
    human: null,
    rating: 1000,
    skill: S.skillOf(1000),
  });
  S.spawnAt(b, () => 0.5, { p: [0, 0, 2000], look: [0, 0, -1], spread: 0 });
  S.spawnAt(target, () => 0.5, { p: [0, 0, 1000], look: [0, 0, -1], spread: 0 });
  if (existingSkill !== undefined) b.skill = existingSkill;
  const profile = { cargo: { ferrite: 15 }, credits: 451, vault: { ore: 3 } };
  const before = JSON.stringify(profile);
  const code = removeFix
    ? branch.replace('if (c.native && !Number.isFinite(s.skill)) s.skill = S.skillOf(s.rating);', '')
    : branch;
  if (removeFix) assert.notEqual(code, branch, 'negative control removes exact accepted initialization');
  vm.runInNewContext('(function(c,s,p,why){' + code + '})', {
    S,
    Number,
    GHOST_T: 60,
    v3: v => v.toArray(),
    save() {},
    log() {},
  }).call({ ffa: true, sector: 'rim', ev: [] }, c, b, profile, 'disconnect');
  assert.equal(b.ghost, 60);
  assert.equal(b.human, null);
  delete profile.loc; // Existing original source saves location; economy/progression must remain identical.
  assert.equal(JSON.stringify(profile), before);
  const initialSkill = b.skill;
  const M = { t: 1, ships: [b, target], rocks: [], bound: 3300, mined: new Map() };
  // Execute original two movement paths, not a shadow controller or a no-motion substitution.
  S.fly(b, S.STEP, ZERO);
  const command = S.botThink(b, S.STEP, M);
  S.fly(b, S.STEP, command);
  return { initialSkill, finite: [...b.pos.toArray(), ...b.vel.toArray(), ...b.q.toArray()].every(Number.isFinite) };
}
test('native original ghost AI gets the ordinary server rating skill and retains finite motion', () => {
  for (const minor of [0, 1, 2, 3]) {
    const r = simulate({ minor });
    assert.equal(r.initialSkill, S.skillOf(1000));
    assert.equal(r.finite, true);
  }
});
test('existing finite native AI skill is preserved', () => {
  assert.equal(simulate({ minor: 3 }, false, 0.4).initialSkill, 0.4);
});
test('negative control reproduces original missing-skill null wire transforms', () => {
  const r = simulate({ minor: 3 }, true);
  assert.equal(r.initialSkill, undefined);
  assert.equal(r.finite, false);
});
test('legacy browser transition stays unchanged rather than silently fixing all gameplay', () => {
  const r = simulate(null);
  assert.equal(r.initialSkill, undefined);
  assert.equal(r.finite, false); // Known original bug is separately disclosed, not called browser parity success.
});
