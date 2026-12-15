'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const vm = require('node:vm');
const root = path.resolve(__dirname, '../..');
const partB = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const partC = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
assert.equal(
  crypto.createHash('sha256').update(partB).digest('hex'),
  'cbab4cc44ddc9da1005aeb2e34421c539dbbf6555b2ea6262fa4c9fe29318def',
);
assert.equal(
  crypto.createHash('sha256').update(partC).digest('hex'),
  '016028f5c336df107190d570556d13de9114601614fbc67d83abfdbf1ff5e40b',
);
const game = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/Game.cs'), 'utf8');
const native = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeHapticOutput.cs'), 'utf8');
const queue = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/SourceHaptics.cs'), 'utf8');

test('execute original browser rumble policy with enabled, missing, throwing and rejected actuators', async () => {
  const original = partC.match(/function rumble\(strong, weak, ms\) \{[\s\S]*?\n\}/);
  assert(original);
  const calls = [];
  const ctx = {
    me: { set: { rumble: true } },
    PAD: {
      gp: {
        vibrationActuator: {
          playEffect: (kind, values) => {
            calls.push([kind, values.duration, values.strongMagnitude, values.weakMagnitude]);
            return Promise.resolve();
          },
        },
      },
    },
  };
  vm.runInNewContext(original[0], ctx);
  ctx.rumble(0.2, 0.5, 150);
  ctx.rumble(1, 1, 500);
  ctx.rumble(0.15, 0.3, 120);
  assert.deepEqual(calls, [
    ['dual-rumble', 150, 0.2, 0.5],
    ['dual-rumble', 500, 1, 1],
    ['dual-rumble', 120, 0.15, 0.3],
  ]);
  ctx.me.set.rumble = false;
  ctx.rumble(1, 1, 500);
  ctx.me.set.rumble = true;
  ctx.PAD.gp = null;
  ctx.rumble(1, 1, 500);
  ctx.PAD.gp = {};
  ctx.rumble(1, 1, 500);
  assert.equal(calls.length, 3, 'disabled and absent actuator must not attempt vibration');
  ctx.PAD.gp.vibrationActuator = {
    playEffect: () => {
      throw new Error('device gone');
    },
  };
  assert.doesNotThrow(() => ctx.rumble(1, 1, 500));
  ctx.PAD.gp.vibrationActuator = { playEffect: () => Promise.reject(new Error('unavailable')) };
  assert.doesNotThrow(() => ctx.rumble(1, 1, 500));
  await Promise.resolve();
  assert.match(partB, /rumble\(clamp\(dmg \/ 300, 0\.15, 0\.8\), 0\.3, 120\);/);
  assert.match(partB, /rumble\(0\.2, 0\.5, 150\);/);
  assert.match(partB, /rumble\(1, 1, 500\);/);
});

