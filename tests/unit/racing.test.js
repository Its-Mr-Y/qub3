// Starter tests. Run with: node --test   (Node 18 or newer, no packages needed)
// Every test here must pass unchanged. Add your own tests in this file below the marker line.
'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const { gateCrossing, newRacer, raceStep, rankRacers, formatRaceTime } = require('./racing.js');

const close = (a, b, eps = 1e-9) => assert.ok(Math.abs(a - b) < eps, `${a} != ${b}`);
const G = (z, nz = -1, r = 20) => ({ c: [0, 0, z], n: [0, 0, nz], r });

test('gateCrossing: straight through the centre', () => {
  close(gateCrossing([0, 0, 10], [0, 0, -10], G(0)), 0.5);
});
test('gateCrossing: wrong direction is null', () => {
  assert.equal(gateCrossing([0, 0, -10], [0, 0, 10], G(0)), null);
});
test('gateCrossing: outside the radius is null, inside the edge counts', () => {
  assert.equal(gateCrossing([25, 0, 10], [25, 0, -10], G(0)), null);
  close(gateCrossing([19.9, 0, 5], [19.9, 0, -15], G(0)), 0.25);
});
test('gateCrossing: segment that stops short is null', () => {
  assert.equal(gateCrossing([0, 0, 10], [0, 0, 1], G(0)), null);
});
test('gateCrossing: ending exactly on the plane counts as crossed', () => {
  close(gateCrossing([0, 0, 10], [0, 0, 0], G(0)), 1);
});
test('gateCrossing: starting exactly on the plane does not count again', () => {
  assert.equal(gateCrossing([0, 0, 0], [0, 0, -10], G(0)), null);
});
test('gateCrossing: zero-length segment is null', () => {
  assert.equal(gateCrossing([0, 0, 0], [0, 0, 0], G(0)), null);
});

test('newRacer shape', () => {
  assert.deepEqual(newRacer(3), {
    laps: 3,
    lap: 1,
    next: 1,
    lapStart: 0,
    lapTimes: [],
    finished: false,
    finishTime: null,
  });
});

// A 3-gate track along -z: start/finish at z=0, then z=-100, z=-200. Racers loop back to z=0 by teleport in tests.
const track = { gates: [G(0), G(-100), G(-200)] };

test('raceStep: passing the next gate advances next, does not mutate input', () => {
  const s0 = newRacer(1);
  const frozen = JSON.stringify(s0);
  const s1 = raceStep(s0, [0, 0, -90], [0, 0, -110], 10, 11, track);
  assert.equal(JSON.stringify(s0), frozen);
  assert.equal(s1.next, 2);
  assert.equal(s1.lap, 1);
});
test('raceStep: skipping a gate does nothing', () => {
  const s1 = raceStep(newRacer(1), [0, 0, -190], [0, 0, -210], 0, 1, track);
  assert.equal(s1.next, 1);
});
test('raceStep: finishing a 1-lap race records the interpolated time', () => {
  let s = newRacer(1);
  s = raceStep(s, [0, 0, -90], [0, 0, -110], 1, 2, track);
  s = raceStep(s, [0, 0, -190], [0, 0, -210], 3, 4, track);
  s = raceStep(s, [0, 0, 5], [0, 0, -15], 10, 12, track); // crosses z=0 at a quarter of the step: t = 10.5
  assert.equal(s.finished, true);
  close(s.finishTime, 10.5);
  assert.equal(s.lapTimes.length, 1);
  close(s.lapTimes[0], 10.5);
});
test('raceStep: after finishing, nothing changes', () => {
  let s = { laps: 1, lap: 1, next: 0, lapStart: 0, lapTimes: [], finished: false, finishTime: null };
  s = raceStep(s, [0, 0, 5], [0, 0, -5], 4, 5, track);
  const again = raceStep(s, [0, 0, -90], [0, 0, -110], 6, 7, track);
  assert.deepEqual(again, s);
});
test('raceStep: one step can pass two gates in order', () => {
  const near = { gates: [G(0), G(-1), G(-2)] };
  const s = raceStep(newRacer(2), [0, 0, -0.5], [0, 0, -2.5], 0, 1, near);
  assert.equal(s.next, 0);
});
test('raceStep: two laps record two lap times and start lap 2 at the line', () => {
  let s = newRacer(2);
  s = raceStep(s, [0, 0, -95], [0, 0, -105], 0, 1, track);
  s = raceStep(s, [0, 0, -195], [0, 0, -205], 1, 2, track);
  s = raceStep(s, [0, 0, 5], [0, 0, -5], 20, 21, track); // lap 1 at 20.5
  assert.equal(s.lap, 2);
  assert.equal(s.finished, false);
  close(s.lapStart, 20.5);
  s = raceStep(s, [0, 0, -95], [0, 0, -105], 30, 31, track);
  s = raceStep(s, [0, 0, -195], [0, 0, -205], 31, 32, track);
  s = raceStep(s, [0, 0, 5], [0, 0, -5], 40, 41, track); // lap 2 ends at 40.5
  assert.equal(s.finished, true);
  close(s.finishTime, 40.5);
  close(s.lapTimes[0], 20.5);
  close(s.lapTimes[1], 20);
});

