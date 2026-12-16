'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const crypto = require('node:crypto');
const path = require('node:path');
const root = process.env.QUB3_SOURCE || path.resolve(__dirname, '../../..');
const files = {
  'public/_partB.js': 'dd6c110fd2f79f1bdf31c054ef5260d6e5fb17d4d4954b068d0505d6c0cbda31',
  'shared.js': '5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa',
};
const { current, admit } = require('../../../native/tools/source-admission.cjs');
const src = {};
for (const [file, sha] of Object.entries(files)) {
  src[file] = admit(root, file, sha).toString();
  console.log(
    (current ? 'CURRENT ' : 'SHA256 ') + file + ' ' + crypto.createHash('sha256').update(src[file]).digest('hex'),
  );
}
const browser = src['public/_partB.js'],
  server = fs.readFileSync(path.join(root, 'server.js'), 'utf8');
function block(start, end) {
  const a = browser.indexOf(start),
    b = browser.indexOf(end, a + start.length);
  assert.ok(a >= 0 && b > a, 'browser function extraction ' + start);
  return browser.slice(a, b);
}
test(
  current
    ? 'current killLocal: kills, duplicate, overload and removed whale cause'
    : 'execute actual killLocal with own death, other kill, whale and duplicate',
  () => {
    let feeds = [],
      messages = [],
      explosions = 0,
      rumbleCount = 0;
    const ship = (id, name) => ({
      id,
      name,
      alive: true,
      pos: { clone: () => ({ x: id }) },
      q: { clone: () => ({ q: id }) },
      mesh: { visible: true },
      shimmer: { visible: true },
      trail: { l: { visible: true } },
      vel: {},
      tgt: null,
    });
    const P = ship(1, 'Me'),
      enemy = ship(2, 'Rival'),
      other = ship(3, 'Wing');
    const G = { ships: [P, enemy, other], peach: null, confirmedDock: false };
    const $ = () => ({
      set textContent(v) {
        messages.push(v);
      },
    });
    const kill = new Function(
      'P',
      'G',
      'explode',
      'addFeed',
      'feedText',
      'centerMsg',
      'sfx',
      'rumble',
      'setConfirmedDock',
      'refreshDockServices',
      'peachTrailClear',
      '$',
      block('function killLocal(', 'function onEnd(') + '\nreturn killLocal;',
    )(
      P,
      G,
      () => explosions++,
      (k, v) => feeds.push([k?.name || null, v.name]),
      (v, t) => feeds.push(v.name + t),
      (...args) => messages.push(args.join('|')),
      () => {},
      () => rumbleCount++,
      () => {},
      () => {},
      () => {},
      $,
    );
    kill(other, P, 0);
    assert.deepEqual(feeds[0], ['Me', 'Wing']);
    assert.equal(other.alive, false);
    kill(other, P, 0);
    assert.equal(feeds.length, 1); // original idempotent guard
    kill(P, enemy, 2);
    assert.equal(P.alive, false);
    assert.equal(G.deathBy, enemy);
    assert.equal(G.killSlot, 2);
    assert.equal(G.deathT, 0);
    assert.equal(G.killer, enemy);
    assert.equal(explosions, 2);
    kill(P, enemy, 2);
    assert.equal(feeds.length, 2);
    assert.equal(rumbleCount, 2); // one kill rumble + one own death rumble
    const another = ship(4, 'Victim');
    G.ships.push(another);
    if (current) {
      kill(another, null, 0, 'overload');
      assert.equal(explosions, 3);
      assert.equal(feeds.at(-1), 'Victim lost their ship to an engine overload');
      kill(another, null, 0, 'overload');
      assert.equal(explosions, 3, 'overload is idempotent');
      P.alive = true;
      kill(P, null, 0, 'overload');
      assert.equal(explosions, 4);
      assert.equal(G.deathBy, null);
      assert.ok(messages.includes('Engine overload|Boost and air brake held together|3'));
      const legacyCause = ship(5, 'Legacy whale');
      G.ships.push(legacyCause);
      kill(legacyCause, null, 0, true);
      assert.equal(explosions, 5, 'removed boolean whale cause cannot suppress explosion');
      assert.deepEqual(feeds.at(-1), [null, 'Legacy whale']);
      assert.equal(
        messages.some(m => m.includes('Swallowed')),
        false,
      );
    } else {
      kill(another, null, 0, true);
      assert.equal(explosions, 2);
      assert.equal(feeds.at(-1), 'Victim was swallowed by the space whale');
    }
  },
);
test('execute browser HUD server-countdown expression; no client respawn command', () => {
  const line = browser.match(/const sm = (`\$\{G\.deathBy \?[^\n]+`);/);
  assert.ok(line, 'source HUD countdown template');
  const format = new Function('G', 'P', 'return ' + line[1]);
  assert.equal(format({ deathBy: { name: 'Rival' } }, { respawnT: 5.01 }), 'by Rival · respawn in 6');
  assert.equal(format({ deathBy: null }, { respawnT: 0 }), 'respawn in 0');
  assert.match(browser, /P\.respawnT = a\[15\]/);
  assert.match(server, /s\.respawn = s\.human \? S\.RESPAWN/);
  assert.match(src['shared.js'], /RESPAWN = 6/);
  assert.match(server, /s\.respawn -= dt;[\s\S]{0,150}if \(s\.respawn <= 0 && !this\.end\)/);
  assert.match(server, /if \(s\.homeDead\) out\.push\(s\);[\s\S]{0,60}else this\.spawn\(s\)/);
  assert.match(server, /this\.bcast\(\{ t: 'e', e: this\.ev \}\);[\s\S]{0,200}this\.snap\(\)/);
  assert.doesNotMatch(server, /m\.t === 'respawn'/); // worldtest action is TESTHOOK-only, not a native feature.
});