test('installed Game routes accepted scoped data only and motor stops on mute and teardown', () => {
  function check(source) {
    assert.match(
      source,
      /bool HapticEventScoped\(JObject frame\) =>[\s\S]*!Fatal && World.Ready && Generation == Session.Generation && MatchMid >= 0/,
    );
    assert.match(source, /Death\.Match\(Generation, worldEpoch, You, Predictor\.Spawn, LocalAlive\);\s*Haptics\.Begin/);
    assert.match(
      source,
      /Death\.Snapshot\(id2, LocalAlive,[^;]+;\s*(?:if \(scopedDeathTransition[\s\S]*?PublishOwnDeath\([\s\S]*?\);\s*)?if \(HapticEventScoped\(m\)\)\s*Haptics\.Snapshot/,
    );
    assert.match(
      source,
      /bool acceptedKill = false;[\s\S]*?acceptedKill = Death\.Kill\([\s\S]*?;\s*if \(HapticEventScoped\(m\)\)\s*Haptics\.Kill\([\s\S]*?acceptedKill, now\);/,
    );
    assert.match(source, /Death\.Spawned\(You, \(int\)e\[9\]\);\s*if \(HapticEventScoped\(m\)\)\s*Haptics\.Spawn/);
    assert.match(source, /Haptics\.Clear\(\)/);
  }
  check(game);
  for (const [from, to] of [
    ['acceptedKill, now);', 'true, now);'],
    [
      '!Fatal && World.Ready && Generation == Session.Generation && MatchMid >= 0',
      '!Fatal && World.Ready && true && MatchMid >= 0',
    ],
    ['Haptics.Snapshot(Generation', '/* missing Haptics.Snapshot */ (Generation'],
  ]) {
    assert(game.includes(from));
    assert.throws(() => check(game.replace(from, to)), assert.AssertionError);
  }
  assert.match(queue, /const int Capacity = 32;/);
  assert.match(queue, /if \(count == Capacity\) return;/);
  assert.match(queue, /if \(!Current\(acceptedGeneration, acceptedEpoch, acceptedMid, ownShip\)\)/);
  assert.match(native, /InputSystem\.onDeviceChange \+= DeviceChanged/);
  assert.match(native, /InputSystem\.onDeviceChange -= DeviceChanged/);
  assert.match(native, /active\.ResetHaptics\(\)/);
  assert.match(native, /!enabled \|\| game == null \|\| game\.Fatal/);
  assert.match(native, /game\?\.Haptics\.DropPending\(\)/);
  assert.match(native, /pad\.SetMotorSpeeds\(pulse\.Strong, pulse\.Weak\)/);
  assert.match(native, /until = now \+ pulse\.DurationMs \/ 1000\.0/);
});

test('execute original killLocal self-kill ordering and reject missing-kill mutation', () => {
  const rumble = partC.match(/function rumble\(strong, weak, ms\) \{[\s\S]*?\n\}/);
  const kill = partB.match(/function killLocal\(v, killer, slot, cause\) \{[\s\S]*?\n\}/);
  assert(rumble && kill, 'actual reviewed browser functions');
  function playSelf(source) {
    const calls = [];
    const actor = {
      alive: true,
      name: 'own accepted pilot',
      mesh: { visible: true },
      shimmer: { visible: true },
      trail: { l: { visible: true } },
      pos: { clone: () => ({}) },
      q: { clone: () => ({}) },
    };
    const ctx = {
      me: { set: { rumble: true } },
      PAD: {
        gp: {
          vibrationActuator: {
            playEffect: (type, p) => {
              assert.equal(type, 'dual-rumble');
              calls.push([p.strongMagnitude, p.weakMagnitude, p.duration]);
              return Promise.resolve();
            },
          },
        },
      },
      G: { ships: [], confirmedDock: false },
      P: actor,
      explode: () => {},
      addFeed: () => {},
      centerMsg: () => {},
      sfx: () => {},
    };
    vm.runInNewContext(`${rumble[0]}\n${source}`, ctx);
    ctx.killLocal(actor, actor, 0);
    ctx.killLocal(actor, actor, 0);
    return calls;
  }
  assert.deepEqual(playSelf(kill[0]), [
    [0.2, 0.5, 150],
    [1, 1, 500],
  ]);
  const wrong = kill[0].replace('rumble(0.2, 0.5, 150);', '/* skipped kill pulse */');
  assert.notEqual(wrong, kill[0]);
  assert.notDeepEqual(playSelf(wrong), [
    [0.2, 0.5, 150],
    [1, 1, 500],
  ]);
});

test('installed new-spawn retirement and self-kill order reject older Core policy variants', () => {
  function guard(core, host) {
    assert.match(
      core,
      /if \(ownSpawn != spawn\)\s*\{\s*\/\/ Accepted new life retires presentations from the previous spawn\.\s*DropPending\(\);\s*spawn = ownSpawn;/,
    );
    assert.match(
      core,
      /if \(victim == ship\)\s*\{\s*if \(!alive\) return;[^\n]*\n\s*alive = false;[\s\S]*?if \(killer == ship\)\s*Push\(new HapticPulse\("kill", \.2f, \.5f, 150\)\);\s*Push\(new HapticPulse\("death", 1, 1, 500\)\);/,
    );
    assert.match(host, /motorOn && motorSpawn != game\.Haptics\.OwnSpawn/);
    assert.match(host, /motorSpawn = game\.Haptics\.OwnSpawn;/);
  }
  guard(queue, native);
  for (const [old, bad] of [
    ['DropPending();\n                spawn = ownSpawn;', 'spawn = ownSpawn;'],
    [
      'if (killer == ship)\n                    Push(new HapticPulse("kill", .2f, .5f, 150));',
      'if (killer == ship)\n                    return;',
    ],
  ]) {
    assert(queue.includes(old));
    assert.throws(() => guard(queue.replace(old, bad), native), assert.AssertionError);
  }
  const wrongHost = native.replace('motorOn && motorSpawn != game.Haptics.OwnSpawn', 'false');
  assert.notEqual(wrongHost, native);
  assert.throws(() => guard(queue, wrongHost), assert.AssertionError);
});
