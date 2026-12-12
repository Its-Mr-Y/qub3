const { test } = require('node:test'),
  assert = require('node:assert/strict'),
  N = require('./native-protocol.cjs');
test('native handshake rejects unsupported versions and is disabled by default', () => {
  for (const input of [
    null,
    {},
    [],
    { name: 'other', major: 1, minor: 0 },
    { name: N.NAME, major: 2, minor: 0 },
    { name: N.NAME, major: 1, minor: -1 },
    { name: N.NAME, major: 1, minor: 0.5 },
  ])
    assert.ok(N.negotiate(input, true).error);
  assert.ok(N.negotiate({ name: N.NAME, major: 1, minor: 0 }, false).error);
  assert.deepEqual(N.negotiate(undefined, false), { legacy: true });
  assert.equal(N.negotiate({ name: N.NAME, major: 1, minor: 5 }, true).protocol.minor, 2);
});
test('native docking is opt-in minor 1 and never enables combat flags', () => {
  const old = N.negotiate({ name: N.NAME, major: 1, minor: 0 }, true).protocol;
  const current = N.negotiate({ name: N.NAME, major: 1, minor: 1 }, true).protocol;
  assert.equal(old.minor, 0);
  assert.ok(!old.features.includes('hub-docking'));
  assert.ok(current.features.includes('hub-docking'));
  assert.equal(N.inputMask(old), 64 | 128 | 512);
  assert.equal(N.inputMask(current), 64 | 128 | 256 | 512);
  assert.equal(N.inputMask(current) & 63, 0);
});
test('native world chunks preserve exact voxel order and stay bounded', () => {
  const T = require('three'),
    S = require('./shared.js')(T),
    vox = Int8Array.from({ length: 12000 }, (_, i) => i % 63);
  const M = {
    id: 7,
    mode: 'hub',
    bound: 3300,
    gates: [],
    rocks: [{ c: new T.Vector3(10, 20, 30), r: 40, idx: new Map(), vox }],
  };
  const messages = [...N.world(S, M)];
  assert.equal(messages[0].begin, true);
  assert.equal(messages.at(-1).end, true);
  assert.equal(messages[1].body.kind, 'voxels');
  assert.deepEqual(
    messages.filter(m => m.vox).flatMap(m => m.vox),
    Array.from(vox),
  );
  for (const m of messages) assert.ok(Buffer.byteLength(JSON.stringify(m)) < 262144);
});

test('native station minor2 is an explicit dock-services capability, not all gameplay', () => {
  const current = N.negotiate({ name: N.NAME, major: 1, minor: 2 }, true).protocol;
  assert.ok(current.features.includes('hub-services'));
  assert.match(current.catalogHash, /^[0-9a-f]{64}$/);
  for (const operation of N.serviceOperations) {
    assert.ok(N.allows(current, operation), operation);
    for (const minor of [0, 1])
      assert.equal(N.allows(N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol, operation), false);
  }
  for (const operation of ['queue', 'fishx', 'hack', 'practice', 'chat', 'tp', 'worldtest'])
    assert.equal(N.allows(current, operation), false);
  assert.equal(N.inputMask(current) & 63, 0, 'station capability never grants weapons or skills');
  assert.equal(N.allows({ ...current, features: [] }, 'buy'), false, 'missing feature fails closed');
});
