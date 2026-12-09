// QUB3 racing helpers. Pure functions only: no imports, no globals, no Date, no randomness.
// Vectors are plain arrays [x, y, z] in metres. Times are seconds (numbers).
// Used by server.js for the solo time trials (v24). Tests: node --test racing.test.js
'use strict';

// Where along the segment p0 -> p1 does it pass through the gate, going the right way?
// gate = {c: [x,y,z] centre, n: [x,y,z] unit normal pointing the direction racers must travel, r: radius in metres}
// Returns a number f in [0, 1] (the fraction along the segment), or null.
function gateCrossing(p0, p1, gate) {
  const dot = v => v.reduce((sum, x, i) => sum + x * gate.n[i], 0);
  const d0 = dot(p0.map((x, i) => x - gate.c[i]));
  const d1 = dot(p1.map((x, i) => x - gate.c[i]));
  if (!(d0 < 0 && d1 >= 0)) return null;
  const f = d0 / (d0 - d1);
  const offset = p0.map((x, i) => x + (p1[i] - x) * f - gate.c[i]);
  const normalOffset = dot(offset);
  const planar = offset.map((x, i) => x - normalOffset * gate.n[i]);
  return Math.hypot(...planar) <= gate.r ? f : null;
}

// Make the starting state for one racer.
function newRacer(laps) {
  return { laps, lap: 1, next: 1, lapStart: 0, lapTimes: [], finished: false, finishTime: null };
}

// Advance one racer by one movement step. Returns a NEW state object; never mutates `state` or its arrays.
// track = {gates: [gate, gate, ...]}  (gates[0] is the start/finish line)
function raceStep(state, p0, p1, t0, t1, track) {
  if (state.finished) return state;
  const result = { ...state, lapTimes: [...state.lapTimes] };
  let start = p0;
  let fraction = 0;
  while (!result.finished) {
    const local = gateCrossing(start, p1, track.gates[result.next]);
    if (local === null) break;
    fraction += (1 - fraction) * local;
    const time = t0 + (t1 - t0) * fraction;
    if (result.next === 0) {
      result.lapTimes.push(time - result.lapStart);
      if (result.lap >= result.laps) {
        result.finished = true;
        result.finishTime = time;
      } else {
        result.lap += 1;
        result.lapStart = time;
      }
    }
    result.next = (result.next + 1) % track.gates.length;
    if (fraction >= 1) break;
    start = p0.map((x, i) => x + (p1[i] - x) * fraction);
  }
  return result;
}

// Order racers for the scoreboard. Returns a NEW array of ids, leader first.
// racers: [{id, state, distToNext}]   gateCount: number of gates on the track
function rankRacers(racers, gateCount) {
  return [...racers]
    .sort((a, b) => {
      const sa = a.state,
        sb = b.state;
      const byId = a.id < b.id ? -1 : a.id > b.id ? 1 : 0;
      if (sa.finished !== sb.finished) return sa.finished ? -1 : 1;
      if (sa.finished) return sa.finishTime - sb.finishTime || byId;
      return (
        sb.lap - sa.lap ||
        (sb.next === 0 ? gateCount : sb.next) - (sa.next === 0 ? gateCount : sa.next) ||
        a.distToNext - b.distToNext ||
        byId
      );
    })
    .map(racer => racer.id);
}

// 83.4567 -> "1:23.457"
function formatRaceTime(sec) {
  if (typeof sec !== 'number' || !Number.isFinite(sec) || sec < 0) return '--:--.---';
  // BigInt also keeps very large finite inputs printable without scientific notation.
  const ms = Number.isFinite(sec * 1000) ? BigInt(Math.round(sec * 1000)) : BigInt(sec) * 1000n;
  const minutes = ms / 60000n;
  const seconds = String((ms / 1000n) % 60n).padStart(2, '0');
  const millis = String(ms % 1000n).padStart(3, '0');
  return `${minutes}:${seconds}.${millis}`;
}

module.exports = { gateCrossing, newRacer, raceStep, rankRacers, formatRaceTime };
