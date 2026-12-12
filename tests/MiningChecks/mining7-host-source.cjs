'use strict';
// Static wiring guard for actual NativeApp C# host source, paired with all-Core
// Game.Step and NativeFishingState executions. NOT a Unity Update/player test.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.join(__dirname, '../..');
const host = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
const original = fs.readFileSync(path.join(root, 'public/_partB.js'), 'utf8');
const start = host.indexOf('            // Source KeyT / pad mode intent;');
const end = host.indexOf('            // Free-flight collection only;', start);
assert(start > 0 && end > start, 'actual Host toggle block exists');
const toggle = host.slice(start, end);
const check = code =>
  code.includes('nativeMiningRequested && enabled && game.MiningSupported') &&
  !code.includes('game.Sector != "hub"') &&
  code.includes('toolMode = !toolMode;') &&
  code.includes('!pad.selectButton.isPressed && pad.dpad.right.wasPressedThisFrame');
assert(check(toggle), 'opt-in Hub tool T / unchorded right pad toggle not forbidden');
assert(
  !check(toggle.replace('&& game.MiningSupported', '&& game.MiningSupported && game.Sector != "hub"')),
  'semantic source variant incorrectly reblocking Hub is detected',
);
assert(
  original.includes("if (G.state !== 'match' || !G.sector || !P) return;") && original.includes('G.tool = !G.tool;'),
  'original browser Hub T mode branch present',
);
assert(
  host.includes('toolMode = nativeMiningRequested && game.MiningSupported && game.Sector == "haven";'),
  'Hub toggled explicitly; original Haven-only initial tool default preserved',
);
const context = host.slice(
  host.indexOf('            // Corrected 1.6 fishing mode'),
  host.indexOf(
    '            cmd.FireAimPrimary = fire.AimPrimary;',
    host.indexOf('            // Corrected 1.6 fishing mode'),
  ),
);
assert(
  context.includes('bool miningContext = miningMode && game.MiningInputAllowed;') &&
    context.includes('cmd = NativeFishingState.ModeCommand(cmd, fishingMode && !miningContext,') &&
    context.includes('cmd.MiningTool = miningHeld;') &&
    context.includes('if (!miningHeld && !cmd.FishingTool)') &&
    context.includes('cmd.FirePrimary = cmd.FireSecondary = false;'),
  'Host fishing correction remains separate from Hub mining context and denied-tool fire suppression',
);
assert(!context.includes('game.Sector != "hub"'), 'Hub mining fire path not reblocked');
console.log('PASS actual NativeApp source wiring/Host negative variant=6; Unity input/player not executed');
