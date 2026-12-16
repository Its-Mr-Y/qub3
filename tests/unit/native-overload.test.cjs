const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');

// The real human-input loop, not a duplicate timer implementation. No sockets, saves or pilot profiles.
const server = fs.readFileSync('server.js', 'utf8');
const begin = server.indexOf('while (s.alive && s.inBud >= STEP && s.inQ && s.inQ.length) {');
const end = server.indexOf('      s.prot -= dt;', begin);
assert.ok(begin > 0 && end > begin);
const loop = server.slice(begin, end).replace(/\n      }\s*$/, '\n');
let now = 0;
const flown = [];
const S = {
  STEP: 1 / 30,
  THROTTLE_STOP_FLAG: 512,
  ARENA: 10000,
  fly(s, dt, controls) {
    flown.push([s, controls]);
  },
  collide() {},
  gunCool() {},
  skillTick() {},
};
const drive = vm.runInNewContext(`(function(s) { ${loop} })`, {
  S,
  STEP: S.STEP,
  OVERLOAD_MS: +/const OVERLOAD_MS = (\d+);/.exec(server)[1],
  performance: { now: () => now },
  MAXREW: 500,
  Date,
  _flightStart: {},
  _flightEnd: {},
  MILESTONES: { flight: () => false },
  refreshCosmetics() {},
});
function pilot() {
  const notes = [],
    deaths = [];
  const ship = { alive: true, inQ: [], ack: 0, inBud: 1, thr: 0, st: { spd: 100 }, boostE: 1 };
  const match = {
    cd: 0,
    sector: null,
    tut: true,
    trial: false,
    notes,
    deaths,
    note(s, text) {
      assert.equal(s, ship);
      notes.push(text);
    },
    kill(s, killer, cause) {
      assert.equal(s, ship);
      assert.equal(killer, null);
      deaths.push(['k', 0, s, cause]);
      s.alive = false;
    },
    heal() {},
    skill() {},
  };
  let seq = 0;
  return {
    ship,
    match,
    notes,
    deaths,
    send(time, { boost = true, brake = true, flags = 0, seq: override } = {}) {
      now = time;
      ship.inBud = 1;
      ship.inQ.push([override === undefined ? ++seq : override, 0, 0, 0, 0, 0, 1, boost, flags | (brake ? 64 : 0)]);
      drive.call(match, ship);
    },
  };
}
test('server overload uses real elapsed time, warns at 10 seconds, dies only after 15 seconds', () => {
  const p = pilot();
  p.send(0);
  for (let t = 1000; t <= 9000; t += 1000) p.send(t);
  assert.equal(p.notes.length, 0);
  p.send(10000);
  assert.deepEqual(p.notes, ['Engine overload in 5 seconds. Release boost or air brake.']);
  for (let t = 11000; t <= 15000; t += 1000) p.send(t);
  assert.equal(p.deaths.length, 0);
  p.send(15001);
  assert.equal(p.deaths.length, 1);
  assert.equal(p.deaths[0][3], 'overload');
  assert.equal(p.ship.ack, 17);
  assert.equal(flown.at(-1)[1].brake, true);
});
test('release, brake, input gap and discontinuous sequence each reset held time', () => {
  for (const interruption of [
    p => p.send(10000, { boost: false }),
    p => p.send(10000, { brake: false }),
    p => p.send(10000, { boost: false, flags: 256 }),
    p => p.send(10000, { boost: false, flags: 128 }),
    p => p.send(10000, { seq: 90 }),
    p => p.send(12000),
  ]) {
    const p = pilot();
    p.send(0);
    for (let t = 1000; t <= 9000; t += 1000) p.send(t);
    interruption(p);
    assert.equal(p.deaths.length, 0);
    for (let t = interruption.toString().includes('12000') ? 13000 : 11000; t <= 17000; t += 1000) p.send(t);
    assert.equal(p.deaths.length, 0);
  }
});
test('gear and engine flags cannot hide concurrent boost+brake, each pilot has an independent timer', () => {
  const a = pilot(),
    b = pilot();
  a.send(0, { flags: 256 | 128 });
  for (let t = 1000; t <= 10000; t += 1000) a.send(t, { flags: 256 });
  assert.equal(a.notes.length, 1);
  b.send(9000);
  for (let t = 10000; t <= 14000; t += 1000) b.send(t);
  for (let t = 11000; t <= 15000; t += 1000) a.send(t, { flags: 256 });
  a.send(15001, { flags: 256 });
  assert.equal(a.deaths.length, 1);
  assert.equal(b.deaths.length, 0);
  for (let t = 15000; t <= 24000; t += 1000) b.send(t);
  b.send(24001);
  assert.equal(b.deaths.length, 1);
});
test('spawn and ghost-reclaim paths clear the server timer before next life/input', () => {
  assert.match(server, /spawn\(s, first\) \{[\s\S]*?s\.inQ = \[\];\s*s\.overloadSince = null;/);
  assert.match(server, /if \(g\) \{[\s\S]*?g\.inQ = \[\];\s*g\.overloadSince = null;/);
  assert.match(server, /this\.kill\(s, null, 'overload'\)/);
  assert.match(server, /if \(cause\) event\.push\(cause\)/);
  const p = pilot();
  p.send(0);
  p.ship.overloadSince = null; // respawn invokes the checked spawn reset
  p.send(15001);
  assert.equal(p.deaths.length, 0);
});
