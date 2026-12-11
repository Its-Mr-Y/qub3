const test = require('node:test'),
  assert = require('node:assert/strict'),
  T = require('three'),
  S = require('./shared')(T),
  { docking } = require('./guidance');
const state = (x = 0, y = 20, z = 540) => ({
  pos: { x, y, z },
  velocity: { x: 0, y: 0, z: 0 },
  orientation: new T.Quaternion(),
  gear: false,
  engineOff: false,
  park: 0,
  cargo: true,
  requested: false,
});
test('first-catch hook grace ends after a real creature catch and preserves veteran tier timing', () => {
  for (let i = 1; i <= 5; i++) {
    const rig = S.CRAFT['rig' + i].fx.fish;
    assert.ok(Math.abs(S.fishHookWindow(rig, {}) - (rig.hook + 0.5)) < 1e-9);
    assert.equal(S.fishHookWindow(rig, { haven_crumbpod: 1 }), rig.hook + 0.15);
    assert.equal(S.fishHookWindow(rig, { junk_cargo_tab: 2 }), S.fishHookWindow(rig, {}));
  }
});
test('ring guidance matches the shared capture requirements at every heading', () => {
  const s = state();
  assert.equal(docking(S, s).phase, 'gear');
  s.gear = true;
  for (const off of [false, true]) {
    s.engineOff = off;
    s.velocity.z = S.HUB_DOCK.speed;
    assert.equal(docking(S, s).phase, 'brake');
    s.velocity.z = 0;
    s.orientation.setFromAxisAngle(new T.Vector3(1, 0, 0), Math.PI / 6);
    assert.equal(docking(S, s).phase, 'align');
    s.orientation.identity();
    assert.equal(docking(S, s).phase, 'settling');
  }
  assert.equal(docking(S, { ...s, park: 1 }).unloadZone, true);
  assert.equal(docking(S, { ...s, pos: { x: 0, y: 80, z: 540 } }).phase, 'descend');
  assert.equal(docking(S, { ...s, pos: { x: 0, y: -50, z: 540 } }).phase, 'climb');
  assert.equal(docking(S, { ...state(0, 600, 2100), cargo: false }), null);
  for (let i = 0; i < 32; i++) {
    const a = ((i + 0.5) * Math.PI) / 16;
    const far = state(Math.sin(a) * 900, 100, Math.cos(a) * 900);
    const approach = docking(S, far);
    assert.equal(approach.phase, 'approach');
    assert.ok(Math.abs(Math.hypot(approach.p[0], approach.p[2]) - 540) < 0.001);
    assert.equal(!!S.hitsWorldPt(new T.Vector3(...approach.p), S.hubBodies()), false);
  }
});
