// Reviewed peer contribution; source-extracted tests, not full WebSocket/Unity evidence.
'use strict';
// Pure source-derived handler: no server, ports, account data, Unity or source-tree writes.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const source = path.resolve(__dirname, '../..');
const serverPath = process.env.QUB3_SERVER || path.join(source, 'server.js');
const native = require(process.env.QUB3_NATIVE_MODULE || path.join(source, 'native-protocol.cjs'));
const server = fs.readFileSync(serverPath, 'utf8');
const hash = b => crypto.createHash('sha256').update(b).digest('hex');
const fixed = true; // Accepted regression expectations never adapt to the implementation.
const negotiated = native.negotiate({ name: native.NAME, major: 1, minor: 1 }, true).protocol;
const legacy = null;
function handler() {
  const start = server.indexOf("  if (m.t === 'in') {", server.indexOf('function handle(c, m) {'));
  const end = server.indexOf('  // shots and hits are no longer reported by clients', start);
  assert.ok(start > 0 && end > start, 'source-derived inbound input handler must be found');
  const sourceBlock = server.slice(start, end);
  assert.match(sourceBlock, /s\.inQ\.push\(cmd\)/);
  // Extract the exact live handler block. Supply synthetic ship and simulation inputs only.
  return new Function('m', 's', 'S', 'NATIVE', 'num', 'M', 'c', sourceBlock);
}
// Exact current per-control release gate: independently guarded raw Y axes,
// with Unity-positive-up converted to the source browser-positive-down sign.
// Keep the token sequence narrow so a wrong sign, gate index, axis or bypass fails.
const nativeInputPath = path.join(source, 'native/Unity/Assets/QUB3/Runtime/NativeFlightInput.cs');
const leftY = 'LeftY = releaseGate.StickAllowed(1, left.y) ? -left.y : 0,';
const rightY = 'RightY = releaseGate.StickAllowed(3, right.y) ? -right.y : 0,';
function assertNativeVerticalAxes(runtimeInput) {
  assert.ok(runtimeInput.includes(leftY), 'LeftY must gate raw left.y with axis 1 and invert sign');
  assert.ok(runtimeInput.includes(rightY), 'RightY must gate raw right.y with axis 3 and invert sign');
}
const inbound = handler();
function wire(commands, { protocol = negotiated, spawn = 7, packetSpawn = 7, extra = {} } = {}) {
  const s = { spawnN: spawn, inLast: 0, inQ: [], human: { native: protocol }, team: 1 };
  const S = {
    THR_MIN: -0.45,
    THROTTLE_STOP_FLAG: 512,
    clamp: (x, a, b) => Math.max(a, Math.min(b, x)),
    targetable: () => false,
  };
  // JSON round trip models the WebSocket JSON parse, including NaN/Infinity => null.
  inbound(
    JSON.parse(JSON.stringify({ t: 'in', sp: packetSpawn, c: commands, ...extra })),
    s,
    S,
    native,
    x => typeof x === 'number' && Number.isFinite(x),
    { id: 37, ships: [] },
    { native: protocol },
  );
  return s;
}
console.log(
  'source SHA256 native-protocol=' +
    hash(fs.readFileSync(process.env.QUB3_NATIVE_MODULE || path.join(source, 'native-protocol.cjs'))),
);
console.log('source SHA256 server=' + hash(server) + ' patched=' + fixed);

test('legacy and disabled negotiation; malformed JSON protocol versions fail closed', () => {
  assert.deepEqual(native.negotiate(undefined, false), { legacy: true });
  assert.deepEqual(native.negotiate(undefined, true), { legacy: true });
  assert.match(native.negotiate({ name: native.NAME, major: 1, minor: 0 }, false).error, /disabled/);
  const bad = [
    null,
    0,
    false,
    '',
    [],
    {},
    { name: native.NAME, major: 1 },
    { name: native.NAME, major: 1, minor: null },
    { name: native.NAME, major: 1, minor: '0' },
    { name: native.NAME, major: 1, minor: true },
    { name: native.NAME, major: 1, minor: -1 },
    { name: native.NAME, major: 1, minor: 0.1 },
    { name: native.NAME, major: '1', minor: 0 },
    { name: native.NAME, major: 2, minor: 0 },
    { name: 'qub3-native\u0000', major: 1, minor: 0 },
    JSON.parse('{"__proto__":{"name":"qub3-native","major":1,"minor":1}}'),
  ];
  for (const candidate of bad) assert.ok(native.negotiate(candidate, true).error, JSON.stringify(candidate));
  const huge = native.negotiate({ name: native.NAME, major: 1, minor: 1e308 }, true);
  if (fixed) assert.ok(huge.error);
  else assert.equal(huge.protocol.minor, native.MINOR); // recorded bug, not silently waived
  // An in-process object with inherited values is accepted today; JSON.parse cannot inherit them.
  const inherited = Object.create({ name: native.NAME, major: 1, minor: 0 });
  assert.equal(native.negotiate(inherited, true).protocol?.minor, 0);
});

