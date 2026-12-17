const test = require('node:test'),
  assert = require('node:assert/strict'),
  fs = require('node:fs'),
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
test('moving-disc guidance matches relative capture requirements at every heading', () => {
  const clock = 300,
    fixed = { ...S, hubDiscPos: i => S.hubDiscPos(i, clock), hubDiscVel: i => S.hubDiscVel(i, clock) };
  const d = fixed.hubDiscPos(0),
    v = fixed.hubDiscVel(0);
  const s = state(d.x, d.y + 20, d.z + 100);
  s.velocity = { ...v };
  assert.equal(docking(fixed, s).phase, 'gear');
  s.gear = true;
  for (const off of [false, true]) {
    s.engineOff = off;
    s.velocity.z = v.z + S.HUB_DOCK.speed;
    assert.equal(docking(fixed, s).phase, 'brake');
    s.velocity.z = v.z;
    s.orientation.setFromAxisAngle(new T.Vector3(1, 0, 0), Math.PI / 3);
    assert.equal(docking(fixed, s).phase, 'align');
    s.orientation.identity();
    assert.equal(docking(fixed, s).phase, 'settling');
    assert.equal(docking(fixed, s).speed, 0);
  }
  assert.equal(docking(fixed, { ...s, park: 1 }).unloadZone, true);
  assert.equal(docking(fixed, { ...s, pos: { x: d.x, y: d.y + 80, z: d.z + 100 } }).phase, 'descend');
  assert.equal(docking(fixed, { ...s, pos: { x: d.x, y: d.y - 50, z: d.z + 100 } }).phase, 'climb');
  assert.equal(docking(fixed, { ...state(0, 600, 2100), cargo: false }), null);
  const rocks = S.hubBodies();
  S.syncHubDiscs(rocks, clock);
  for (let i = 0; i < 32; i++) {
    const a = ((i + 0.5) * Math.PI) / 16,
      far = state(d.x + Math.sin(a) * 400, d.y + 100, d.z + Math.cos(a) * 400);
    const approach = docking(fixed, far);
    assert.equal(approach.phase, 'approach');
    assert.ok(Math.abs(Math.hypot(approach.p[0] - d.x, approach.p[2] - d.z) - 100) < 0.001);
    assert.equal(!!S.hitsWorldPt(new T.Vector3(...approach.p), rocks), false);
  }
});
test('Hub guidance uses the server-adjusted deck phase when the client clock is skewed', () => {
  assert.match(
    fs.readFileSync('public/_guidance.js', 'utf8'),
    /hubSeconds: srvNow\(\) \/ 1000/,
    'browser HUD passes the server-adjusted clock to docking guidance',
  );
  const localMilliseconds = 1797465600250;
  const serverSeconds = (localMilliseconds + 45000) / 1000;
  const deck = S.hubDiscPos(0, serverSeconds);
  const drift = S.hubDiscVel(0, serverSeconds);
  const pilot = state(deck.x + 100, deck.y + 20, deck.z);
  pilot.velocity = { ...drift };
  pilot.gear = true;
  const realNow = Date.now;
  Date.now = () => localMilliseconds;
  try {
    const synced = docking(S, { ...pilot, hubSeconds: serverSeconds });
    const unsynced = docking(S, pilot);
    assert.equal(synced.phase, 'settling');
    assert.ok(Math.hypot(synced.p[0] - deck.x, synced.p[2] - deck.z) <= S.HUB_DOCK.outer);
    assert.ok(Math.hypot(unsynced.p[0] - deck.x, unsynced.p[2] - deck.z) > S.HUB_DOCK.outer);
  } finally {
    Date.now = realNow;
  }
});
