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
  assert.equal(N.negotiate({ name: N.NAME, major: 1, minor: 9 }, true).protocol.minor, 9);
  assert.equal(N.negotiate({ name: N.NAME, major: 1, minor: 5 }, true).protocol.minor, 5);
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

test('native sector minor3 is additive and never enables weapons, skills or unsupported actions', () => {
  for (const minor of [0, 1, 2, 3]) {
    const protocol = N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol;
    assert.equal(protocol.minor, minor);
    assert.equal(protocol.features.includes('sector-travel'), minor === 3);
    assert.equal(N.allows(protocol, 'rimok'), minor === 3);
    assert.equal(N.inputMask(protocol), 64 | 128 | 512 | (minor >= 1 ? 256 : 0));
    assert.equal(N.inputMask(protocol) & 63, 0, 'sector travel does not enable weapons or skills');
    for (const operation of ['queue', 'fishx', 'hack', 'practice', 'chat', 'tp', 'worldtest'])
      assert.equal(N.allows(protocol, operation), false);
  }
  const protocol = N.negotiate({ name: N.NAME, major: 1, minor: 3 }, true).protocol;
  assert.equal(N.allows({ ...protocol, features: [] }, 'rimok'), false);
});

test('native sector world metadata is explicit3 opt-in while legacy wire remains unchanged', () => {
  const T = require('three'),
    S = require('./shared.js')(T);
  const match = {
    id: 7,
    mode: 'hub',
    sector: 'haven',
    bound: 4600,
    gates: [],
    clouds: [],
    rocks: [
      {
        id: 11,
        c: new T.Vector3(10, 20, 30),
        r: 40,
        idx: new Map(),
        tint: 2,
        vox: Int8Array.from([0, 0, 0, 3, 1, 0, 0, 0]),
      },
    ],
  };
  for (const minor of [0, 1, 2, 3]) {
    const protocol = N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol;
    const messages = [...N.world(S, match, protocol)],
      begin = messages[0],
      body = messages[1].body;
    assert.equal(begin.mid, 7);
    assert.equal(begin.begin, true);
    assert.equal(messages.at(-1).end, true);
    if (minor === 3) {
      assert.equal(begin.sector, 'haven');
      assert.equal(begin.bodyCount, 1);
      assert.equal(begin.voxelIntegers, 8);
      assert.deepEqual(begin.clouds, []);
      assert.equal(body.sourceKind, 'asteroid');
      assert.equal(body.sourceId, 11);
      assert.equal(body.tint, 2);
      assert.equal(body.voxelIntegers, 8);
    } else {
      for (const key of ['sector', 'bodyCount', 'voxelIntegers', 'clouds'])
        assert.equal(Object.hasOwn(begin, key), false, 'old begin must not gain ' + key);
      for (const key of ['sourceKind', 'sourceId', 'tint', 'voxelIntegers'])
        assert.equal(Object.hasOwn(body, key), false, 'old body must not gain ' + key);
    }
    assert.deepEqual(
      messages.filter(m => m.vox).flatMap(m => m.vox),
      Array.from(match.rocks[0].vox),
    );
  }
});

// 1.4 is an additive trigger capability, not client gameplay authority.
test('native combat minor4 grants only two ordinary triggers and preserves lower minors', () => {
  const p = N.negotiate({ name: N.NAME, major: 1, minor: 4 }, true).protocol;
  assert.equal(p.minor, 4);
  assert.ok(p.features.includes('combat-fire'));
  assert.ok(p.features.includes('sector-travel'));
  assert.equal(N.inputMask(p), 64 | 128 | 256 | 512 | 3);
  assert.equal(N.inputMask(p) & (4 | 8 | 16 | 32), 0);
  assert.equal(N.inputMask({ ...p, features: p.features.filter(f => f !== 'combat-fire') }) & 3, 0);
  for (const minor of [0, 1, 2, 3]) {
    const old = N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol;
    assert.equal(old.features.includes('combat-fire'), false);
    assert.equal(N.inputMask(old) & 3, 0);
  }
  for (const operation of [
    'fire',
    'hit',
    'damage',
    'respawn',
    'queue',
    'fishx',
    'hack',
    'practice',
    'chat',
    'tp',
    'worldtest',
  ])
    assert.equal(N.allows(p, operation), false, operation);
});

