'use strict';
// Offline current-source regressions: no server, browser, socket or saved data.
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const N = require('../../native-protocol.cjs');
const T = require('three');
const S = require('../../shared.js')(T);
const source = fs.readFileSync(path.join(__dirname, '../../server.js'), 'utf8');
function method(name) {
  const start = source.indexOf('\n  ' + name + '(') + 1;
  const end = source.indexOf('\n  }', start) + 4;
  assert.ok(start > 0 && end > start, 'actual Match.' + name + ' must exist');
  return source.slice(start, end);
}
const browserSource = fs.readFileSync(path.join(__dirname, '../../public/_partB.js'), 'utf8');
const browserStart = browserSource.indexOf('function addShip(info) {');
const browserEnd = browserSource.indexOf('  s.hub =', browserStart);
const browserBody = browserSource.slice(browserSource.indexOf('{', browserStart) + 1, browserEnd);
assert.ok(browserStart >= 0 && browserEnd > browserStart);
const browserInitial = new Function('S', 'T', 'info', browserBody + '\nreturn s;');
function browserShip(s) {
  return browserInitial(S, T, {
    id: s.id,
    name: s.name,
    team: s.team,
    lo: s.lo,
    up: s.up,
    human: !!(s.decoy && s.owner ? s.owner.human : s.human),
    npc: s.npcKind,
    mount: s.mount,
    cargoUnits: s.cargoUnits,
    st: s.mount ? { hp: s.st.hp, sh: s.st.sh } : undefined,
  });
}
const protocol = minor => N.negotiate({ name: 'qub3-native', major: 1, minor }, true).protocol;
const makeShip = (id, native) =>
  S.newShip({
    id,
    team: id === 2 ? 1 : 0,
    lo: S.cleanLo({ hull: 'fighter' }),
    human: { ws: 'peer-' + id, native },
    name: 'Synthetic offline actor',
  });
