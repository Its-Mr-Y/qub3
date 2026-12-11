'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { Vector3 } = require('three');
const { nextWhaleAt, startWhale, stepWhale, whaleHitDistance, whaleContact, whaleSnapshot } = require('./hub-whale.js');
const t = Date.UTC(2026, 11, 11, 5);
const make = () => ({ sector: 'hub', ships: [] });
function pass(elapsed = 0) {
  const m = make();
  startWhale(m, t, elapsed);
  return m;
}
function pilot(m, p) {
  const s = { id: m.ships.length + 1, human: {}, alive: true, spawnN: 1, r: 6, st: { spd: 135 }, pos: p.clone() };
  m.ships.push(s);
  return s;
}
function at(w, forward, side = 0, up = 0) {
  return w.p
    .clone()
    .addScaledVector(w.dir, forward)
    .addScaledVector(new Vector3().crossVectors(w.dir, new Vector3(0, 1, 0)), side)
    .add(new Vector3(0, up, 0));
}
test('three reproducible and varied visits on every Eastern date including both DST changes', () => {
  const fmt = new Intl.DateTimeFormat('en-US', {
    timeZone: 'America/New_York',
    year: 'numeric',
    month: 'numeric',
    day: 'numeric',
  });
  const days = new Map();
  let now = Date.UTC(2026, 0, 1, 5);
  const end = Date.UTC(2027, 0, 1, 5);
  const offsets = new Set();
  for (let slot = nextWhaleAt(now); slot < end; slot = nextWhaleAt(slot + 1)) {
    const date = fmt.format(slot);
    days.set(date, (days.get(date) || 0) + 1);
    assert.equal(nextWhaleAt(slot), slot);
    assert.ok(slot >= now);
    offsets.add(slot % 28800000);
    now = slot + 1;
  }
  assert.equal(days.size, 365);
  assert.ok([...days.values()].every(n => n === 3));
  assert.ok(offsets.size > 1000);
});
test('a scheduled flyby keeps moving through an empty Hub, fades out, and cannot replay after a restart', () => {
  const m = make(),
    slot = nextWhaleAt(t);
  stepWhale(m, slot - 1500, 0);
  assert.equal(whaleSnapshot(m), null);
  stepWhale(m, slot, 0);
  const initial = m.whale.p.clone();
  for (let i = 1; i <= 240; i++) stepWhale(m, slot + i * 1000, 1);
  assert.equal(m.whale.phase, 'cloud');
  assert.ok(Math.abs(m.whale.p.distanceTo(initial) - 4320) < 1e-6);
  const restarted = make();
  stepWhale(restarted, slot + 1000, 1);
  assert.equal(whaleSnapshot(restarted), null);
  for (let i = 1; i <= 15; i++) stepWhale(m, slot + (240 + i) * 1000, 1);
  assert.equal(whaleSnapshot(m), null);
  assert.ok(m.nextWhaleAt > slot);
  const other = { sector: 'haven', ships: [] };
  startWhale(other, slot);
  stepWhale(other, slot, 1);
  assert.equal(whaleSnapshot(other), null);
});
test('body, fins and flukes are touchable and empty space along a line still misses', () => {
  const m = pass(),
    w = m.whale;
  for (const point of [[0], [500], [-492, 194, 14], [-492, -194, 14], [-95, 250, -64], [-95, -250, -64]]) {
    const p = at(w, ...point);
    assert.equal(whaleHitDistance(m, p, p), 0, point.toString());
  }
  const outside = at(w, -180, 215, 0);
  assert.equal(whaleHitDistance(m, outside, outside, 5), Infinity);
  const start = at(w, 0, -200),
    end = at(w, 0, 200);
  assert.ok(Math.abs(whaleHitDistance(m, start, end) - 74) < 1);
  assert.ok(whaleHitDistance(m, start, end, 5) < 74);
  assert.equal(whaleHitDistance(m, at(w, 0, -200, 160), at(w, 0, 200, 160)), Infinity);
});
test('a whale can still be provoked during the last second of its peaceful departure', () => {
  const m = pass(254);
  const p = m.whale.p;
  const s = pilot(m, p);
  assert.equal(whaleContact(m, s, p, p), true);
  assert.equal(whaleSnapshot(m).target, s.id);
});
test('a grazing hook follows the raised fluke and misses underneath it', () => {
  const m = pass(),
    w = m.whale;
  const tip = at(w, -495, 194, 30);
  w.age = Math.PI / (2 * 0.85);
  assert.equal(whaleHitDistance(m, tip, tip, 1), 0);
  w.age += Math.PI / 0.85;
  assert.equal(whaleHitDistance(m, tip, tip, 1), Infinity);
});
test('first contacting pilot stays selected and an outrunning booster is caught at the mouth exactly once', () => {
  const m = pass(),
    w = m.whale,
    ship = pilot(m, at(w, -400)),
    other = pilot(m, at(w, 495));
  assert.ok(whaleContact(m, ship, ship.pos, ship.pos));
  assert.equal(whaleContact(m, other, other.pos, other.pos), false);
  assert.equal(whaleSnapshot(m).target, ship.id);
  let n = 0;
  for (let i = 1; i <= 800 && m.whale; i++) {
    if (w.phase === 'chase') ship.pos.addScaledVector(new Vector3(1, 0, 0), 250 / 30);
    stepWhale(m, t + (i * 1000) / 30, 1 / 30, s => {
      n++;
      assert.equal(s, ship);
      assert.ok(at(w, 495).distanceTo(s.pos) <= 36.01);
      s.alive = false;
    });
  }
  assert.equal(n, 1);
  assert.equal(m.whale, null);
  assert.ok(other.alive);
});
test('departure phases provide one stable portal to witnesses and late joins', () => {
  const m = pass(),
    w = m.whale,
    s = pilot(m, at(w, 495));
  assert.ok(whaleContact(m, s, s.pos, s.pos));
  stepWhale(m, t, 0.71, () => {
    s.alive = false;
  });
  const first = whaleSnapshot(m);
  assert.equal(first.phase, 'swallowed');
  stepWhale(m, t + 2000, 2, assert.fail);
  assert.equal(m.whale.phase, 'wormhole');
  assert.deepEqual(whaleSnapshot(m).portal, first.portal);
  stepWhale(m, t + 6000, 4, assert.fail);
  assert.equal(whaleSnapshot(m), null);
});
test('departed, disconnected or respawned target ends pursuit without adopting another ship', () => {
  for (const change of [
    (m, s) => m.ships.splice(0, 1),
    (m, s) => {
      s.human = null;
    },
    (m, s) => {
      s.spawnN++;
    },
    (m, s) => {
      s.alive = false;
    },
  ]) {
    const m = pass(),
      w = m.whale,
      s = pilot(m, w.p),
      other = pilot(m, w.p);
    whaleContact(m, s, s.pos, s.pos);
    change(m, s);
    stepWhale(m, t + 1000, 1, assert.fail);
    assert.equal(whaleSnapshot(m).phase, 'cloud');
    assert.equal(whaleSnapshot(m).target, null);
    assert.ok(other.alive);
  }
});
