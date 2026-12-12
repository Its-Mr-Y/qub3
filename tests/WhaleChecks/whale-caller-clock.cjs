'use strict';
// Execute the ORIGINAL RAF caller's dt expression, then its actual whaleFrame.
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const assert = require('node:assert/strict');
const T = require('three');
const root = path.resolve(__dirname, '../..');
const caller = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
const source = fs.readFileSync(path.join(root, 'public/_whale.js'), 'utf8');
const match = caller.match(/const raw = now - last,\s*dt = (Math\.min\(0\.05, raw \/ 1000\) \|\| 0\.016);/);
assert.ok(match && caller.includes('update(dt);'), 'original RAF passes capped dt to update');
const update = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
assert.ok(
  update.includes('function update(dt) {') && update.includes('whaleFrame(dt);'),
  'original update passes same dt to whaleFrame',
);
const whaleFrame = source.slice(source.indexOf('function whaleFrame(dt) {'));
assert.ok(whaleFrame.startsWith('function whaleFrame(dt) {'));
const native = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/WorldView.cs'), 'utf8');
const actual = native.slice(
  native.indexOf('if (sectorName == "hub" && game.Playing'),
  native.indexOf('\n        static bool CombatAudioFinite'),
);
assert.ok(
  actual.includes('whaleView.Draw(whale, game.Whale, this, now,') &&
    actual.includes('WhalePresentation.BrowserFrameSeconds(Time.unscaledDeltaTime)') &&
    !actual.includes('whaleView.Draw(whale, game.Whale, this, now, Time.unscaledDeltaTime)'),
  'real WorldView caller applies whale-only source cap',
);
function original(rawMs) {
  const dt = vm.runInNewContext(match[1], { Math, raw: rawMs });
  const v = {
    received: 9.9,
    nextSong: Infinity,
    targetP: new T.Vector3(80, 0, 0),
    targetQ: new T.Quaternion(),
    body: { position: new T.Vector3(), quaternion: new T.Quaternion() },
    tail: { rotation: {} },
    leftFin: { rotation: {} },
    rightFin: { rotation: {} },
    jaw: { rotation: { x: 0 } },
    eye: { color: new T.Color() },
    eyeLight: { color: new T.Color(), opacity: 0 },
    cloud: { visible: false },
    portal: { visible: false },
    mists: [{ opacity: 0 }],
    materials: [{ transparent: false, opacity: 1 }],
  };
  vm.runInNewContext(whaleFrame + '\nwhaleFrame(dt);', {
    dt,
    T,
    whaleView: v,
    G: { whale: { phase: 'chase', age: 0.2, cloud: null, portal: null } },
    performance: { now: () => 10000 },
    R: { isWebGLRenderer: false },
    lerp: (a, b, t) => a + (b - a) * t,
    sfx() {
      throw Error('Unexpected song on chase');
    },
  });
  return { rawMs, dt, jaw: v.jaw.rotation.x, bodyBlend: v.body.position.x / 80 };
}
const records = [original(80), original(0), original(16.5)];
for (const r of records) {
  assert.ok(r.dt === (r.rawMs === 80 ? 0.05 : r.rawMs === 0 ? 0.016 : 0.0165), 'source RAF dt');
  const wrongRaw = 0.39 * (1 - Math.exp((-r.rawMs / 1000) * 12));
  if (r.rawMs === 80 || r.rawMs === 0) assert.ok(Math.abs(wrongRaw - r.jaw) > 0.01, 'raw/zero wrong variant diverges');
}
const wrong = actual.replace('WhalePresentation.BrowserFrameSeconds(Time.unscaledDeltaTime)', 'Time.unscaledDeltaTime');
assert.ok(
  !wrong.includes('WhalePresentation.BrowserFrameSeconds(Time.unscaledDeltaTime)'),
  'wrong raw caller rejected',
);
const file = path.join(__dirname, 'whale-clock-recorded.json');
if (process.argv.includes('--write')) fs.writeFileSync(file, JSON.stringify(records, null, 2) + '\n');
else assert.deepEqual(JSON.parse(fs.readFileSync(file, 'utf8')), records, 'immutable original-caller frames drift');
console.log(
  process.argv.includes('--write') ? 'RECORDED' : 'PASS',
  records.length,
  'original RAF-caller + whaleFrame 80ms/zero/ordinary samples and wrong controls',
);