test('features and masks follow negotiated minor, not requested feature list', () => {
  for (const [asked, minor, gear] of [
    [0, 0, 0],
    [1, 1, 256],
    [2, 2, 256],
    [3, 3, 256],
    [4, 4, 256],
    [5, 5, 256],
    [6, 6, 256],
    [7, 7, 256],
    [8, 8, 256],
    [9, 9, 256],
    [10, 10, 256],
    [11, 11, 256],
    [12, 12, 256],
    [13, 13, 256],
    [99, 13, 256],
  ]) {
    const p = native.negotiate(
      { name: native.NAME, major: 1, minor: asked, features: ['teleport', 'hub-docking'] },
      true,
    ).protocol;
    assert.equal(p.minor, minor);
    assert.deepEqual(p.features, [
      'hub-flight',
      'account-cookie',
      'world-chunks',
      'ack-replay',
      ...(gear ? ['hub-docking'] : []),
      ...(minor >= 2 ? ['hub-services', 'account-naming'] : []),
      ...(minor >= 3 ? ['sector-travel'] : []),
      ...(minor >= 4 ? ['combat-fire'] : []),
      ...(minor >= 5 ? ['skill-requests'] : []),
      ...(minor >= 6 ? ['fishing-intent'] : []),
      ...(minor >= 7 ? ['mining-intent'] : []),
      ...(minor >= 8 ? ['sector-social'] : []),
      ...(minor >= 9 ? ['competitive-match'] : []),
      ...(minor >= 10 ? ['salvage-intent'] : []),
      ...(minor >= 11 ? ['race-intent'] : []),
      ...(minor >= 12 ? ['tutorial-intent'] : []),
      ...(minor >= 13 ? ['ship-trial'] : []),
    ]);
    assert.equal(
      native.inputMask(p),
      64 | 128 | 512 | gear | (minor >= 4 ? 3 : 0) | (minor >= 5 ? 28 : 0) | (minor >= 6 ? 32 : 0),
    );
  }
  assert.equal(native.inputMask({ minor: 1, features: [] }), 704);
  const unsafe = native.negotiate({ name: native.NAME, major: 1, minor: Number.MAX_SAFE_INTEGER + 1 }, true);
  // An imprecise requested version is not representable; reject instead of silently accepting it.
  if (fixed) assert.ok(unsafe.error);
  else assert.equal(unsafe.protocol.minor, native.MINOR);
});

test('flight metadata comes from server-provided loadout and not client input', () => {
  const s = {
    st: { spd: 58, turn: 1.2 },
    r: 2,
    lo: { hull: 'synthetic' },
    hub: 1,
    boosting: 0,
    mount: 'fixture',
    cargoUnits: 3,
  };
  let called = 0;
  const f = native.flight(
    {
      mountHandling: (h, m, n) => {
        called++;
        assert.deepEqual([h, m, n], ['synthetic', 'fixture', 3]);
        return { brake: 0.8, turn: 0.9 };
      },
      landingHeight: lo => (lo === s.lo ? 8 : -1),
    },
    s,
  );
  assert.equal(called, 1);
  assert.deepEqual(f, {
    gravity: [0, 0, 0],
    speed: 58,
    turn: 1.2,
    radius: 2,
    handling: { brake: 0.8, turn: 0.9 },
    hub: true,
    boosting: false,
    landingHeight: 8,
  });
  s.mount = null;
  assert.deepEqual(native.flight({ landingHeight: () => 7 }, s).handling, { brake: 1, turn: 1 });
});