test('rankRacers: finished first by time, then laps, gates, distance, id', () => {
  const st = o => Object.assign(newRacer(3), o);
  const order = rankRacers(
    [
      { id: 'e', state: st({ lap: 2, next: 1 }), distToNext: 50 },
      { id: 'b', state: st({ finished: true, finishTime: 90, lap: 3, next: 0 }), distToNext: 0 },
      { id: 'd', state: st({ lap: 2, next: 2 }), distToNext: 300 },
      { id: 'a', state: st({ finished: true, finishTime: 80, lap: 3, next: 0 }), distToNext: 0 },
      { id: 'c', state: st({ lap: 2, next: 0 }), distToNext: 900 },
      { id: 'g', state: st({ lap: 2, next: 1 }), distToNext: 50 },
      { id: 'f', state: st({ lap: 2, next: 1 }), distToNext: 10 },
    ],
    3,
  );
  assert.deepEqual(order, ['a', 'b', 'c', 'd', 'f', 'e', 'g']);
});

test('formatRaceTime', () => {
  assert.equal(formatRaceTime(83.4567), '1:23.457');
  assert.equal(formatRaceTime(0), '0:00.000');
  assert.equal(formatRaceTime(59.9996), '1:00.000');
  assert.equal(formatRaceTime(605.1), '10:05.100');
  assert.equal(formatRaceTime(-1), '--:--.---');
  assert.equal(formatRaceTime(NaN), '--:--.---');
  assert.equal(formatRaceTime(Infinity), '--:--.---');
  assert.equal(formatRaceTime('12'), '--:--.---');
});

// ---------- add your own tests below this line ----------

