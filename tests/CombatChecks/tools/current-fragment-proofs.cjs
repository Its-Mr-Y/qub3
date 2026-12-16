'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { hash, between } = require('./current-receipt.cjs');
const root = process.env.QUB3_SOURCE || path.resolve(__dirname, '../../..');
const receipt = require('./current-review-v325.json');
const N = require(path.join(root, 'native-protocol.cjs'));
const T = require(require.resolve('three', { paths: [root] }));
const S = require(path.join(root, 'shared.js'))(T);
const server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const protocol = fs.readFileSync(path.join(root, 'native-protocol.cjs'), 'utf8');

test('each protocol fragment keeps retained authorization/mask/negotiation bodies, with explicit additive publication semantics', () => {
  for (const [name, witness] of Object.entries(receipt.retainedFunctionWitnesses)) {
    const text = witness.file === 'server.js' ? server : protocol;
    assert.equal(hash(between(text, witness.start, witness.end)), witness.sha256, 'retained function drift: ' + name);
  }
  const p = N.negotiate({ name: N.NAME, major: 1, minor: 13 }, true).protocol;
  for (const frame of [
    { t: 'bio_state', buff: { name: 'active', expiresAt: 123 } },
    { t: 's', buff: null },
    { t: 'bio_state' },
    { t: 'bio_state', buff: false },
  ]) {
    assert.equal(N.bioPublication(p, frame), frame, 'only native bio_state buff:null may change');
  }
  const frame = { t: 'bio_state', buff: null, plots: [{ id: 1 }], note: 'synthetic' };
  const before = JSON.stringify(frame),
    adapted = N.bioPublication(p, frame);
  assert.deepEqual(adapted, { t: 'bio_state', plots: frame.plots, note: 'synthetic' });
  assert.equal(N.bioPublication(null, frame), frame);
  assert.equal(JSON.stringify(frame), before, 'publication cannot mutate shared/browser frame');
  const ordinary = { lo: { ...S.DEFLO, hull: 'fighter' }, up: {}, human: false, st: { hp: 321, sh: 123 } };
  const range = { ...ordinary, id: 81, rangeHome: new T.Vector3(), st: { hp: 321, sh: 123 } };
  const snapshot = { t: 's', s: [[81, ...Array(21).fill(0)]] };
  const noRng = Math.random;
  try {
    Math.random = () => {
      throw Error('presentation must not consume gameplay RNG');
    };
    const result = N.actorSnapshot(snapshot, [range], p, S);
    assert.equal(result.s[0][22].visualHp, 321, 'range drone uses authoritative denominator');
    assert.equal(result.s[0][22].hp, 321);
    assert.equal(result.s[0][22].sh, 123);
    assert.equal(snapshot.s[0].length, 22);
    for (const minor of [0, 1, 2])
      assert.equal(
        N.actorSnapshot(snapshot, [range], N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol, S),
        snapshot,
      );
  } finally {
    Math.random = noRng;
  }
});

test('client version addition is exact retained v32.4/current v32.5 overlap, not a future admission waiver', () => {
  for (const required of ['v32.4', 'v32.5', 'v32.6'])
    for (const retained of ['', 'v32.3', 'v32.4', 'v32.5'])
      for (const client of ['', null, 324, 'v32.3', 'v32.4', 'v32.5', 'v32.6', 'v32.4-dev']) {
        const expected = client === required || (required === 'v32.5' && retained === 'v32.4' && client === 'v32.4');
        assert.equal(
          N.clientVersionAllowed(client, required, retained),
          expected,
          JSON.stringify({ required, retained, client }),
        );
      }
});

