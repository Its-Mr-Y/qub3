'use strict';
const fs = require('node:fs'),
  vm = require('node:vm'),
  path = require('node:path'),
  crypto = require('node:crypto'),
  assert = require('node:assert/strict');
const { spawnSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..'),
  src = fs.readFileSync(path.join(root, 'public/_partC.js'), 'utf8');
console.log('original _partC.js sha256 ' + crypto.createHash('sha256').update(src).digest('hex'));
const slice = (a, b) => {
  const i = src.indexOf(a),
    j = src.indexOf(b, i + a.length);
  assert(i >= 0 && j > i, a);
  return src.slice(i, j);
};
const actions = slice('const ACTIONS = [', 'const PADNAMES = [');
const bindings = slice('function samePadBind(a, b) {', 'const keyName =');
const pad = slice('function padDown(binding, buttons) {', 'const moveStick =');
const source = vm.runInNewContext(
  actions +
    '\nconst me={set:{binds:{fire1:{p:9}}}}, BK={}, BP={};\n' +
    bindings +
    '\nconst PAD={b:Array(17).fill(false),prev:Array(17).fill(false),used:new Set()};\n' +
    pad +
    '\n({ACTIONS,BK,BP,PAD,padDown,padBindingEdge})',
  {},
  { timeout: 1500 },
);
assert.equal(source.ACTIONS.length, 26);
assert.equal(source.BP.fire1, 9);
assert.equal(source.BP.menu, null);
const clearedMenu = source.BP.menu;
source.PAD.b[9] = true;
assert(source.padBindingEdge(source.BP.fire1));
assert(!source.padBindingEdge(clearedMenu));
source.BP.menu = 3;
source.PAD.b[9] = false;
source.PAD.b[3] = true;
const expected = source.padBindingEdge(source.BP.menu) ? '1' : '0';
assert.equal(expected, '1');
const app = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
const panel = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs'), 'utf8');
const flight = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFlightInput.cs'), 'utf8');
const hud = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeHUD.cs'), 'utf8');
const bindingRow = panel.match(/static readonly int\[\] Bindable = \{([^}]*)\}/);
assert(bindingRow, 'real capture row list');
const rows = bindingRow[1].split(',').map(x => +x.trim());
assert.equal(rows.length, 26);
assert.equal(
  rows[23],
  source.ACTIONS.findIndex(x => x[0] === 'freecam'),
  'freecam is wired only now',
);
assert.deepEqual(
  rows.filter(x => [16, 17, 18, 24].includes(x)),
  [16, 17, 18, 24],
  'only four newly wired social actions',
);
assert.equal(
  rows[25],
  source.ACTIONS.findIndex(x => x[0] === 'menu'),
);
assert.equal(27 + rows.indexOf(25) * 2, 77, 'menu keyboard row');
assert.equal(27 + rows.indexOf(25) * 2 + 1, 78, 'menu pad capture row');
assert.equal(27 + rows.length * 2, 79, 'reset input reachable below menu row');
assert(
  panel.includes('22 + 7 + Bindable.Length * 2 + 3') &&
    panel.includes('var order = Order();') &&
    panel.includes('at = (at + (down ? 1 : 0) - (up ? 1 : 0) + order.Length) % order.Length;'),
  'nav wraps across all rows',
);
assert(
  app.includes('current.added && flightInput.PadActive') && hud.includes('app.InputCardHint("fire2")'),
  'only witnessed pad activity selects custom card hints',
);
assert(
  app.includes('(k?.fKey.wasPressedThisFrame ?? false)') &&
    app.includes('(pad?.buttonNorth.wasPressedThisFrame ?? false)'),
  'docked service F/Y remains explicitly reserved',
);

assert(
  app.includes('flightInput.PadPressed("menu", pad)') &&
    !app
      .slice(
        app.indexOf('bool menuOpenedThisFrame = false'),
        app.indexOf('            if (\n                menu\n', app.indexOf('bool menuOpenedThisFrame = false')),
      )
      .includes('(pad?.startButton.wasPressedThisFrame ?? false)'),
  'mapped ordinary menu host; physical Start is freecam-only source exit',
);
assert(
  app.includes('!settings.Input.KeyOwnedByOtherAction("KeyG", "invite")'),
  'legacy smoke G does not steal custom action',
);
assert(
  app.includes('flightInput.Pressed("menu", k, Mouse.current)') && app.includes('k?.escapeKey.wasPressedThisFrame'),
  'custom menu and physical Escape',
);
assert(
  panel.includes('19, 20, 21, 22, 23, 24, 25 }') && panel.includes('StartCapture(Bindable['),
  'menu reachable by settings capture',
);
assert(
  panel.includes('selectButton.isPressed == true && pad?.buttonEast.wasPressedThisFrame == true') &&
    panel.includes('keyboard?.escapeKey.wasPressedThisFrame == true'),
  'capture cancel',
);
assert(
  panel.includes('Input.PadMenuReserved(binding, value)') && panel.includes('Move the Menu controller binding first'),
  'explicit menu capture reservation notice',
);
const options = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Core/NativeInputOptions.cs'), 'utf8');
assert(
  options.includes('string savedMenu = read(Prefix + "menu.p")') &&
    options.includes('SetPad(Index("menu"), savedMenu)'),
  'menu loaded before reassigned buttons',
);
const active = vm.runInNewContext(
  'const PAD={b:Array(17).fill(false),active:false}; PAD.b[2]=true; let lx=0,ly=0,rx=0,ry=0; ' +
    slice('  if (PAD.b.some(x => x) || lx || ly || rx || ry) PAD.active = true;', '  if (padBindingEdge(BP.freecam)') +
    ' PAD.active',
  {},
  { timeout: 1000 },
);
assert.equal(active, true, 'original any physical button activity');
assert(
  flight.includes('foreach (bool down in physicalButtons) f.AnyPadButton |= down;') &&
    flight.includes('frameButtons ?? PadButtons(p)'),
  'all physical button activity after remap',
);
assert(flight.includes('if (previousPad != pad)') === false, 'generation detection owned by host');
assert(
  app.includes('if (previousPad != pad) flightInput.PadChanged();') &&
    flight.includes('if (padAwaitRelease)') &&
    flight.includes('CapturePhysicalRelease();') &&
    flight.includes('releaseGate.KeyAllowed(code') &&
    flight.includes('if (padAwaitRelease)'),
  'pad/device and overlay release guards',
);
const d = process.env.QUB3_DOTNET || process.env.DOTNET || 'dotnet';
const a = [
  String(source.ACTIONS.find(x => x[0] === 'menu')[3]),
  source.ACTIONS.find(x => x[0] === 'menu')[2],
  clearedMenu == null ? '' : String(clearedMenu),
  expected,
];
const r = spawnSync(
  d,
  ['run', '--project', path.join(root, 'native/tests/InputComposeChecks/InputComposeChecks.csproj'), '--', ...a],
  { encoding: 'utf8', timeout: 60000 },
);
assert.equal(r.status, 0, r.stderr + '\n' + r.stdout);
process.stdout.write(r.stdout);
console.log('PASS original refreshBinds/padBindingEdge executed with actual C# model and host guards');
