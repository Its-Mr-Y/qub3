'use strict';
// Execute original _whale.js whaleFrame itself against constrained presentation
// dependencies. Default mode checks the immutable reviewed recording.
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const T = require('three');
T.ColorManagement.enabled = false;
const whale = fs.readFileSync(path.join(root, 'public/_whale.js'), 'utf8');
const server = fs.readFileSync(path.join(root, 'hub-whale.js'), 'utf8');
const frameSource = whale.slice(whale.indexOf('function whaleFrame(dt) {'));
assert.ok(frameSource.startsWith('function whaleFrame(dt) {') && frameSource.trimEnd().endsWith('}'));
const cases = [
  ['cruise', 0, false, false, 0],
  ['cruise', 13.125, true, false, 0.12],
  ['chase', 0.15, true, false, 0.033],
  ['chase', 2.48, true, false, 0.016],
  ['swallowed', 0.15, true, true, 0.02],
  ['swallowed', 0.7, true, true, 0.05],
  ['wormhole', 1.2, true, true, 0.033],
  ['wormhole', 3.85, true, true, 0.03],
  ['wormhole', 2.9, true, false, 0.016],
  ['cloud', 0, true, false, 0.02],
  ['cloud', 5.7, true, false, 0.016],
  ['cloud', 10.5, true, false, 0.15],
  ['cloud', 14.78, true, false, 0.04],
];
const records = cases.map(([phase, age, cloud, portal, dt], i) => {
  const now = 1200 + i * 0.75,
    received = now - 0.1,
    previousJaw = i % 2 ? 0.2 : 0;
  const eye = { color: new T.Color() },
    eyeLight = { color: new T.Color(), opacity: 0 };
  const v = {
    received,
    nextSong: Infinity,
    targetP: new T.Vector3(120, 1, 35),
    targetQ: new T.Quaternion(),
    body: { position: new T.Vector3(0, 0, 0), quaternion: new T.Quaternion() },
    tail: { rotation: { x: 0 } },
    leftFin: { rotation: { z: 0 } },
    rightFin: { rotation: { z: 0 } },
    jaw: { rotation: { x: previousJaw } },
    eye,
    eyeLight,
    materials: Array.from({ length: 4 }, () => ({ transparent: false, opacity: 1 })),
    mists: Array.from({ length: 3 }, () => ({ opacity: 0 })),
    cloud: { visible: false },
    portal: {
      visible: false,
      quaternion: new T.Quaternion(),
      position: new T.Vector3(9, 8, 7),
      scale: {
        value: 1,
        setScalar(v) {
          this.value = v;
        },
      },
    },
    disc: { rotation: { z: 0 } },
    lip: { material: { opacity: 1 } },
    axis: new T.Vector3(1, 0, 0),
    plane: new T.Plane(),
    clipping: false,
  };
  const w = { phase, age, cloud: cloud ? [4, 5, 6] : null, portal: portal ? [9, 8, 7] : null };
  const R = { isWebGLRenderer: true, localClippingEnabled: false };
  const context = {
    T,
    G: { whale: w },
    whaleView: v,
    R,
    performance: { now: () => now * 1000 },
    sfx() {
      throw Error('No song in this deterministic recording');
    },
    lerp: (a, b, t) => a + (b - a) * t,
  };
  vm.runInNewContext(frameSource + '\nwhaleFrame(dt);', { ...context, dt }, { filename: 'original-public/_whale.js' });
  return {
    input: { id: 42, phase, age, cloud, portal, dt, now, received, previousJaw },
    output: {
      tailX: v.tail.rotation.x,
      finZ: v.leftFin.rotation.z,
      rightFinZ: v.rightFin.rotation.z,
      jawX: v.jaw.rotation.x,
      fade: v.materials[0].opacity,
      mistOpacity: v.mists[0].opacity,
      eyeOpacity: v.eyeLight.opacity,
      eye: v.eye.color.getHex(),
      eyeGlow: v.eyeLight.color.getHex(),
      portalScale: v.portal.scale.value,
      discRotation: v.disc.rotation.z,
      lipOpacity: v.lip.material.opacity,
      bodyBlend: v.body.position.x / 120,
      cloudVisible: v.cloud.visible,
      portalVisible: v.portal.visible,
      clipping: v.clipping,
      rendererClipping: R.localClippingEnabled,
    },
  };
});
const fixture = {
  source: {
    'public/_whale.js': crypto.createHash('sha256').update(whale).digest('hex'),
    'hub-whale.js': crypto.createHash('sha256').update(server).digest('hex'),
  },
  kind: 'SOURCE_EXECUTED_ORIGINAL_RENDER_MATH_NOT_NATIVE_PLAYER',
  records,
};
const file = path.join(__dirname, 'recorded.json');
if (process.argv.includes('--write')) fs.writeFileSync(file, JSON.stringify(fixture, null, 2) + '\n');
else assert.deepEqual(JSON.parse(fs.readFileSync(file, 'utf8')), fixture, 'original whaleFrame source recording drift');
console.log(
  process.argv.includes('--write') ? 'RECORDED' : 'PASS',
  records.length,
  'original whaleFrame phase/age/clip cases',
);