test('world frames preserve body order, integer quadruples and exact chunk boundaries', () => {
  const vox = Int8Array.from({ length: 8196 }, (_, i) => (i % 4 === 3 ? 2 : (i % 127) - 63));
  const v = xyz => ({ toArray: () => xyz });
  const rocks = [
    { hubShape: 'core', c: v([0, 250, 0]), r: 800 },
    { hubBox: true, c: v([1, 2, 3]), half: v([4, 5, 6]), r: 8 },
    { hubHalo: true, c: v([0, 0, 0]), r: 336 },
    { idx: {}, c: v([10, 20, 30]), r: 9, vox },
    { c: v([5, 6, 7]), r: 4 },
  ];
  const frames = [
    ...native.world(
      { AST_V: 1.5, RING: { R: 81, r: 13 } },
      {
        id: 42,
        mode: 'hub',
        bound: 3300,
        gates: [{ p: v([1, 2, 3]), to: 'synthetic' }],
        rocks,
      },
    ),
  ];
  assert.equal(frames[0].begin, true);
  assert.equal(frames.at(-1).end, true);
  assert.deepEqual(
    frames.filter(x => x.body).map(x => [x.body.id, x.body.kind]),
    [
      [0, 'core'],
      [1, 'box'],
      [2, 'halo'],
      [3, 'voxels'],
      [4, 'sphere'],
    ],
  );
  assert.deepEqual(frames.find(x => x.body?.id === 1).body.half, [4, 5, 6]);
  assert.deepEqual(frames[0].gates, [{ p: [1, 2, 3], to: 'synthetic' }]);
  const chunks = frames.filter(x => x.vox);
  assert.deepEqual(
    chunks.map(x => [x.id, x.offset, x.vox.length]),
    [
      [3, 0, 4096],
      [3, 4096, 4096],
      [3, 8192, 4],
    ],
  );
  assert.deepEqual(
    chunks.flatMap(x => x.vox),
    Array.from(vox),
  );
  assert.ok(
    chunks.every(
      x => x.vox.every(Number.isInteger) && x.vox.length % 4 === 0 && Buffer.byteLength(JSON.stringify(x)) < 16384,
    ),
  );
});

test('actual shared Hub geometry emits cube beams and six three-part docking discs in collision order', () => {
  const S = require(path.join(source, 'shared.js'))(require('three'));
  const rocks = S.hubBodies();
  const frames = [...native.world(S, { id: 8, mode: 'hub', bound: 3300, gates: [], rocks })];
  const bodies = frames.filter(x => x.body).map(x => x.body);
  assert.equal(rocks.length, 30, '12 cube beams + 6 decks/spires/pylons');
  assert.deepEqual(
    bodies.map(x => x.kind),
    Array(30).fill('box'),
  );
  // Explicit physical dimensions from the current hollow-cube station design, not native output.
  const beams = [
    [
      [0, 425, 425],
      [520, 95, 95],
    ],
    [
      [0, 425, -425],
      [520, 95, 95],
    ],
    [
      [0, -425, 425],
      [520, 95, 95],
    ],
    [
      [0, -425, -425],
      [520, 95, 95],
    ],
    [
      [425, 0, 425],
      [95, 330, 95],
    ],
    [
      [425, 0, -425],
      [95, 330, 95],
    ],
    [
      [-425, 0, 425],
      [95, 330, 95],
    ],
    [
      [-425, 0, -425],
      [95, 330, 95],
    ],
    [
      [425, 425, 0],
      [95, 95, 330],
    ],
    [
      [425, -425, 0],
      [95, 95, 330],
    ],
    [
      [-425, 425, 0],
      [95, 95, 330],
    ],
    [
      [-425, -425, 0],
      [95, 95, 330],
    ],
  ];
  for (const [i, [position, half]] of beams.entries()) {
    assert.deepEqual(bodies[i].p, position, 'cube beam position ' + i);
    assert.deepEqual(bodies[i].half, half, 'cube beam dimensions ' + i);
  }
  for (let i = 0; i < 6; i++) {
    // Independently evaluate the initial six-disc orbit (t=0), preserving body order.
    const angle = (i * Math.PI) / 3,
      radius = 1080 + 140 * Math.sin(i * 1.0471975512);
    const x = Math.sin(angle) * radius,
      y = 140 * Math.sin(i * 2.0943951024),
      z = Math.cos(angle) * radius;
    for (const [part, dy, half] of [
      [0, -13, [190, 13, 190]],
      [1, 42, [18, 42, 18]],
      [2, -58, [60, 33, 60]],
    ]) {
      const body = bodies[12 + i * 3 + part];
      for (const [axis, value] of [x, y + dy, z].entries())
        assert.ok(Math.abs(body.p[axis] - value) < 1e-9, 'disc position ' + i + '/' + part);
      assert.deepEqual(body.half, half, 'disc dimensions ' + i + '/' + part);
    }
  }
  assert.ok(frames.every(x => !x.vox));
});