test('diagonal unit normal crosses at the center', () => {
  const n = Math.SQRT1_2;
  close(gateCrossing([-2, -2, 0], [2, 2, 0], { c: [0, 0, 0], n: [n, n, 0], r: 1 }), 0.5);
});
test('translated gate uses its own center and radius', () => {
  const gate = { c: [10, 20, 30], n: [1, 0, 0], r: 2 };
  close(gateCrossing([8, 21, 30], [12, 21, 30], gate), 0.5);
  assert.equal(gateCrossing([8, 23, 30], [12, 23, 30], gate), null);
});
test('exact radius counts, just outside does not', () => {
  close(gateCrossing([12, 16, 2], [12, 16, -2], G(0)), 0.5);
  assert.equal(gateCrossing([20.000001, 0, 2], [20.000001, 0, -2], G(0)), null);
});
test('three complete laps have independent interpolated lap durations', () => {
  let s = newRacer(3);
  for (let lap = 0; lap < 3; lap++) {
    const t = lap * 10;
    s = raceStep(s, [0, 0, -90], [0, 0, -110], t, t + 1, track);
    s = raceStep(s, [0, 0, -190], [0, 0, -210], t + 2, t + 3, track);
    s = raceStep(s, [0, 0, 5], [0, 0, -5], t + 8, t + 9, track);
  }
  assert.equal(s.finished, true);
  assert.equal(s.lap, 3);
  assert.equal(s.finishTime, 28.5);
  assert.deepEqual(s.lapTimes, [8.5, 10, 10]);
});
test('line and gate 1 in one step retain the whole-step clock', () => {
  const s = raceStep({ ...newRacer(3), next: 0 }, [0, 0, 10], [0, 0, -110], 5, 17, track);
  assert.equal(s.lap, 2);
  assert.equal(s.next, 2);
  assert.equal(s.lapStart, 6);
  assert.deepEqual(s.lapTimes, [6]);
});
test('three crossings interpolate finish time after consuming the segment twice', () => {
  const ordered = { gates: [G(-3), G(-1), G(-2)] };
  const s = raceStep(newRacer(1), [0, 0, 0], [0, 0, -4], 10, 18, ordered);
  assert.equal(s.finishTime, 16);
  assert.deepEqual(s.lapTimes, [16]);
});
test('already passed out-of-order gates cannot count retroactively', () => {
  const reversed = { gates: [G(0), G(-2), G(-1)] };
  const s = raceStep(newRacer(1), [0, 0, 0], [0, 0, -3], 0, 3, reversed);
  assert.equal(s.next, 2);
});
test('final line stops processing the remaining segment', () => {
  const s = raceStep({ ...newRacer(1), next: 0 }, [0, 0, 10], [0, 0, -210], 0, 22, track);
  assert.equal(s.finishTime, 1);
  assert.equal(s.next, 1);
});
test('unfinished rankings prioritize lap, wraparound progress, distance, then id', () => {
  const racers = [
    ['z', 1, 0, 0],
    ['a', 2, 1, 10],
    ['b', 2, 2, 20],
    ['c', 2, 0, 100],
    ['d', 2, 2, 10],
    ['A', 2, 2, 10],
  ].map(([id, lap, next, distToNext]) => ({ id, state: { ...newRacer(3), lap, next }, distToNext }));
  assert.deepEqual(rankRacers(racers, 3), ['c', 'A', 'd', 'b', 'a', 'z']);
});
test('rankings are independent of input order, including finish ties', () => {
  const racers = ['z', 'a', 'm'].map(id => ({
    id,
    state: { ...newRacer(1), finished: true, finishTime: 5 },
    distToNext: 0,
  }));
  assert.deepEqual(rankRacers(racers, 3), ['a', 'm', 'z']);
  assert.deepEqual(rankRacers([...racers].reverse(), 3), ['a', 'm', 'z']);
  assert.deepEqual(
    racers.map(r => r.id),
    ['z', 'a', 'm'],
  );
});
test('frozen nested inputs support crossing, lap completion, and ranking', () => {
  const freeze = value => {
    if (value && typeof value === 'object') {
      Object.values(value).forEach(freeze);
      Object.freeze(value);
    }
    return value;
  };
  const s = freeze({ ...newRacer(2), next: 0 });
  const course = freeze({ gates: [G(0), G(-1), G(-2)] });
  const p0 = freeze([0, 0, 1]),
    p1 = freeze([0, 0, -1.5]);
  const out = raceStep(s, p0, p1, 0, 5, course);
  assert.equal(out.lap, 2);
  assert.equal(out.next, 2);
  assert.deepEqual(s.lapTimes, []);
  assert.notEqual(out.lapTimes, s.lapTimes);
  assert.deepEqual(rankRacers(freeze([{ id: 'a', state: s, distToNext: 1 }]), 3), ['a']);
});
test('a missed gate still returns fresh state and lapTimes', () => {
  const s = newRacer(1);
  const out = raceStep(s, [0, 0, 1], [0, 0, 2], 0, 1, track);
  assert.deepEqual(out, s);
  assert.notEqual(out, s);
  assert.notEqual(out.lapTimes, s.lapTimes);
});
test('time formatting handles hours and rounding carries', () => {
  assert.equal(formatRaceTime(3600), '60:00.000');
  assert.equal(formatRaceTime(3661.2346), '61:01.235');
  assert.equal(formatRaceTime(3599.9996), '60:00.000');
  assert.equal(formatRaceTime(0.0005), '0:00.001');
  assert.equal(formatRaceTime(-0), '0:00.000');
});
test('time formatting rejects non-numeric values without coercion', () => {
  for (const value of [null, undefined, true, {}, [], 1n, -Infinity]) {
    assert.equal(formatRaceTime(value), '--:--.---');
  }
});
test('every finite nonnegative time remains printable, even beyond multiplication overflow', () => {
  assert.match(formatRaceTime(Number.MAX_VALUE), /^\d+:\d{2}\.\d{3}$/);
});
test('fresh racers never share lapTimes', () => {
  const a = newRacer(2),
    b = newRacer(2);
  assert.notEqual(a.lapTimes, b.lapTimes);
});
