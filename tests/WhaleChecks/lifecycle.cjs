'use strict';
// Execute original syncWhaleView + clearWhaleView for lifecycle semantics; the
// native WorldView gate below is a bounded source audit, NOT Unity playback.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const T = require('three');
const root = path.resolve(__dirname, '../..');
const source = fs.readFileSync(path.join(root, 'public/_whale.js'), 'utf8');
function method(start, end) {
  const i = source.indexOf(start),
    j = source.indexOf(end, i + start.length);
  assert.ok(i >= 0 && j > i && source.indexOf(start, i + 1) < 0);
  return source.slice(i, j);
}
const generated =
  method('function clearWhaleView() {', 'function syncWhaleView(packet) {') +
  method('function syncWhaleView(packet) {', 'function whaleBeamDistance(');
const events = [];
const context = {
  T,
  G: { sector: 'hub', whale: null },
  R: { isWebGLRenderer: true, localClippingEnabled: true },
  scene: {
    remove(root) {
      events.push('remove:' + root.userData.phase);
    },
  },
  performance: { now: () => 123000 },
  sfx(kind) {
    events.push('sound:' + kind);
  },
  buildWhaleView(packet) {
    events.push('build:' + packet.id);
    return {
      id: packet.id,
      root: { userData: {}, traverse() {} },
      clipping: true,
      previousClipping: false,
      texture: {
        dispose() {
          events.push('texture.dispose:' + packet.id);
        },
      },
      targetP: new T.Vector3(),
      axis: new T.Vector3(),
      aim: new T.Object3D(),
      targetQ: new T.Quaternion(),
      portal: { position: new T.Vector3() },
      cloud: { position: new T.Vector3() },
    };
  },
};
const original = vm.runInNewContext(
  'let whaleView=null;' + generated + ';({syncWhaleView,clearWhaleView,get:()=>whaleView})',
  context,
);
const packet = (id, phase) => ({ id, phase, p: [100, 200, 300], dir: [1, 0, 0], portal: null, cloud: [300, 400, 500] });
original.syncWhaleView(packet(1, 'cruise'));
assert.equal(original.get().id, 1);
original.syncWhaleView(packet(1, 'chase'));
original.syncWhaleView(packet(1, 'chase'));
assert.equal(events.filter(e => e === 'sound:whaleAlarm').length, 1, 'phase change alarm once, not snapshot spam');
original.syncWhaleView(packet(2, 'cruise'));
assert.equal(original.get().id, 2, 'id change replaces source mesh');
original.syncWhaleView(null);
assert.equal(original.get(), null, 'null removes source view');
original.syncWhaleView(packet(3, 'cloud'));
context.G.sector = 'haven';
original.syncWhaleView(packet(3, 'cloud'));
assert.equal(original.get(), null, 'sector exit removes source view');
assert.deepEqual(events, [
  'build:1',
  'sound:whaleAlarm',
  'remove:chase',
  'texture.dispose:1',
  'build:2',
  'remove:cruise',
  'texture.dispose:2',
  'build:3',
  'remove:cloud',
  'texture.dispose:3',
]);
const view = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/WorldView.cs'), 'utf8');
const gate = s =>
  s.includes('game.Playing && game.World.Ready') &&
  s.includes('game.Session.Connected && game.Generation == game.Session.Generation') &&
  s.includes('game.MatchMid >= 0 && WhalePresentation.TryRead(game.Whale, out var whale)') &&
  s.slice(s.indexOf('public void Clear()'), s.indexOf('public void Build(')).includes('whaleView?.Dispose();') &&
  s.includes('whaleView.Dispose();') &&
  !s.includes('OriginalArt.Spawn("whale", root.transform)');
assert.ok(gate(view), 'current WorldView source fail-closed + owned teardown');
for (const mutation of [
  view.replace('game.Session.Connected && game.Generation == game.Session.Generation', 'true'),
  view.replace('game.MatchMid >= 0 && WhalePresentation.TryRead(game.Whale, out var whale)', 'true'),
  view.replace('whaleView?.Dispose();', '// missing teardown'),
])
  assert.ok(!gate(mutation), 'wrong lifecycle variant visibly rejected');
console.log('PASS 3 original lifecycle replacements and 3 WorldView wrong-variant controls (source audit only)');