const deadStart = server.indexOf(
  '      if (!s.alive) {',
  server.indexOf('        this.worldStep(s, dt);\n        continue;'),
);
const deadEnd = server.indexOf('      if (!s.human && s.ghost > 0)', deadStart);
assert(deadStart > 0 && deadEnd > deadStart);
const deadArm = server.slice(deadStart, deadEnd);
function exerciseDead(source) {
  const fn = new Function('ships', 'dt', 'const out=[]; for(const s of ships){' + source + '} return out;');
  function run({
    range = false,
    distance = 100,
    pilotAlive = true,
    human = true,
    end = 0,
    homeDead = false,
    respawn = 0.05,
  } = {}) {
    const ship = { alive: false, respawn, rangeHome: range ? new T.Vector3() : null, homeDead };
    const pilot = { alive: pilotAlive, human: human ? {} : null, pos: new T.Vector3(distance, 0, 0) };
    let spawned = 0;
    const match = {
      ships: [ship, pilot],
      end,
      spawn: s => {
        assert.equal(s, ship);
        spawned++;
      },
    };
    const removed = fn.call(match, [ship], 0.1);
    return { ship, spawned, removed };
  }
  assert.equal(run().spawned, 1);
  assert.equal(run({ end: 1 }).spawned, 0);
  assert.equal(run({ respawn: 0.5 }).ship.respawn, 0.4);
  assert.equal(run({ respawn: 0.5 }).spawned, 0);
  assert.equal(run({ homeDead: true }).removed.length, 1);
  assert.equal(run({ homeDead: true }).spawned, 0);
  const delayed = run({ range: true, distance: 89.999 });
  assert.equal(delayed.spawned, 0);
  assert.equal(delayed.ship.respawn, 1);
  assert.equal(run({ range: true, distance: 90 }).spawned, 1, 'exact 90 m is outside protected bubble');
  assert.equal(run({ range: true, distance: 1, pilotAlive: false }).spawned, 1);
  assert.equal(run({ range: true, distance: 1, human: false }).spawned, 1);
  assert.equal(run({ distance: 1 }).spawned, 1, 'ordinary respawn unchanged near a human');
}
test('actual complete dead-ship tick arm preserves ordinary respawn and delays only occupied range homes', () => {
  exerciseDead(deadArm);
  assert(deadArm.includes('< 90 ** 2'));
  assert.throws(() => exerciseDead(deadArm.replace('< 90 ** 2', '<= 90 ** 2')), 'boundary mutant');
  assert.throws(() => exerciseDead(deadArm.replace('s.respawn = 1;', 's.respawn = 2;')), 'delay mutant');
});

test('actual respawn assignment and frame block preserve released timers and event-before-snapshot ordering', () => {
  const assignment = between(server, 's.respawn = s.human ? S.RESPAWN', ';') + ';';
  const set = new Function('s', 'S', 'Math', assignment);
  const human = { human: {} };
  set(human, S, {
    random: () => {
      throw Error('human respawn must not consume RNG');
    },
  });
  assert.equal(S.RESPAWN, 6);
  assert.equal(human.respawn, 6);
  for (const [rng, expected] of [
    [0, 15],
    [0.5, 20],
    [0.9, 24],
  ]) {
    const bot = {};
    set(bot, S, { random: () => rng });
    assert.equal(bot.respawn, expected);
  }
  const begin = server.indexOf('    if (this.ev.length) {', server.indexOf('      this.end -= dt;'));
  const end = server.indexOf('      this.sendSnap(sn);', begin) + '      this.sendSnap(sn);'.length;
  const block = server.slice(begin, end) + '\n}';
  assert(begin > 0 && end > begin);
  const run = new Function(block);
  for (const tick of [0, 1])
    for (const hasEvents of [false, true]) {
      const events = [];
      const match = {
        tick,
        ev: hasEvents ? ['synthetic'] : [],
        bcast: m => events.push(m.t),
        snap: () => {
          events.push('snap');
          return {};
        },
        sendSnap: () => events.push('send'),
      };
      run.call(match);
      assert.deepEqual(events, [...(hasEvents ? ['e'] : []), ...(tick === 1 ? ['snap', 'send'] : [])]);
      assert.deepEqual(match.ev, []);
    }
});
