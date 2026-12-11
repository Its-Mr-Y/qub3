const test = require('node:test'),
  assert = require('node:assert/strict'),
  T = require('three'),
  S = require('./shared')(T),
  { docking } = require('./guidance');
const state = (x = 0, y = 20, z = 540) => ({
  pos: { x, y, z },
  velocity: { x: 0, y: 0, z: 0 },
  lo: { hull: 'fighter' },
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
test('guidance follows real landing requirements and warns against switching off at speed', () => {
  const s = state();
  assert.equal(docking(S, s).phase, 'gear');
  s.gear = true;
  assert.equal(docking(S, s).phase, 'shutdown');
  s.velocity.z = 20;
  assert.equal(docking(S, s).phase, 'brake');
  s.engineOff = true;
  assert.equal(docking(S, s).phase, 'restart');
  s.velocity.z = 0;
  assert.equal(docking(S, s).phase, 'settling');
  s.park = 1;
  assert.equal(docking(S, s).phase, 'parked');
});
test('cargo unloads only when secured; occupied berths are avoided', () => {
  assert.equal(docking(S, state()).unloadZone, false);
  assert.equal(docking(S, { ...state(), park: 1 }).unloadZone, true);
  assert.notEqual(docking(S, { ...state(), occupied: [0] }).pad, 0);
  assert.equal(docking(S, { ...state(0, 600, 2100), cargo: false }), null);
  assert.equal(docking(S, state(0, 200, 540)).phase, 'gear');
  assert.equal(docking(S, { ...state(0, 200, 540), gear: true }).phase, 'descend');
});
test('all sixteen outer approaches clear the station and its beacon geometry', () => {
  const rocks = S.hubBodies();
  for (const b of S.HUB_PADS) {
    const a = new T.Vector3((b.x * 720) / 540, 120, (b.z * 720) / 540),
      end = new T.Vector3(b.x, 55, b.z);
    for (let i = 0; i <= 80; i++) {
      const p = a.clone().lerp(end, i / 80);
      assert.equal(!!S.hitsWorldPt(p, rocks), false, 'approach intersects station');
      assert.ok(S.hubShapeD(p, 'core') > 15);
      assert.ok(S.hubShapeD(p, 'ring') > 15);
    }
  }
});
test('full station holds arrivals outside and retains a free selected berth', () => {
  assert.equal(docking(S, { ...state(), occupied: S.HUB_PADS.map((_, i) => i) }).phase, 'occupied');
  assert.equal(docking(S, { ...state(), padIndex: 1 }).pad, 1);
  assert.notEqual(docking(S, { ...state(), padIndex: 1, occupied: [1] }).pad, 1);
});