test('source-derived input strips forged state, masks actions, bounds packets and rejects stale spawn/seq', () => {
  const commands = Array.from({ length: 45 }, (_, i) => [i + 1, 5, -5, 1e300, null, 0, 2, false, 1023]);
  const nativeResult = wire(commands);
  assert.deepEqual(
    wire(commands, { extra: { p: [1e9, 1e9, 1e9], credits: 1e9, inventory: ['fixture'] } }).inQ,
    nativeResult.inQ,
  );
  assert.equal(nativeResult.inQ.length, 40);
  assert.deepEqual(nativeResult.inQ[0].slice(1), [1, -1, 1, 0, 0, 1, false, 960, 0, 0, 0, 0, 0, 0, 0]);
  assert.equal(nativeResult.inLast, 40);
  assert.equal(wire([[1, 0, 0, 0, 0, 0, 1, false, 256]], { packetSpawn: 6 }).inQ.length, 0);
  assert.deepEqual(
    wire([
      [2, 0, 0, 0, 0, 0, 1, false, 0],
      [1, 0, 0, 0, 0, 0, 1, false, 0],
    ]).inQ.map(c => c[0]),
    [2],
  );
  assert.equal(wire([[1, 0, 0, 0, 0, 0, 1, false, 1023]], { protocol: legacy }).inQ[0][8], 1023);
  const nan = wire([[1, NaN, Infinity, -Infinity, '1', null, NaN, 0, '512']]);
  assert.deepEqual(nan.inQ[0].slice(1), [0, 0, 0, 0, 0, 0.8, false, 0]);
});

test('fractional and huge native sequences cannot poison the next legitimate ack', () => {
  const result = wire([
    [0.5, 0, 0, 0, 0, 0, 0, false, 0],
    [1e308, 0, 0, 0, 0, 0, 0, false, 0],
    [3, 0, 0, 0, 0, 0, 0, false, 0],
  ]);
  assert.deepEqual(
    result.inQ.map(c => c[0]),
    fixed ? [3] : [0.5, 1e308],
  );
});

