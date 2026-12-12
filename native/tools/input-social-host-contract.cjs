'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  vm = require('node:vm'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const c = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8'),
  b = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
console.log('original _partB ' + crypto.createHash('sha256').update(b).digest('hex'));
console.log('original _partC ' + crypto.createHash('sha256').update(c).digest('hex'));
const slice = (src, a, z) => {
  let i = src.indexOf(a),
    j = src.indexOf(z, i + a.length);
  assert(i >= 0 && j > i, a);
  return src.slice(i, j);
};
const actions = vm.runInNewContext(
  slice(c, 'const ACTIONS = [', 'const PADNAMES = [') + '\nACTIONS',
  {},
  { timeout: 1000 },
);
const names = ['chat', 'invite', 'accept', 'board'];
assert.deepEqual(
  names.map(n => actions.find(a => a[0] === n)[2]),
  ['Enter', 'KeyG', 'KeyU', 'Tab'],
);
assert.equal(actions.find(a => a[0] === 'board')[3], 8);
const source = vm.runInNewContext(
  `const PAD={b:Array(17).fill(false),used:new Set()},BK={board:'Tab'},BP={board:8},K={};\n${slice(c, 'function padDown(binding, buttons) {', 'const moveStick =')}\n${slice(c, 'function act(a) {', 'const padEdge =')}\n({PAD,K,act})`,
  {},
  { timeout: 1000 },
);
source.K.Tab = true;
assert(source.act('board'));
source.K.Tab = false;
source.PAD.b[8] = true;
assert(source.act('board'));
source.PAD.used.add(8);
assert(!source.act('board'), 'source chord component consumed');
const panel = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeSocialPanel.cs'), 'utf8');
const app = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
const settings = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs'), 'utf8');
const list = settings.match(/static readonly int\[\] Bindable = \{([^}]*)\}/);
assert(list);
const indices = list[1].split(',').map(x => +x.trim());
assert.deepEqual(
  names.map(n => indices.includes(actions.findIndex(a => a[0] === n))),
  [true, true, true, true],
);
assert(
  indices.includes(actions.findIndex(a => a[0] === 'freecam')) &&
    app.includes('flightInput.Pressed("freecam", k, mouse)') &&
    app.includes('flightInput.PadPressed("freecam", pad)'),
  'freecam advertised only after actual mapped key and pad routing',
);
assert(indices.includes(actions.findIndex(a => a[0] === 'menu')), 'safe menu retained');
for (const action of ['chat', 'invite', 'accept'])
  assert(
    panel.includes('input.Pressed("' + action + '"') && panel.includes('input.PadPressed("' + action + '"'),
    action + ' actual mapped host routing',
  );
assert(
  panel.includes('input.Held("board"') && panel.includes('input.PadHeld("board"'),
  'board held, not social toggle',
);
assert(
  !panel.includes('keyboard?.tabKey.wasPressedThisFrame') && !panel.includes('keyboard?.uKey.wasPressedThisFrame'),
  'physical old shortcuts removed',
);
assert(
  panel.includes('app.MenuOpenForSocial && (pad?.leftShoulder.wasPressedThisFrame ?? false)'),
  'native-only Social toggle stays separate',
);
assert(
  panel.includes('game.IsAdmittedOwnActor(own)') &&
    panel.includes('game.Social.HubPilots') &&
    panel.includes('ship.ScopeWorldEpoch != game.WorldEpoch') &&
    panel.includes('ship.Human != true'),
  'current typed actor/presence only',
);
assert(
  app.indexOf('socialPanel.Capture(game') < app.indexOf('bool menuOpenedThisFrame = false'),
  'social owns opening edge before flight/menu',
);
assert(
  app.includes('flightInput.PadPressed("menu", pad)') && app.includes('KeyOwnedByOtherAction("KeyG", "invite")'),
  'prior reserved menu/shortcut semantics retained',
);
console.log('PASS original ACTIONS/act(board) executed, mapped social host/settings and scoped-aim source contract');