function fixture(ffa, cloak, objects) {
  const sink = [];
  const rounding = source.slice(source.indexOf('const r2 ='), source.indexOf('const pick ='));
  const C = vm.runInNewContext(
    rounding +
      '\n(class CurrentMatch {\n' +
      ['info', 'bcast', 'sendSnap', 'snap', 'bc', 'objSnap'].map(method).join('\n') +
      '\n})',
    {
      NATIVE: N,
      S,
      wsSend: (ws, text) => sink.push({ ws, text }),
    },
  );
  const m = new C();
  Object.assign(m, { ffa, sector: 'drift', ships: [], beacons: [], tur: [], objs: [], cd: 0, time: 20, score: [0, 0] });
  for (const [id, native] of [
    [1, undefined],
    [2, protocol(2)],
    [3, protocol(3)],
  ]) {
    const s = makeShip(id, native);
    s.alive = true;
    s.hp = 31;
    s.sh = 22;
    s.prot = 0;
    s.ckT = cloak && id === 2 ? 1 : 0;
    s.pos.set(123 + id, 456, 789);
    s.st = { ...s.st, hp: 900.25 + id, sh: 449.34999999999997 };
    m.ships.push(s);
  }
  if (objects) m.objs = [{ id: 99, k: 'm', team: 0, p: new T.Vector3(1, 2, 3), hp: 3, rev: {}, arm: 0 }];
  return { m, sink };
}
test('actor snapshot is optional, native1.3-only and never mutates original wire', () => {
  const ships = [makeShip(1, protocol(3))];
  ships[0].st = { hp: 698.25, sh: 449.34999999999997 };
  const input = { t: 's', s: [Array.from({ length: 22 }, (_, i) => (i === 0 ? 1 : i))] };
  const before = JSON.stringify(input);
  for (const p of [undefined, protocol(0), protocol(1), protocol(2), { minor: 3, features: [] }])
    assert.equal(N.actorSnapshot(input, ships, p, S), input);
  const output = N.actorSnapshot(input, ships, protocol(3), S);
  assert.notEqual(output, input);
  assert.deepEqual(output.s[0].slice(0, 22), input.s[0]);
  assert.equal(output.s[0][22].hp, ships[0].st.hp);
  assert.equal(output.s[0][22].sh, ships[0].st.sh);
  assert.equal(output.s[0][22].visualHp, browserShip(ships[0]).st.hp);
  assert.equal(JSON.stringify(input), before);
  const event = { t: 'e', e: [['rem', 1]] };
  assert.equal(N.actorSnapshot(event, ships, protocol(3), S), event);
});
test('actual Match routing preserves original columns and cloak/object masks in all eight paths', () => {
  for (const ffa of [false, true])
    for (const cloak of [false, true])
      for (const objects of [false, true]) {
        const { m, sink } = fixture(ffa, cloak, objects);
        const input = m.snap(),
          before = JSON.stringify(input);
        m.sendSnap(input);
        assert.equal(sink.length, 3);
        const browser = JSON.parse(sink.find(x => x.ws === 'peer-1').text);
        const legacy = JSON.parse(sink.find(x => x.ws === 'peer-2').text);
        const native = JSON.parse(sink.find(x => x.ws === 'peer-3').text);
        assert.ok(browser.s.every(row => row.length === 22));
        assert.ok(legacy.s.every(row => row.length === 22));
        assert.ok(native.s.every(row => row.length === 23));
        const limits = native.s.map(row => row[22]);
        native.s = native.s.map(row => row.slice(0, 22));
        assert.deepEqual(native, browser, 'same-team browser/native3 preserve identical selected prefix');
        for (let i = 0; i < limits.length; i++)
          assert.deepEqual(limits[i], {
            hp: m.ships[i].st.hp,
            sh: m.ships[i].st.sh,
            visualHp: browserShip(m.ships[i]).st.hp,
          });
        const hidden = browser.s.find(row => row[0] === 2);
        if (cloak) assert.deepEqual(hidden.slice(1, 4), [0, 0, 0]);
        else assert.equal(hidden[1], 125);
        assert.equal(JSON.stringify(input), before);
        sink.length = 0;
        const event = { t: 'e', e: [['rem', 99]] };
        m.bcast(event);
        assert.ok(sink.every(x => x.text === JSON.stringify(event)));
      }
});
test('authoritative limits are not reconstructed from rounded current HP or repaired high water', () => {
  const { m } = fixture(false, false, false);
  const p = protocol(3),
    ship = m.ships[0];
  ship.hp = 30;
  const damaged = N.actorSnapshot(m.snap(), m.ships, p, S).s[0];
  ship.hp = ship.st.hp;
  const repaired = N.actorSnapshot(m.snap(), m.ships, p, S).s[0];
  assert.notEqual(damaged[11], repaired[11]);
  assert.deepEqual(damaged[22], repaired[22]);
  assert.notEqual(damaged[22].hp, damaged[11]);
  ship.st = { hp: 501.125, sh: 123.625 };
  const changed = N.actorSnapshot(m.snap(), m.ships, p, S).s[0];
  assert.deepEqual(changed[22], { ...ship.st, visualHp: browserShip(ship).st.hp });
});

test('browser pirate stage stays original while authoritative readout maximum stays exact', () => {
  const { m } = fixture(false, false, false),
    ship = m.ships[0],
    p = protocol(3);
  S.setLoadout(ship, S.cleanLo({ hull: 'frigate' }));
  ship.st = { ...ship.st, hp: 900 };
  ship.hp = 720;
  const row = N.actorSnapshot(m.snap(), m.ships, p, S).s[0];
  const original = browserShip(ship);
  assert.equal(original.st.hp, 1200);
  assert.equal(row[22].visualHp, 1200);
  assert.equal(row[22].hp, 900);
  const stage = (hp, max) => (hp / max < 0.25 ? 3 : hp / max < 0.5 ? 2 : hp / max < 0.75 ? 1 : 0);
  assert.equal(stage(row[11], row[22].visualHp), 1);
  assert.equal(stage(row[11], row[22].hp), 0, 'independent actual-max policy counterexample');
  const before = JSON.stringify(ship.st);
  const random = Math.random;
  try {
    Math.random = () => {
      throw Error('presentation must not consume game RNG');
    };
    assert.equal(N.actorSnapshot(m.snap(), m.ships, p, S).s[0][22].visualHp, 1200);
  } finally {
    Math.random = random;
  }
  assert.equal(JSON.stringify(ship.st), before, 'presentation mutated authoritative stats');
});
