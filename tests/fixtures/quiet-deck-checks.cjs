'use strict';
const assert = require('node:assert/strict');
const distance = (a, b) => Math.hypot(...a.map((v, i) => v - b[i]));
function checkParkedSteps(S, steps, before, after, id, expectedDisc = 0, requireWorldClock = false) {
  assert.ok(steps.length > 0, 'Exact acknowledged flight steps must be captured');
  assert.equal(after.sp, before.sp, 'Acknowledgements belong to the same spawn');
  assert.equal(steps[0].ack, before.ack);
  assert.equal(steps.at(-1).ack, after.ack);
  const anchor = steps[0].before.anchor;
  let previous = null,
    expectedY = steps[0].before.p[1],
    boosted = 0;
  for (const step of steps) {
    assert.equal(step.id, id);
    assert.equal(step.sp, before.sp, 'No respawn during parked controls');
    if (previous) assert.equal(step.ack, previous.ack + 1, 'No omitted or coalesced physics steps');
    assert.equal(step.dt, S.STEP);
    assert.equal(step.deck.index, expectedDisc, 'Every step stays on the explicitly requested disc');
    assert.equal(step.command.engineOff, true);
    assert.equal(step.command.gearDown, true);
    assert.ok(Number.isFinite(step.deckClock), 'Capture the exact Hub clock used for this deck');
    assert.ok(step.clocks.includes(step.deckClock));
    if (requireWorldClock) assert.ok(Number.isFinite(step.worldHubClockMs), 'Server provides an explicit Hub clock');
    if (Number.isFinite(step.worldHubClockMs))
      assert.ok(Math.abs(step.deckClock - step.worldHubClockMs) < 1e-5, 'Flight uses the supplied server Hub clock');
    const d = S.hubDiscPos(step.deck.index, step.deckClock / 1000);
    assert.ok(
      distance([d.x, d.y, d.z], [step.deck.x, step.deck.y, step.deck.z]) < 1e-7,
      'Exact deck clock and captured basis agree',
    );
    assert.equal(step.before.disc, step.deck.index);
    assert.equal(step.after.disc, step.deck.index);
    assert.ok(step.before.park && step.after.park && step.after.eo && step.after.gd, 'Real parked engine-off flight');
    assert.equal(step.dock.index, step.deck.index);
    assert.ok(distance([step.dock.x, step.dock.y, step.dock.z], [d.x, d.y, d.z]) < 1e-7);
    assert.ok(
      distance(step.before.anchor, anchor) < 0.5 && distance(step.after.anchor, anchor) < 0.5,
      'Parked anchor must not drift under throttle/boost',
    );
    const offset = [step.after.p[0] - d.x, step.after.p[2] - d.z];
    assert.ok(distance(offset, anchor) < 0.5, 'Actual X/Z position must stay on its original moving berth');
    if (previous)
      assert.ok(distance(step.before.p, previous.after.p) < 0.5, 'No unexplained motion between input steps');
    expectedY += (d.y + S.landingHeight({ hull: 'fighter' }) - expectedY) * (1 - Math.exp(-step.dt * 4));
    assert.ok(
      Math.abs(step.after.p[1] - expectedY) < 0.5,
      'Every real step follows moving-deck settling, not throttle',
    );
    assert.equal(step.after.thr, 0);
    assert.equal(step.after.boosting, false);
    if (step.command.boost) boosted++;
    previous = step;
  }
  assert.ok(boosted > 0, 'Held boost must reach authoritative flight inputs');
  assert.ok(distance(before.p, steps[0].after.p) < 0.01, 'Before acknowledgement matches actual flight output');
  assert.ok(distance(after.p, steps.at(-1).after.p) < 0.01, 'After acknowledgement matches actual flight output');
  return {
    steps: steps.length,
    boosted,
    firstClock: steps[0].deckClock,
    lastClock: steps.at(-1).deckClock,
    firstAck: before.ack,
    lastAck: after.ack,
    anchor,
  };
}
module.exports = { checkParkedSteps };