test('native skills minor5 adds only three source request bits', () => {
  for (const minor of [0, 1, 2, 3, 4, 5]) {
    const p = N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol;
    assert.equal(p.features.includes('skill-requests'), minor >= 5);
    assert.equal(N.inputMask(p) & 28, minor >= 5 ? 28 : 0);
    assert.equal(N.inputMask(p) & 32, 0);
  }
  const p = N.negotiate({ name: N.NAME, major: 1, minor: 5 }, true).protocol;
  assert.equal(N.inputMask({ ...p, features: p.features.filter(f => f !== 'skill-requests') }) & 28, 0);
  for (const operation of ['fishx', 'fishTagKeepMark', 'queue', 'practice'])
    assert.equal(N.allows(p, operation), false);
});

test('composed exact eight and nine inherit real hosts, never invent competitive permission', () => {
  const handshake = minor => N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol;
  const old = handshake(6),
    mining = handshake(7),
    social = handshake(8),
    match = handshake(9);
  assert.deepEqual(mining.features.slice(0, old.features.length), old.features);
  assert.deepEqual(social.features.slice(0, mining.features.length), mining.features);
  assert.deepEqual(match.features.slice(0, social.features.length), social.features);
  assert.equal(social.features.at(-1), 'sector-social');
  assert.equal(match.features.at(-1), 'competitive-match');
  for (const minor of [6, 7, 8, 9]) assert.equal(N.inputMask(handshake(minor)), N.inputMask(old));
  // Competitive queue requires the original composed hosts, not every additive
  // advertised feature. Account naming is separately scoped to pname.
  const requiredMatchFeatures = [
    'hub-flight',
    'account-cookie',
    'world-chunks',
    'ack-replay',
    'hub-docking',
    'hub-services',
    'sector-travel',
    'combat-fire',
    'skill-requests',
    'fishing-intent',
    'mining-intent',
    'sector-social',
    'competitive-match',
  ];
  for (const op of ['queue', 'cancel', 'practice', 'duelchallenge', 'duelaccept', 'duelcancel']) {
    for (const minor of [6, 7, 8]) assert.equal(N.allows(handshake(minor), op), false, `${minor} ${op}`);
    assert.equal(N.allows(match, op), true, op);
    for (const flag of requiredMatchFeatures)
      assert.equal(
        N.allows({ ...match, features: match.features.filter(x => x !== flag) }, op),
        false,
        `${op} without required ${flag}`,
      );
    assert.equal(N.allows({ ...match, minor: 8 }, op), false, op);
  }
  const withoutNaming = { ...match, features: match.features.filter(x => x !== 'account-naming') };
  assert.equal(N.allows(withoutNaming, 'pname'), false, 'naming requires its distinct capability');
  assert.equal(N.allows(withoutNaming, 'chat'), true, 'social does not require account-naming');
  assert.equal(N.allows(withoutNaming, 'queue'), true, 'competitive does not require account-naming');
  const withoutCookie = { ...match, features: match.features.filter(x => x !== 'account-cookie') };
  assert.equal(N.allows(withoutCookie, 'pname'), false, 'naming still requires the account cookie');
  assert.equal(N.allows(withoutCookie, 'chat'), false, 'social still requires the account cookie');
  assert.equal(N.allows(withoutCookie, 'queue'), false, 'competitive still requires the account cookie');
  for (const op of ['chat', 'pcreate', 'pjoin', 'pleave', 'pinvite']) {
    assert.equal(N.allows(mining, op), false, op);
    assert.equal(N.allows(social, op), true, op);
    assert.equal(N.allows(match, op), true, op);
  }
  for (const op of ['ready', 'rank', 'score', 'over', 'tutorial', 'trial', 'damage', 'admin', 'worldtest'])
    assert.equal(N.allows(match, op), false, op);
  assert.equal(N.allows({ minor: 9, features: ['competitive-match'] }, 'queue'), false);
  assert.equal(N.allows({ ...old, minor: 9 }, 'queue'), false);
});

test('nine arena serialization is gated without changing sector world or legacy shape', () => {
  const T = require('three');
  const S = require('./shared.js')(T);
  const old = N.negotiate({ name: N.NAME, major: 1, minor: 6 }, true).protocol;
  const match = N.negotiate({ name: N.NAME, major: 1, minor: 9 }, true).protocol;
  const rocks = S.genArena(1001);
  const arena = { id: 1001, mode: 'tdm', sector: undefined, seed: 1001, rocks, beacons: [] };
  assert.throws(() => [...N.world(S, arena, old)], /Unknown native sector/);
  const frames = [...N.world(S, arena, match)];
  assert.equal(frames[0].sector, 'tdm');
  assert.equal(frames[0].bound, S.ARENA);
  assert.equal(frames[0].bodyCount, rocks.length);
  assert.deepEqual(frames[0].clouds, []);
  assert.deepEqual(frames[0].gates, []);
  assert.deepEqual(
    frames.filter(x => x.body).map(x => x.body.sourceId),
    rocks.map(x => x.id),
  );
  for (let i = 0; i < rocks.length; i++)
    assert.deepEqual(
      frames.filter(x => x.id === i && x.vox).flatMap(x => x.vox),
      Array.from(rocks[i].vox),
    );
  assert.throws(() => [...N.world(S, { ...arena, mode: 'tut' }, match)], /Unknown native sector/);
  assert.throws(() => [...N.world(S, { ...arena, sector: 'invented' }, match)], /Unknown native sector/);
});

