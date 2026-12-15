const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const NATIVE = require('./native-protocol.cjs');
const source = fs.readFileSync('server.js', 'utf8');
const handshake = minor => NATIVE.negotiate({ name: NATIVE.NAME, major: NATIVE.MAJOR, minor }, true).protocol;

test('1.13 trial needs explicit negotiated native preview and inherited capabilities', () => {
  assert.equal(NATIVE.MINOR, 13);
  assert.deepEqual(NATIVE.negotiate(undefined, false), { legacy: true });
  assert.ok(NATIVE.negotiate({ name: NATIVE.NAME, major: 1, minor: 13 }, false).error);
  const old = handshake(12),
    current = handshake(13);
  assert.deepEqual(current.features.slice(0, old.features.length), old.features);
  assert.deepEqual(current.features.slice(-1), ['ship-trial']);
  assert.equal(NATIVE.allows(old, 'trial'), false);
  assert.equal(NATIVE.allows(current, 'trial'), true);
  assert.equal(NATIVE.allows(current, 'practice'), true);
  assert.equal(NATIVE.allows(current, 'tutorial'), true);
  assert.equal(NATIVE.allows(current, 'hack'), true);
  assert.equal(NATIVE.inputMask(current), NATIVE.inputMask(old));
  for (const feature of ['ship-trial', 'tutorial-intent', 'competitive-match', 'sector-social', 'account-cookie'])
    assert.equal(
      NATIVE.allows({ ...current, features: current.features.filter(f => f !== feature) }, 'trial'),
      false,
      feature,
    );
  assert.equal(NATIVE.allows({ ...current, minor: 12 }, 'trial'), false);
  assert.equal(NATIVE.allows({ ...old, minor: 13 }, 'trial'), false);
  assert.equal(NATIVE.allows({ minor: 13, features: ['ship-trial'] }, 'trial'), false);
  assert.equal(NATIVE.allows(handshake(130), 'trial'), true, 'future request caps at supported minor');
  assert.equal(handshake(130).minor, 13);
  for (const malformed of [
    null,
    {},
    { name: NATIVE.NAME, major: 1, minor: 13.5 },
    { name: NATIVE.NAME, major: 2, minor: 13 },
  ])
    assert.ok(NATIVE.negotiate(malformed, true).error);
});

test('trial verb accepts only a catalog hull on an eligible protocol', () => {
  const current = handshake(13);
  for (const hull of ['fighter', 'interceptor', 'frigate'])
    assert.equal(NATIVE.trialAction(current, { t: 'trial', hull }), true, hull);
  for (const bad of [
    null,
    [],
    { t: 'trial' },
    { t: 'trial', hull: 'fighter ' },
    { t: 'trial', hull: 'destroyer' },
    { t: 'trial', hull: 7 },
    { t: 'practice', hull: 'fighter' },
  ])
    assert.equal(!!NATIVE.trialAction(current, bad), false, JSON.stringify(bad));
  assert.equal(NATIVE.trialAction(handshake(12), { t: 'trial', hull: 'fighter' }), false);
});

// Execute the actual native gate, flightBlock, and original browser trial branch
// without sockets, accounts, profile saves, or simulated reward rules.
const begin = source.indexOf('  // Additive native capabilities only. Combat 1.4');
const end = source.indexOf("  if (m.t === 'queue' && m.mode === 'solo')", begin);
assert.ok(begin > 0 && end > begin);
const admissions = [];
const notes = [];
const context = {
  NATIVE,
  send(c, frame) {
    notes.push(frame);
  },
  pubProf() {
    return {};
  },
  flightBlock(c) {
    return c.block || null;
  },
  inMatch(c) {
    return !!c.inMatch;
  },
  inDrift(c) {
    return !!c.inDrift;
  },
  ready(c) {
    c.readied = true;
  },
  Match: class {
    constructor(humans, opts) {
      admissions.push({ humans, opts });
    }
  },
};
const run = vm.runInNewContext(`(function(c,m) { ${source.slice(begin, end)} })`, context);
function request(protocol, hull, overrides = {}) {
  const c = { prof: { lo: { hull: 'fighter' } }, native: protocol, ...overrides };
  const before = admissions.length;
  run(c, { t: 'trial', hull });
  return { c, admitted: admissions.length > before, trial: admissions.at(-1), note: notes.at(-1) };
}
test('real handler admits only negotiated trial and uses original private practice constructor', () => {
  const current = handshake(13);
  const accepted = request(current, 'frigate');
  assert.equal(accepted.admitted, true);
  assert.equal(accepted.c.readied, true);
  assert.equal(accepted.trial.humans.length, 1);
  assert.equal(accepted.trial.humans[0], accepted.c);
  assert.equal(accepted.trial.opts.mode, 'tdm');
  assert.equal(accepted.trial.opts.practice, true);
  assert.equal(accepted.trial.opts.trial, 'frigate');
  assert.equal(request(null, 'interceptor').admitted, true, 'legacy browser trial is unchanged');
  for (const old of [0, 8, 9, 11, 12]) assert.equal(request(handshake(old), 'fighter').admitted, false, `minor ${old}`);
  assert.equal(
    request({ ...current, features: current.features.filter(f => f !== 'ship-trial') }, 'fighter').admitted,
    false,
  );
  for (const bad of [undefined, 5, null, 'DREADNOUGHT', 'fighter '])
    assert.equal(request(current, bad).admitted, false, String(bad));
});
test('real handler retains original match, sector, party and flight restrictions', () => {
  const current = handshake(13);
  for (const blocked of [
    { block: 'Finish current flight first.' },
    { inMatch: true },
    { inDrift: true },
    { party: { members: new Set([1, 2]) } },
  ]) {
    const { c, admitted } = request(current, 'fighter', blocked);
    assert.equal(admitted, false, JSON.stringify(Object.keys(blocked)));
    assert.equal(c.readied, undefined);
  }
  assert.equal(request(current, 'fighter', { party: { members: new Set([1]) } }).admitted, true);
  assert.match(source, /this\.trial\s*\?\s*S\.cleanLo\(\{[^}]*hull: this\.trial[^}]*wep: 'laser'/);
  assert.match(source, /if \(!this\.practice\)\s*\{[\s\S]*?applyResult/);
  assert.match(source, /this\.trial \|\| this\.mode === 'duel' \|\| this\.forfeit\s*\? 0/);
});
