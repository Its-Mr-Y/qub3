#!/usr/bin/env node
'use strict';
// Executes actual shared.js rock placement + original public/_partB.js raceMsg/raceHud/fmtRace.
// No server, game clock manipulation, course crossing, or outcome simulation.
const fs = require('node:fs'),
  crypto = require('node:crypto'),
  vm = require('node:vm'),
  assert = require('node:assert/strict');
const T = require('three'),
  S = require('../../shared.js')(T),
  N = require('../../native-protocol.cjs');
const source = fs.readFileSync('public/_partB.js', 'utf8');
const raceJs = source.slice(
  source.indexOf('const fmtRace ='),
  source.indexOf('let cmT =', source.indexOf('const fmtRace =')),
);
assert.match(raceJs, /function raceMsg\(m\)/);
assert.match(raceJs, /function raceHud\(mark\)/);
const sha = path => crypto.createHash('sha256').update(fs.readFileSync(path)).digest('hex');
const p = N.negotiate({ name: N.NAME, major: 1, minor: 11 }, true).protocol;
assert.equal(p.minor, 11);
assert.ok(p.features.includes('race-intent'));
for (const minor of [0, 3, 7, 8, 9, 10]) {
  const old = N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol;
  assert.ok(!old.features.includes('race-intent'));
  assert.equal(old.minor, minor);
}
for (const op of ['race', 'raceGo', 'raceEnd', 'rboard', 'tp', 'worldtest'])
  assert.equal(N.allows(p, op), false, op + ' cannot bypass server raceTick');
