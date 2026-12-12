'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..'),
  read = p => fs.readFileSync(path.join(root, p), 'utf8');
const world = read('native/Unity/Assets/QUB3/Runtime/WorldView.cs');
const panel = read('native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs');
const prefs = read('native/Unity/Assets/QUB3/Runtime/NativeSettings.cs');
const shield = read('native/Unity/Assets/QUB3/Runtime/ShipShieldView.cs');
const smoke = read('native/Unity/Assets/QUB3/Runtime/NativeSettingsSmoke.cs');
const sourceFx = read('public/_visualfx.js'),
  visual = read('public/_visuals.js');
assert(sourceFx.includes('VIS.active &&') && sourceFx.includes('VIS.features.combat &&'));
assert(visual.includes('fx.lastShield = s.sh;') && visual.includes('fx.hitAt = -1000;'));
function check(w, p, n, h, s) {
  return (
    w.includes('bool enhancedGraphics = true;') &&
    w.includes('shipShield?.ModeChanged();') &&
    w.includes('ShipVideoEffects.Combat(enhancedGraphics, !cloakedSurface), now, FlightCamera') &&
    w.includes('\n                    shipFx?.Draw(pair.Key, info,') &&
    w.includes('shipSurface?.Draw(pair.Key, info, actor, cloakedSurface);') &&
    w.includes('shipLivery?.Apply(hull, loadout, livery);') &&
    w.includes('game.TryRemotePose(pair.Key, now, out pose)') &&
    w.includes('shipShield?.Hide(pair.Key);') &&
    p.includes('view.EnhancedGraphics = Model.EnhancedGraphics;') &&
    p.includes('Row(9, "Enhanced graphics (shield impacts)"') &&
    p.includes('int count = 12 + 7 + Bindable.Length * 2 + 1;') &&
    p.includes('if (selected == 14) selected = 13;') &&
    p.includes('if (selected == 14) selected = 15;') &&
    p.split('AdjustInput(index - 12,').length === 3 &&
    p.includes('else if (selected == 11) ClosePanel();') &&
    p.includes('int kIndex = 19 + row * 2') &&
    p.includes('int resetInputIndex = 19 + Bindable.Length * 2;') &&
    n.includes('EnhancedGraphics = ReadBool(store, Prefix + "enhancedGraphics", true)') &&
    n.includes('store.Write(Prefix + "enhancedGraphics", EnhancedGraphics ? "1" : "0");') &&
    n.includes('EnhancedGraphics = defaults.EnhancedGraphics;') &&
    h.includes('foreach (var id in new List<int>(slots.Keys)) Hide(id);') &&
    h.includes('slot.Pulse.Observe(now, actor.HudShield, on);') &&
    h.includes('actor.HudShield.HasValue && actor.HudShield.Value >= 0') &&
    s.includes('NativeSettings.Prefix + "enhancedGraphics",') &&
    s.includes('const int Actions = 33;') &&
    s.includes('Check(app.SettingsOpen && panel.SelectedIndex == 9, "Video selected");') &&
    s.split('a.EnhancedGraphics == b.EnhancedGraphics;').length === 3 &&
    s.includes('PlayerPrefs.SetString(key, Text);')
  );
}
assert(check(world, panel, prefs, shield, smoke), 'current source mode/prefs/visibility/nav/smoke gates');
let wrong = 0;
for (const [label, file, a, b] of [
  [
    'off bypass',
    'world',
    'ShipVideoEffects.Combat(enhancedGraphics, !cloakedSurface)',
    'ShipVideoEffects.Combat(true, !cloakedSurface)',
  ],
  ['mode leak', 'world', 'shipShield?.ModeChanged();', '// no reset'],
  ['base engine hidden', 'world', 'shipFx?.Draw(pair.Key, info,', 'if (enhancedGraphics) shipFx?.Draw(pair.Key, info,'],
  ['cloak lost', 'world', 'shipSurface?.Draw(pair.Key, info, actor, cloakedSurface);', '// cloak removed'],
  ['livery lost', 'world', 'shipLivery?.Apply(hull, loadout, livery);', '// livery removed'],
  ['scope dropped', 'world', 'game.TryRemotePose(pair.Key, now, out pose)', 'true'],
  ['pref disconnected', 'panel', 'view.EnhancedGraphics = Model.EnhancedGraphics;', '// model not applied'],
  [
    'row collision',
    'panel',
    'Row(9, "Enhanced graphics (shield impacts)"',
    'Row(8, "Enhanced graphics (shield impacts)"',
  ],
  ['missing row remap', 'panel', 'int kIndex = 19 + row * 2', 'int kIndex = 18 + row * 2'],
  ['input option collision', 'panel', 'AdjustInput(index - 12,', 'AdjustInput(index - 11,'],
  ['default off', 'prefs', 'Prefix + "enhancedGraphics", true', 'Prefix + "enhancedGraphics", false'],
  ['stale pulse', 'shield', 'foreach (var id in new List<int>(slots.Keys)) Hide(id);', '// omit old shield removal'],
  ['unknown shield reveals', 'shield', 'actor.HudShield.HasValue && actor.HudShield.Value >= 0', 'true'],
  ['smoke ignores video', 'smoke', 'a.EnhancedGraphics == b.EnhancedGraphics;', 'true;'],
]) {
  let variants = [world, panel, prefs, shield, smoke];
  let i = { world: 0, panel: 1, prefs: 2, shield: 3, smoke: 4 }[file];
  assert(variants[i].includes(a), label);
  variants[i] = variants[i].replace(a, b);
  assert(!check(...variants), 'wrong variant escaped ' + label);
  wrong++;
}
console.log('PASS Video toggle source gates, unchanged base FX/livery/cloak, 14 wrong lifecycle/settings variants');