test('authoritative -0.45 reverse is preserved and native controls use the full range', () => {
  const shared = fs.readFileSync(path.join(source, 'shared.js'), 'utf8');
  const ui = fs.readFileSync(path.join(source, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
  assert.match(shared, /THR_MIN\s*=\s*-0\.45\b/);
  const input = fs.readFileSync(path.join(source, 'native/Unity/Assets/QUB3/Core/ThrottleInput.cs'), 'utf8');
  assert.match(input, /Clamp\(Throttle \+ input \* dtSeconds \* 1\.3, -\.45, 1\)/);
  assert.match(input, /StopUntilMs = nowMs \+ 250/);
  assert.match(ui, /throttleInput\.Update\(/);
  assert.match(ui, /Stop = stop,/);
  // Flight axes now live in the reviewed InputSystem adapter; keep the host gate checked.
  const runtimeInput = fs.readFileSync(nativeInputPath, 'utf8');
  assertNativeVerticalAxes(runtimeInput);
  // Public freecam samples local controls but must never send them as ship input.
  // Require the exact narrow sampling lane AND the neutral command before dispatch.
  assert.match(ui, /flightInput\.Poll\(\s*enabled \|\| freecam\.Active,\s*!enabled && !freecam\.Active,/);
  const neutralDispatch =
    /if \(freecam\.Active \|\| freecamFrameOwned\)\s*cmd = SourceFreecam\.Neutral\(engineOff, gearDown\);[^\n]*\n\s*LastCommand = cmd;[\s\S]*game\.Step\(cmd\)/;
  assert.match(ui, neutralDispatch);
  assert.doesNotMatch(
    ui.replace('cmd = SourceFreecam.Neutral(engineOff, gearDown);', 'cmd = cmd;'),
    neutralDispatch,
    'freecam sampling cannot waive neutral authoritative ship commands',
  );
  assert.match(ui, /FlightControlsReady\s*&&\s*game\.LocalAlive/);
  assert.match(ui, /flightInput\.ApplyWheels\(throttleInput\)/);
  assert.match(runtimeInput, /InputSystem\.onEvent \+= OnInputEvent/);
  assert.match(runtimeInput, /scroll\.ReadValueFromEvent\(inputEvent,/);
  assert.match(runtimeInput, /ScrollYToBrowserDelta\(m\.scroll\.ReadValue\(\)\.y\)/);

  // Raw browser axes must not be processed by Unity's extra stick deadzone first.
  assert.match(runtimeInput, /leftStick\.ReadUnprocessedValue\(\)/);
  assert.match(runtimeInput, /rightStick\.ReadUnprocessedValue\(\)/);
  assert.doesNotMatch(runtimeInput, /(?:leftStick|rightStick)\.ReadValue\(\)/);
  assert.doesNotMatch(ui, /FlightInputMap\.Combine\(/);
  const removal = ui.slice(
    ui.indexOf('if (previousPad != null && previousPad != pad)'),
    ui.indexOf('previousPad = pad;'),
  );
  assert.ok(removal.includes('throttleInput.Reset()'));
  assert.doesNotMatch(removal, /engineOff\s*=/); // hot-unplug cannot power engines on

  const cmd = [1, 0, 0, 0, 0, 0, -1, false, 0];
  assert.equal(wire([cmd]).inQ[0][6], -0.45);
  assert.equal(wire([cmd], { protocol: legacy }).inQ[0][6], -0.45);
});

// Wrong-source text controls are deliberately separate cases so the all-16 run
// proves each exact sign/index/bypass assertion can actually refuse its mutant.
for (const [label, from, to] of [
  ['left sign', leftY, 'LeftY = releaseGate.StickAllowed(1, left.y) ? left.y : 0,'],
  ['right sign', rightY, 'RightY = releaseGate.StickAllowed(3, right.y) ? right.y : 0,'],
  ['left gate index', leftY, 'LeftY = releaseGate.StickAllowed(0, left.y) ? -left.y : 0,'],
  ['right gate axis', rightY, 'RightY = releaseGate.StickAllowed(3, left.y) ? -right.y : 0,'],
  ['left release bypass', leftY, 'LeftY = -left.y,'],
]) {
  test('reject vertical input wrong source: ' + label, () => {
    const input = fs.readFileSync(nativeInputPath, 'utf8');
    assertNativeVerticalAxes(input);
    assert.ok(input.includes(from), label + ' must mutate installed source');
    const wrong = input.replace(from, to);
    assert.notEqual(wrong, input, label + ' wrong source was not made');
    assert.throws(() => assertNativeVerticalAxes(wrong), assert.AssertionError);
  });
}

test('native boost requires boolean true; browser coercion stays unchanged', () => {
  const cmd = [1, 0, 0, 0, 0, 0, 0, 'false', 0];
  assert.equal(wire([cmd]).inQ[0][7], !fixed);
  assert.equal(wire([cmd], { protocol: legacy }).inQ[0][7], true);
});

test('fractional native flags are rejected instead of truncated into docking/gear', () => {
  const cmd = [1, 0, 0, 0, 0, 0, 0, false, 256.9];
  assert.equal(wire([cmd]).inQ[0][8], fixed ? 0 : 256);
  assert.equal(wire([cmd], { protocol: legacy }).inQ[0][8], 256);
});

test('negative native flags cannot become all valid actions', () => {
  assert.equal(wire([[1, 0, 0, 0, 0, 0, 0, false, -1]]).inQ[0][8], 0);
});
