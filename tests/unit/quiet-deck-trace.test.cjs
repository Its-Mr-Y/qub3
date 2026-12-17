'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs'),
  path = require('node:path');
const T = require('three');
const fixture = name => require(fs.existsSync(path.join(__dirname, name)) ? './' + name : '../fixtures/' + name);
const { loadShared, instrument } = fixture('quiet-deck-trace.cjs');
const { checkParkedSteps } = fixture('quiet-deck-checks.cjs');
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
function setup(transform) {
  const steps = [];
  const { S } = loadShared(T, path.resolve('shared.js'), step => steps.push(step), transform);
  const disc = Array.from({ length: S.HUB_DISCS.length }, (_, i) => ({ i, v: S.hubDiscVel(i) })).sort(
    (a, b) => Math.hypot(b.v.x, b.v.z) - Math.hypot(a.v.x, a.v.z),
  )[0].i;
  const d = S.hubDiscPos(disc);
  const s = S.newShip({ id: 11, lo: S.DEFLO, hub: true });
  S.spawnAt(s, () => 0.5);
  s.q.identity();
  s.park = 1;
  s.dockDiscIdx = disc;
  s.dockOffX = 80;
  s.dockOffZ = 70;
  s.pos.set(d.x + 80, d.y + S.landingHeight(s.lo) + 15, d.z + 70);
  const command = {
    yaw: 1,
    pitch: 1,
    roll: 1,
    strafe: 1,
    lift: 1,
    boost: true,
    brake: false,
    engineOff: true,
    gearDown: true,
  };
  const step = world => {
    s.ack = (s.ack || 0) + 1;
    s.thr = 1;
    S.fly(s, S.STEP, command, world);
    return steps.at(-1);
  };
  const ack = sample => ({ ack: sample.ack, sp: sample.sp, p: sample.after.p });
  const check = () => checkParkedSteps(S, steps, ack(steps[0]), ack(steps.at(-1)), s.id, disc);
  return { S, s, disc, step, steps, check };
}
test('real Date.now moving decks and batched inputs satisfy exact per-step anchor/settling checks', async () => {
  const f = setup();
  const first = f.step();
  await sleep(40);
  for (let n = 0; n < 60; n++) f.step();
  const result = f.check();
  assert.equal(result.steps, 61);
  assert.equal(result.boosted, 61);
  assert.ok(f.steps.at(-1).deckClock > first.deckClock, 'Wall clock and deck motion are not frozen');
  assert.ok(Math.hypot(f.steps.at(-1).deck.x - first.deck.x, f.steps.at(-1).deck.z - first.deck.z) > 0.01);
  // No minimum wall-time per ack: fast batches may share a millisecond, while
  // a heavily loaded runner may cross one between every real input.
});
test('an explicit server Hub clock overrides wall time and pins the observed deck basis', () => {
  const f = setup();
  const hubSeconds = f.S.hubClockSeconds() + 42;
  const step = f.step({ hubSeconds });
  assert.equal(step.worldHubClockMs, hubSeconds * 1000);
  assert.equal(step.deckClock, hubSeconds * 1000);
  assert.ok(Math.abs(step.deckClock - Date.now()) > 10000, 'The supplied clock is distinct from wall time');
  checkParkedSteps(
    f.S,
    [step],
    { ack: step.ack, sp: step.sp, p: step.after.p },
    { ack: step.ack, sp: step.sp, p: step.after.p },
    f.s.id,
    f.disc,
    true,
  );
});
test('stale snapshot clock alone creates a false >0.5m anchor failure with unchanged real anchors', async () => {
  const f = setup(),
    first = f.step();
  await sleep(300);
  f.step();
  // Acks can be consecutive even with a long wall-clock gap. More commands may
  // then be processed together; the real per-input deck basis is still required.
  for (let n = 0; n < 40; n++) f.step();
  f.check();
  const last = f.steps.at(-1),
    stale = f.S.hubDiscPos(first.deck.index, first.deckClock / 1000);
  const wrongOffset = [last.after.p[0] - stale.x, last.after.p[2] - stale.z];
  const error = Math.hypot(wrongOffset[0] - first.before.anchor[0], wrongOffset[1] - first.before.anchor[1]);
  assert.ok(error > 0.5, 'Old snapshot-time estimator must demonstrate the false movement');
  assert.deepEqual(last.after.anchor, first.before.anchor);
  console.log(
    'SYNTHETIC real-clock stale snapshot evidence',
    JSON.stringify({
      elapsedMs: last.deckClock - first.deckClock,
      ackDelta: last.ack - first.ack,
      falseAnchorMovement: error,
    }),
  );
});
test('intentional throttle/boost movement and anchor drift negative controls fail without relaxed tolerances', () => {
  for (const transform of [
    source =>
      source
        .replace('s.park = 1;\n      s.thr = 0;', 'const erroneousThrottle = s.thr; s.park = 1;\n      s.thr = 0;')
        .replace('s.pos.x = dock.x + s.dockOffX;', 's.pos.x = dock.x + s.dockOffX + erroneousThrottle;'),
    source => source.replace('s.pos.x = dock.x + s.dockOffX;', 's.pos.x = dock.x + s.dockOffX + (c.boost ? 1 : 0);'),
    source =>
      source.replace('s.pos.x = dock.x + s.dockOffX;', 's.dockOffX += c.boost ? 1 : 0; s.pos.x = dock.x + s.dockOffX;'),
    source =>
      source.replace(
        's.pos.y = lerp(s.pos.y, dock.y + landingHeight(s.lo), settle);',
        's.pos.y = lerp(s.pos.y, dock.y + landingHeight(s.lo), settle) + (c.boost ? 1 : 0);',
      ),
  ]) {
    const f = setup(transform);
    f.step();
    f.step();
    assert.ok(
      f.steps.every(step => step.command.throttle === 1 && step.command.boost),
      'Actual nonzero throttle/boost commands reach real shared flight',
    );
    assert.throws(f.check, /original moving berth|anchor must not drift|moving-deck settling/);
  }
});
test('omitted steps, changed clocks and mismatched acknowledgement positions fail closed', () => {
  const f = setup();
  for (let n = 0; n < 8; n++) f.step();
  f.check();
  const step = f.steps[3];
  f.steps.splice(3, 1);
  assert.throws(f.check, /omitted or coalesced/);
  f.steps.splice(3, 0, step);
  step.deckClock -= 500;
  step.clocks.push(step.deckClock);
  assert.throws(f.check, /clock and captured basis/);
  step.deckClock += 500;
  const ack = x => ({ ack: x.ack, sp: x.sp, p: [...x.after.p] });
  const before = ack(f.steps[0]),
    after = ack(f.steps.at(-1));
  after.p[0] += 0.6;
  assert.throws(() => checkParkedSteps(f.S, f.steps, before, after, f.s.id, f.disc), /After acknowledgement matches/);
});
test('observation sites fail closed if shared source no longer matches; source file is never edited', () => {
  const source = fs.readFileSync('shared.js', 'utf8');
  assert.throws(
    () => instrument(source.replace('const relVx = dock ?', 'const renamed = dock ?')),
    /Exact shared physics observation site/,
  );
  setup().step();
  assert.equal(fs.readFileSync('shared.js', 'utf8'), source);
});
test('fixture preload sends source hash and exact command/ack samples over child IPC without a server', async () => {
  const { fork } = require('node:child_process');
  const source = `
    const S = require('./shared.js')(require('three'));
    const s = S.newShip({ id: 21, lo: S.DEFLO, hub: true });
    S.spawnAt(s, () => 0.5); s.human = {}; s.q.identity();
    const d = S.hubDiscPos(0);
    s.park = 1; s.dockDiscIdx = 0; s.dockOffX = 80; s.dockOffZ = 70;
    s.pos.set(d.x + 80, d.y + S.landingHeight(s.lo) + 10, d.z + 70);
    for (let ack = 1; ack <= 4; ack++) {
      s.ack = ack; s.thr = 1;
      S.fly(s, S.STEP, { yaw: 0, pitch: 0, roll: 0, strafe: 0, lift: 0, boost: true, engineOff: true, gearDown: true });
    }
    process.disconnect();
  `;
  const child = fork('-e', [source], {
    cwd: path.resolve('.'),
    execArgv: [
      '--require',
      require.resolve(
        fs.existsSync(path.join(__dirname, 'quiet-deck-trace.cjs'))
          ? './quiet-deck-trace.cjs'
          : '../fixtures/quiet-deck-trace.cjs',
      ),
    ],
    env: { ...process.env, QUB3_TEST: '1', QUB3_QUIET_DECK_TRACE: '1' },
    stdio: ['ignore', 'pipe', 'pipe', 'ipc'],
  });
  const messages = [];
  let errors = '';
  child.on('message', m => messages.push(m));
  child.stderr.on('data', b => (errors += b));
  const code = await new Promise((resolve, reject) => {
    child.once('error', reject);
    child.once('exit', resolve);
  });
  assert.equal(code, 0, errors);
  const steps = messages.filter(m => m.type === 'quiet-deck-step');
  const crypto = require('node:crypto');
  assert.equal(
    messages.find(m => m.type === 'quiet-deck-source').sourceSha256,
    crypto.createHash('sha256').update(fs.readFileSync('shared.js')).digest('hex'),
  );
  assert.deepEqual(
    steps.map(s => s.ack),
    [1, 2, 3, 4],
  );
  assert.ok(steps.every(s => s.command.throttle === 1 && s.command.boost && s.deckClock && s.after.park));
  const S = require(path.resolve('shared.js'))(T);
  const ack = sample => ({ ack: sample.ack, sp: sample.sp, p: sample.after.p });
  checkParkedSteps(S, steps, ack(steps[0]), ack(steps.at(-1)), 21);
});
