'use strict';
// Source-only, no sockets/data. QUB3_REVIEW_SOURCE=/path/to/reviewed/checkout node --test this-file
// Exact runtime hash guards fail closed; review relevant changes before updating pins.
// The output-only auth-test preimage guard is omitted: that unused test file is intentionally extended here.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = process.env.QUB3_REVIEW_SOURCE || path.resolve(__dirname, '../..');
const hashes = {
  'native-protocol.cjs': '24032982bd74c0d980ff8c47d1be3d748ba000e91c641e4c60be09b27b20a6d6',
  'server.js': 'f4da7f758ce4af42272b9644932416d7b64b0fc402294e66b71e84a470efc62e',
  'shared.js': '0fd147a7c933166d288da229da20e8e6a5711a8fdfb0612052fcc338f4e416fd',
};
const { current, admit } = require('./source-admission.cjs');
for (const [name, expected] of Object.entries(hashes)) admit(root, name, expected);
const N = require(path.join(root, 'native-protocol.cjs'));
const T = require(path.join(root, 'node_modules/three'));
const S = require(path.join(root, 'shared.js'))(T);
const source = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
const between = (start, end) => {
  const i = source.indexOf(start),
    j = source.indexOf(end, i + start.length);
  assert.ok(i >= 0 && j > i, `server source markers: ${start}, ${end}`);
  assert.equal(source.indexOf(start, i + 1), -1, `unique server start: ${start}`);
  return source.slice(i, j);
};
// Execute the actual handler, including the real alive/end, MID, spawn, queue, and target guards.
const handler = new Function(
  'm',
  'M',
  's',
  'c',
  'S',
  'NATIVE',
  'num',
  `if (!s.alive || M.end) return;\n${between("  if (m.t === 'in') {", '  // shots and hits are no longer reported')}`,
);
const num = new Function(`return (${between('const num = ', ';').slice('const num = '.length)})`)();
const p = minor => N.negotiate({ name: N.NAME, major: N.MAJOR, minor }, true).protocol;
const cmd = (flags = 3, seq = 1, aim = [0, 0, -1, 0, 0, -1]) => [seq, 0, 0, 0, 0, 0, 0.8, false, flags, 0, ...aim];
const msg = (commands = [cmd()], target = 55) => ({ t: 'in', mid: 41, sp: 7, c: commands, tg: target });
function receive(message = msg(), { minor = 4, native = true, alive = true, end = false, prior = null, ships } = {}) {
  const c = { native: native ? p(minor) : null };
  const s = { alive, spawnN: 7, inLast: 0, inQ: [], human: c, team: 0, tgt: prior };
  const enemy = { id: 55, alive: true, team: 1, engineOff: false, ckT: 0 };
  const ally = { id: 56, alive: true, team: 0 };
  const M = { id: 41, end, ships: ships || [enemy, ally] };
  handler(message, M, s, c, S, N, num);
  return { s, c, enemy, M };
}
test('real negotiation: explicit 1.4, default 1.2 and sector 1.3 stay fire-free', () => {
  assert.equal(N.MINOR, current ? 13 : 11);
  assert.deepEqual(N.negotiate(undefined, false), { legacy: true });
  for (const bad of [
    null,
    {},
    [],
    '1.4',
    { name: N.NAME, major: 2, minor: 4 },
    ...[-1, 4.1, '4', null, NaN, Infinity, 2 ** 53].map(minor => ({ name: N.NAME, major: 1, minor })),
  ])
    assert.ok(N.negotiate(bad, true).error, JSON.stringify(bad));
  assert.ok(N.negotiate({ name: N.NAME, major: 1, minor: 4 }, false).error);
  for (const minor of [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]) {
    const n = p(minor),
      fire = minor >= 4;
    assert.equal(n.minor, Math.min(minor, 11));
    assert.equal(n.features.includes('combat-fire'), fire);
    assert.equal(
      N.inputMask(n),
      64 | 128 | 512 | (minor >= 1 ? 256 : 0) | (fire ? 3 : 0) | (minor >= 5 ? 28 : 0) | (minor >= 6 ? 32 : 0),
    );
    assert.equal(N.inputMask(n) & (4 | 8 | 16), minor >= 5 ? 28 : 0);
    assert.equal(N.inputMask(n) & 32, minor >= 6 ? 32 : 0);
    for (const operation of ['in', 'ping', 'sector', 'leave']) assert.equal(N.allows(n, operation), true);
    for (const operation of ['respawn', 'shot', 'tp']) assert.equal(N.allows(n, operation), false);
    assert.equal(N.allows(n, 'hack'), minor >= 10);
    assert.equal(N.allows(n, 'queue'), minor >= 9);
    assert.equal(N.allows(n, 'chat'), minor >= 8);
    assert.equal(N.allows(n, 'fishx'), minor >= 6);
  }
  assert.equal(N.inputMask({ ...p(4), features: [] }) & 3, 0);
  assert.equal(N.inputMask({ ...p(3), features: ['combat-fire'] }) & 3, 0);
  assert.equal(N.allows(p(2), 'rimok'), false);
  assert.equal(N.allows(p(3), 'rimok'), true);
  assert.equal(N.allows(p(4), 'rimok'), true);
});
test('actual input handler retains old masks and accepts only capability-gated fire', () => {
  const all = 1 | 2 | 4 | 8 | 16 | 32 | 64 | 128 | 256 | 512;
  for (const minor of [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]) {
    const { s } = receive(msg([cmd(all)]), { minor });
    // This synthetic ship has NO admitted sector/tool fit: tool32 must also clear primary/secondary.
    const expected = N.inputMask(p(minor));
    assert.equal(s.inQ[0][8], minor >= 6 ? expected & ~(32 | 1 | 2) : expected);
  }
  assert.equal(
    receive(msg([cmd(all)]), { native: false }).s.inQ[0][8],
    all & (511 | S.THROTTLE_STOP_FLAG),
    'browser mask remains original; it is not native 1.4',
  );
  const uncap = { native: { ...p(4), features: [] } };
  const s = { alive: true, spawnN: 7, inQ: [], human: uncap, team: 0 };
  handler(msg([cmd(3)], 55), { id: 41, ships: [{ id: 55, team: 1, alive: true }] }, s, uncap, S, N, num);
  assert.equal(s.inQ[0][8] & 3, 0);
  assert.equal(s.tgt, undefined, 'without combat-fire target packet does not change lock');
});
test('actual input gate rejects malformed flags/aim/seq/spawn/MID and caps queues', () => {
  for (const flags of [-1, 1.5, '3', null, {}, NaN, Infinity, 2 ** 53]) {
    const { s } = receive(msg([cmd(flags)]));
    assert.equal(s.inQ[0][8], 0, String(flags));
  }
  const good = receive(msg([cmd(3, 1, [0.1, 0, -0.995, 0, 0, -1])])).s.inQ[0];
  assert.equal(good[8], 3);
  assert.equal(good.length, 16);
  const malformed = receive(msg([cmd(1, 1, [NaN, Infinity, 'bad', 0, 0, -1])])).s.inQ[0];
  assert.deepEqual(malformed.slice(10, 13), [0, 0, 0]);
  assert.deepEqual(S.cmdAim({ q: new T.Quaternion() }, malformed, 10, new T.Vector3()).toArray(), [0, 0, -1]);
  const ship = { q: new T.Quaternion() },
    aim = xyz => S.cmdAim(ship, cmd(3, 1, xyz), 10, new T.Vector3()).clone();
  for (const xyz of [
    [0, 0, 1],
    [0, 0, -0.1],
    [10, 0, -1],
    [NaN, 0, -1],
  ])
    assert.ok(aim(xyz).distanceTo(aim([0, 0, -1])) < 1e-9, `actual aim guard ${xyz}`);
  assert.ok(aim([0.1, 0, -0.995]).distanceTo(aim([0, 0, -1])) > 0.05);
  for (const patch of [{ mid: 42 }, { mid: undefined }, { sp: 8 }, { sp: '7' }, { c: {} }])
    assert.equal(receive({ ...msg(), ...patch }).s.inQ.length, 0, JSON.stringify(patch));
  for (const opts of [{ alive: false }, { end: true }]) assert.equal(receive(msg(), opts).s.inQ.length, 0);
  for (const seq of [0, -1, '1', 1.5, Number.MAX_SAFE_INTEGER + 1, NaN])
    assert.equal(receive(msg([cmd(3, seq)])).s.inQ.length, 0, String(seq));
  const { s } = receive(msg([cmd(3, 2), cmd(3, 2), cmd(3, 1), cmd(3, 3)]));
  assert.deepEqual(
    s.inQ.map(c => c[0]),
    [2, 3],
  );
  assert.equal(s.inLast, 3);
  assert.equal(receive(msg(Array.from({ length: 100 }, (_, i) => cmd(3, i + 1)))).s.inQ.length, 40);
  const queue = receive(msg(Array.from({ length: 40 }, (_, i) => cmd(3, i + 1))));
  for (let n = 1; n <= 2; n++)
    handler(msg(Array.from({ length: 40 }, (_, i) => cmd(3, 40 * n + i + 1))), queue.M, queue.s, queue.c, S, N, num);
  assert.equal(queue.s.inQ.length, 90);
  assert.equal(queue.s.inQ[0][0], 31);
  assert.equal(
    receive({ ...msg(), mid: 42 }, { minor: 2 }).s.inQ.length,
    1,
    'MID guard is negotiated 1.3+, not an invented global check',
  );
  assert.equal(receive({ ...msg(), mid: 42 }, { native: false }).s.inQ.length, 1);
});
test('target 0 clears old target; bad IDs, allies, dead, shutdown and cloak cannot set it', () => {
  const prior = { id: 99, alive: true, team: 1 };
  assert.equal(receive(msg([cmd(1)], 0), { prior }).s.tgt, null);
  for (const target of [-1, '55', 55.5, null, {}, NaN, Infinity, 2 ** 53, 999, 56]) {
    const { s } = receive(msg([cmd(1)], target), { prior });
    assert.equal(
      s.tgt,
      typeof target === 'number' && Number.isSafeInteger(target) && target >= 0 ? null : prior,
      `invalid IDs leave old lock unchanged; valid missing/ally IDs clear it: ${String(target)}`,
    );
  }
  for (const mutation of [{ alive: false }, { engineOff: true }, { ckT: 1 }, { team: 0 }]) {
    const enemy = { id: 55, alive: true, team: 1, ...mutation };
    assert.equal(receive(msg(), { ships: [enemy], prior }).s.tgt, null, JSON.stringify(mutation));
    if ('ckT' in mutation || 'engineOff' in mutation || mutation.alive === false)
      assert.equal(S.targetable(enemy), false);
  }
  assert.equal(receive(msg(), { prior }).s.tgt?.id, 55);
  assert.equal(
    receive(msg([cmd(1)], 55.5), { minor: 3, prior }).s.tgt,
    null,
    '1.3 old finite-number behavior is intentionally not tightened',
  );
  assert.equal(receive(msg([cmd(1)], 0), { native: false, prior }).s.tgt, null);
});
test('optional actor row22 remains opt-in from 1.3 through 1.4, original snapshot untouched', () => {
  // Real shared rules (not a hand-written actorDamageMaximum); fixture is intentionally not a wire/auth claim.
  const lo = S.cleanLo({ hull: 'fighter', wep: 'laser' });
  const a = { id: 77, st: S.stats(lo, {}, true), lo, up: {}, r: 20 };
  const row = [77, ...Array(21).fill(0)];
  const snap = { t: 's', s: [row] };
  for (const minor of [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]) {
    const result = N.actorSnapshot(snap, [a], p(minor), S);
    if (minor < 3) assert.equal(result, snap);
    else {
      assert.notEqual(result, snap);
      assert.equal(result.s[0].length, 23);
      assert.equal(result.s[0][22].hp, a.st.hp);
      assert.equal(result.s[0][22].sh, a.st.sh);
      assert.ok(Number.isFinite(result.s[0][22].visualHp) && result.s[0][22].visualHp > 0);
    }
    assert.equal(row.length, 22);
  }
  assert.equal(N.actorSnapshot(snap, [a], null, S), snap);
  assert.equal(N.actorSnapshot(snap, [a], { ...p(4), features: [] }, S), snap);
  assert.equal(N.actorSnapshot({ t: 'm', s: [row] }, [a], p(4), S).s[0].length, 22);
});