test('composed 7–12 inherits real capabilities and refuses incomplete higher hosts', () => {
  const protocol = minor => N.negotiate({ name: N.NAME, major: 1, minor }, true).protocol;
  const requirements = [
    'fishing-intent',
    'mining-intent',
    'sector-social',
    'competitive-match',
    'salvage-intent',
    'race-intent',
  ];
  for (const minor of [2, 6, 7, 8, 9, 10, 11]) {
    const p = protocol(minor);
    assert.equal(p.minor, minor);
    for (let i = 0; i < requirements.length; ++i)
      assert.equal(p.features.includes(requirements[i]), minor >= i + 6, `${minor}: ${requirements[i]}`);
    assert.equal(N.allows(p, 'chat'), minor >= 8);
    assert.equal(N.allows(p, 'queue'), minor >= 9);
    assert.equal(N.allows(p, 'hack'), minor >= 10);
    for (const forged of ['race', 'rboard', 'hackgrant', 'ready', 'tutorial'])
      assert.equal(N.allows(p, forged), false, `${minor} cannot claim ${forged}`);
  }
  const twelve = protocol(12);
  assert.equal(twelve.minor, 12, 'explicit tutorial 12 only');
  for (const feature of [...requirements, 'tutorial-intent'])
    assert.equal(twelve.features.includes(feature), true, `12 inherits ${feature}`);
  assert.equal(N.allows(twelve, 'tutorial'), true);
  assert.equal(N.allows(twelve, 'tutoffer'), true);
  assert.equal(N.allows(twelve, 'tutdone'), true);
  for (const feature of ['hub-flight', 'ack-replay', ...requirements, 'tutorial-intent']) {
    const incomplete = { ...twelve, features: twelve.features.filter(x => x !== feature) };
    assert.equal(N.allows(incomplete, 'tutdone'), false, `12 cannot omit ${feature}`);
  }
  assert.equal(N.allows(protocol(11), 'tutorial'), false, '11 remains unchanged');
  assert.equal(N.inputMask(twelve), N.inputMask(protocol(11)), 'lesson does not expand input mask');
  const eleven = protocol(11);
  const match = { id: 12, sector: 'haven' },
    ship = { spawnN: 3 };
  const original = { t: 'race', k: 'go' };
  assert.deepEqual(N.racePublication(eleven, match, ship, original), { ...original, mid: 12, sp: 3, sector: 'haven' });
  assert.deepEqual(
    N.racePublication(twelve, match, ship, original),
    { ...original, mid: 12, sp: 3, sector: 'haven' },
    '12 inherits 11 server-authored race scope',
  );
  assert.equal(
    N.salvageReceipt(twelve, match, ship, { t: 'hk' }).mid,
    match.id,
    '12 inherits 10 server-authored salvage scope',
  );
  for (const missing of requirements.slice(0, 5).concat(['hub-services', 'combat-fire', 'ack-replay'])) {
    const broken = { ...eleven, features: eleven.features.filter(x => x !== missing) };
    assert.equal(N.allows(broken, 'hack'), false, `incomplete ${missing} cannot hack`);
    assert.equal(
      N.racePublication(broken, match, ship, original),
      original,
      `incomplete ${missing} cannot publish a scoped race`,
    );
  }
  const noRace = { ...eleven, features: eleven.features.filter(x => x !== 'race-intent') };
  assert.equal(N.racePublication(noRace, match, ship, original), original);
  assert.equal(N.salvageReceipt(protocol(9), match, ship, { t: 'hk' }).mid, undefined);
  assert.equal(N.salvageReceipt(protocol(10), match, ship, { t: 'hk' }).mid, match.id);
  assert.equal(N.inputMask(protocol(11)), N.inputMask(protocol(6)));
  assert.deepEqual(N.negotiate(undefined, false), { legacy: true });
});
