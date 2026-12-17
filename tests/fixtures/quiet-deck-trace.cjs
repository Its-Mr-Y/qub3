// Fixture-only, read-only instrumentation of the real shared flight function.
// No time replacement, physics replacement, gameplay message or source-file edit.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const Module = require('node:module');
const assert = require('node:assert/strict');
const crypto = require('node:crypto');
function instrument(source) {
  const replace = (from, to) => {
    assert.equal(source.split(from).length, 2, 'Exact shared physics observation site: ' + from);
    source = source.replace(from, to);
  };
  replace(
    "})(typeof self !== 'undefined' ? self : this, function (T) {",
    "})(typeof self !== 'undefined' ? self : this, function (T, trace) {",
  );
  replace(
    'const hubSeconds = Number.isFinite(gravityWorld?.hubSeconds) ? gravityWorld.hubSeconds : hubClockSeconds();',
    'const hubSeconds = Number.isFinite(gravityWorld?.hubSeconds) ? gravityWorld.hubSeconds : hubClockSeconds(); trace.clock(hubSeconds * 1000);',
  );
  replace(
    'const d = hubDiscPos(s.dockDiscIdx, hubSeconds);',
    'const d = hubDiscPos(s.dockDiscIdx, hubSeconds); trace.deck(s.dockDiscIdx, d);',
  );
  replace('const relVx = dock ?', 'trace.dock(dock);\n    const relVx = dock ?');
  return source;
}
const state = s => ({
  p: s.pos.toArray(),
  v: s.vel.toArray(),
  park: s.park,
  disc: s.dockDiscIdx,
  anchor: [s.dockOffX, s.dockOffZ],
  eo: !!s.engineOff,
  gd: !!s.gearDown,
  thr: s.thr,
  boosting: !!s.boosting,
});
function loadShared(T, sourcePath = path.resolve('shared.js'), emit = () => {}, transform = s => s) {
  const original = fs.readFileSync(sourcePath, 'utf8');
  const observed = new Module(sourcePath);
  observed.filename = sourcePath;
  observed.paths = Module._nodeModulePaths(path.dirname(sourcePath));
  observed._compile(instrument(transform(original)), sourcePath);
  let current = null,
    ordinal = 0;
  const S = observed.exports(T, {
    clock(ms) {
      if (current) current.clocks.push(ms);
    },
    deck(index, d) {
      if (current) {
        current.deckClock = current.clocks.at(-1);
        current.deck = { index, x: d.x, y: d.y, z: d.z };
      }
    },
    dock(d) {
      if (current) current.dock = d && { ...d };
    },
  });
  const fly = S.fly;
  S.fly = (s, dt, c, world) => {
    const sample = {
      type: 'quiet-deck-step',
      ordinal: ++ordinal,
      id: s.id,
      sp: s.spawnN,
      ack: s.ack,
      dt,
      command: { ...c, throttle: s.thr },
      before: state(s),
      worldHubClockMs: Number.isFinite(world?.hubSeconds) ? world.hubSeconds * 1000 : null,
      clocks: [],
    };
    current = sample;
    try {
      return fly(s, dt, c, world);
    } finally {
      current = null;
      sample.after = state(s);
      emit(sample, s);
    }
  };
  return { S, sourceSha256: crypto.createHash('sha256').update(original).digest('hex') };
}
// Only the disposable quiet-flight child opts into this preload. Refuse ordinary
// CLI use rather than changing any server outside the explicit test fixture.
if (process.env.QUB3_QUIET_DECK_TRACE === '1') {
  assert.equal(process.env.QUB3_TEST, '1');
  assert.equal(typeof process.send, 'function', 'Fixture trace requires a parent IPC channel');
  const filename = require.resolve(path.resolve('shared.js'));
  const originalFactory = require(filename);
  require.cache[filename].exports = T => {
    const { S, sourceSha256 } = loadShared(T, filename, (sample, s) => {
      if (s.human && s.hub && process.connected) process.send(sample);
    });
    process.send({ type: 'quiet-deck-source', sourceSha256 });
    return S;
  };
  assert.equal(typeof originalFactory, 'function');
}
module.exports = { instrument, loadShared };