if (current)
  test('current 1.12/1.13 additive admission preserves combat authorization and queue guards', () => {
    for (const minor of [12, 13]) {
      const protocol = p(minor);
      assert.equal(protocol.minor, minor);
      assert.equal(N.inputMask(protocol), N.inputMask(p(11)));
      for (const operation of ['in', 'ping', 'sector', 'leave', 'queue', 'hack', 'fishx'])
        assert.equal(N.allows(protocol, operation), true);
      for (const operation of ['respawn', 'shot', 'tp']) assert.equal(N.allows(protocol, operation), false);
      assert.equal(N.allows(protocol, 'trial'), minor === 13);
      assert.equal(N.allows(protocol, 'tutorial'), true);
      const accepted = receive(msg([cmd(3)]), { minor });
      assert.equal(accepted.s.inQ[0][8], 3);
      assert.equal(accepted.s.tgt.id, 55);
      for (const patch of [{ mid: 42 }, { sp: 8 }])
        assert.equal(receive({ ...msg(), ...patch }, { minor }).s.inQ.length, 0);
      for (const options of [{ alive: false }, { end: true }])
        assert.equal(receive(msg(), { minor, ...options }).s.inQ.length, 0);
      assert.equal(receive(msg([cmd(3, 0)]), { minor }).s.inQ.length, 0);
      const uncap = { ...protocol, features: [] };
      assert.equal(N.inputMask(uncap) & 3, 0);
    }
  });