assert.equal(N.allows(p, 'chat'), true, 'race11 inherits real social8');
assert.equal(N.allows(p, 'queue'), true, 'race11 inherits real matches9');
assert.equal(N.allows(p, 'hack'), true, 'race11 inherits real salvage10');
const results = [];
for (const sector of ['haven', 'drift', 'rim']) {
  const cfg = S.SECTORS[sector],
    field = S.genField(cfg.seed, cfg),
    hulks = S.genHulks(cfg.seed, cfg, field);
  // Server Match constructor uses exactly these source generators and this track assignment.
  const track = { gates: S.raceGates(sector, field, hulks) };
  const match = { id: 42, mode: sector, sector, bound: cfg.size, clouds: [], rocks: [], gates: [], track };
  const world = [...N.world(S, match, p)];
  assert.deepEqual(
    world.map(m => m.t),
    ['nw', 'nw'],
  );
  const course = world[0].raceCourse;
  assert.deepEqual(course.gates, track.gates, 'exact Match.track, never hard-coded S.RACES.pts');
  assert.deepEqual(course.par, S.RACES[sector].par);
  assert.equal(
    [...N.world(S, match, N.negotiate({ name: N.NAME, major: 1, minor: 7 }, true).protocol)][0].raceCourse,
    undefined,
  );
  assert.equal(N.racePublication(null, match, null, { t: 'race', k: 'go' }).mid, undefined);
  const scoped = N.racePublication(p, match, { spawnN: 12 }, { t: 'race', k: 'go', n: track.gates.length, next: 1 });
  assert.deepEqual({ mid: scoped.mid, sp: scoped.sp, sector: scoped.sector }, { mid: 42, sp: 12, sector });
  assert.equal(N.racePublication(p, match, { spawnN: 12 }, { t: 'prof', prof: {} }).mid, undefined);
  const centers = [],
    texts = [],
    markers = [],
    rings = track.gates.map(() => ({
      material: {
        color: {
          set(v) {
            this.value = v;
          },
        },
        opacity: 0.4,
      },
      scale: {
        setScalar(v) {
          this.value = v;
        },
      },
    }));
  const ctx = {
    save() {},
    restore() {},
    fillRect() {},
    strokeRect() {},
    fillText(text) {
      texts.push(text);
    },
  };
  let now = 200000;
  const sandbox = {
    S,
    G: {
      sector,
      state: 'match',
      track: track.gates,
      rings,
      race: null,
      rboard: { pb: null, medal: -1, top: [['Test Pilot', 'fighter', 53.125]] },
      fish: null,
    },
    N: { ping: 0 },
    performance: { now: () => now },
    sfx() {},
    centerMsg: (...x) => centers.push(x),
    ctx,
    W: 1200,
    H: 800,
    P: { vpos: new T.Vector3(...track.gates[0].c) },
    T,
    _v: new T.Vector3(),
    firstOuting: () => ({ done: true }),
    HULLS: S.HULLS,
    Math,
    String,
  };
  vm.createContext(sandbox);
  vm.runInContext(raceJs, sandbox);
  const format = vm.runInContext('[0,1.2345,59.9995,61.23,140].map(fmtRace)', sandbox);
  const start = { t: 'race', k: 'go', n: track.gates.length, next: 1 };
  vm.runInContext('raceMsg(event)', Object.assign(sandbox, { event: start }));
  vm.runInContext('raceHud(marker)', Object.assign(sandbox, { marker: (...a) => markers.push(a) }));
  assert.equal(markers[0][2].includes('Gate 1/'), true);
  assert.equal(rings[1].material.color.value, '#5ff7e6');
  const go = centers.at(-1);
  now += 65000;
  const gate = { t: 'race', k: 'gate', next: 2, at: 65 };
  vm.runInContext('raceMsg(event)', Object.assign(sandbox, { event: gate }));
  vm.runInContext('raceHud(marker)', sandbox);
  assert.ok(texts.includes('Split 1:05.000'));
  // Original raceStep emits gate next=0 after the last intermediate ring;
  // only a subsequent start-ring crossing produces race.end.
  for (let i = 3; i < track.gates.length; i++) {
    now += 500;
    vm.runInContext(
      'raceMsg(event)',
      Object.assign(sandbox, { event: { t: 'race', k: 'gate', next: i, at: 65 + (i - 2) * 0.5 } }),
    );
  }
  now += 500;
  vm.runInContext(
    'raceMsg(event)',
    Object.assign(sandbox, { event: { t: 'race', k: 'gate', next: 0, at: 65 + (track.gates.length - 2) * 0.5 } }),
  );
  vm.runInContext('raceHud(marker)', sandbox);
  assert.ok(markers.at(-1)[2].startsWith('Finish ·'));
  assert.equal(rings[0].material.color.value, '#ffd25a');
  const end = { t: 'race', k: 'end', time: 75.125, best: 75.125, pb: true, medal: 2, cr: 30, rank: 1 };
  vm.runInContext('raceMsg(event)', Object.assign(sandbox, { event: end }));
  const finished = centers.at(-1);
  vm.runInContext('raceHud(marker)', sandbox);
  assert.ok(texts.some(t => t.includes('Your best') || t.includes('No time set yet')));
  vm.runInContext('raceMsg(event)', Object.assign(sandbox, { event: start }));
  vm.runInContext(
    'raceMsg(event)',
    Object.assign(sandbox, { event: { t: 'race', k: 'off', why: 'Time trial abandoned: out of time.' } }),
  );
  const off = centers.at(-1);
  const old = [...N.world(S, match, N.negotiate({ name: N.NAME, major: 1, minor: 3 }, true).protocol)];
  assert.equal(old[0].raceCourse, undefined);
  results.push({
    sector,
    fieldCount: field.length,
    hulkCount: hulks.length,
    course,
    go,
    finished,
    off,
    format: Array.from(format),
    risk: vm.runInContext('RACE_RISK[G.sector]', sandbox),
    begin: { ...world[0], bound: cfg.size, bodyCount: 0, voxelIntegers: 0, torus: S.RING },
    rboard: {
      t: 'rboard',
      c: sector,
      top: [['Test Pilot', 'fighter', 53.125]],
      pb: 75.125,
      medal: 2,
      mid: 42,
      sp: 12,
      sector,
    },
  });
}
const result = {
  schema: 'original-race-source-v1',
  pins: {
    shared: sha('shared.js'),
    browser: sha('public/_partB.js'),
    server: sha('server.js'),
    nativeProtocol: sha('native-protocol.cjs'),
  },
  results,
};
fs.writeFileSync(process.argv[2], JSON.stringify(result, null, 2) + '\n');
console.log('PASS source raceMsg/raceHud/fmtRace + original Match.track: ' + results.length + ' courses');
