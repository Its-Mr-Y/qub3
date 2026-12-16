'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const parent = require('../fixtures/recorded-station-v325.json');
const current = require('../fixtures/recorded-station-v325-3.json');
const { HAUL_K } = require('../../shared.js')(require('three'));

// Both recordings come from station-integration.cjs with QUB3_STATION_TRACE.
// The moving deck changes the actual haul. Check both real results independently
// and compare every other field, including reconnects and order references.
function verify(frames) {
  assert.equal(frames.length, 154);
  const before = parent.frames;
  for (const [trace, km, xp] of [
    [before, 5, 7],
    [frames, 8, 10],
  ]) {
    assert.equal(Math.round(km * HAUL_K), xp);
    assert.equal(
      trace[26].message.msg,
      `Unloaded 15 Ferrite, 2 Scrap into your vault: +${xp} Hauling XP (${km.toFixed(1)} item-km) · Receipt on flight deck.`,
    );
    assert.deepEqual(trace[27].message.receipt, { items: { ferrite: 15, scrap: 2 }, xp });
  }
  // Validate the two independently generated pilots and Exchange orders as
  // one-to-one mappings. References must still point to the same entities.
  const ids = new Map();
  function pair(a, b) {
    assert.equal(typeof b, typeof a);
    if (ids.has(a)) assert.equal(b, ids.get(a));
    else {
      assert(![...ids.values()].includes(b));
      ids.set(a, b);
    }
  }
  function compare(a, b, key, type, index) {
    if (a && typeof a === 'object') {
      assert.deepEqual(Object.keys(b), Object.keys(a), key);
      for (const k of Object.keys(a)) compare(a[k], b[k], key + '.' + k, type, index);
      return;
    }
    // Both versions of these two fields were checked against exact values above.
    if ((index === 26 && key === '.message.msg') || (index === 27 && key === '.message.receipt.xp')) return;
    if (type === 'welcome' && ['.message.pid', '.message.b'].includes(key)) return pair(a, b);
    if (type === 'orderBook' && /^\.message\.rows\.0\.(id|until)$/.test(key)) return pair(a, b);
    if (type === 'postOrder' && key === '.message.id') return assert.equal(b, ids.get(a));
    if (a === 7 && /^\.message\.(prof\.)?skills\.hauling$/.test(key)) return assert.equal(b, 10);
    assert.equal(b, a, key);
  }
  for (const [i, frame] of before.entries()) compare(frame, frames[i], '', frame.message.t, i);
}

test('station recording retains all 154 frames, transaction semantics and actual unload totals', () => {
  verify(current.frames);
});

test('station recording rejects receipt, reconnect, exchange and coverage drift', () => {
  for (const change of [
    f => f[27].message.receipt.xp++,
    f => f[27].message.receipt.items.ferrite--,
    f => f[147].message.prof.skills.hauling--,
    f => (f[147].message.pid = f[149].message.pid),
    f => (f[76].message.id = f[58].message.id),
    f => f[57].message.rows[0].price++,
    f => f.pop(),
  ]) {
    const frames = structuredClone(current.frames);
    change(frames);
    assert.throws(() => verify(frames), assert.AssertionError);
  }
});
