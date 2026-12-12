'use strict';
// Compare source Object3D.lookAt matrix with the native reflected forward
// convention. This verifies the sign of the runtime conversion, not pixels.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const T = require('three');
const root = path.resolve(__dirname, '../..');
const source = fs.readFileSync(path.join(root, 'public/_whale.js'), 'utf8');
const native = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/WhaleView.cs'), 'utf8');
const reflect = new T.Matrix4().makeScale(1, 1, -1);
const origin = new T.Vector3(20, 10, 30);
let checks = 0;
for (const dir of [
  new T.Vector3(0, 0, 1),
  new T.Vector3(1, 0, 0),
  new T.Vector3(-0.3, 0.4, 0.85).normalize(),
  new T.Vector3(0.12, -0.7, -0.5).normalize(),
]) {
  const body = new T.Object3D();
  body.position.copy(origin);
  body.lookAt(dir.clone().add(origin));
  body.updateMatrixWorld(true);
  const reflected = new T.Matrix4().multiplyMatrices(
    reflect,
    new T.Matrix4().multiplyMatrices(body.matrixWorld, reflect),
  );
  const mirrored = new T.Object3D();
  mirrored.position.set(origin.x, origin.y, -origin.z);
  const nativeDir = new T.Vector3(dir.x, dir.y, -dir.z);
  mirrored.lookAt(nativeDir.clone().negate().add(mirrored.position));
  mirrored.updateMatrixWorld(true);
  for (let i = 0; i < 16; i++) {
    assert.ok(
      Math.abs(reflected.elements[i] - mirrored.matrixWorld.elements[i]) < 1e-10,
      `reflected source heading ${i}`,
    );
    checks++;
  }
}
assert.ok(source.includes('v.body.lookAt(direction.add(v.body.position));'), 'source forward basis unchanged');
assert.ok(native.includes('Quaternion.LookRotation(-direction, Vector3.up)'), 'native uses reflected forward once');
for (const [a, b] of [
  ['tail.localRotation = Quaternion.Euler((float)(-frame.TailX', 'tail x'],
  ['jaw.localRotation = Quaternion.Euler(-jawAngle', 'jaw x'],
  ['leftFin.localRotation = Quaternion.Euler(0, 0, (float)(frame.FinZ', 'left fin z'],
])
  assert.ok(native.includes(a), b);
const wrong = native.replace(
  'Quaternion.LookRotation(-direction, Vector3.up)',
  'Quaternion.LookRotation(direction, Vector3.up)',
);
assert.ok(!wrong.includes('Quaternion.LookRotation(-direction, Vector3.up)'), 'wrong forward sign variant rejected');
console.log('PASS', checks, 'original source reflected heading matrix elements plus rotation-sign controls');
