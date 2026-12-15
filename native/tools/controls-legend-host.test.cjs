'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '..');
const read = name => fs.readFileSync(path.join(root, 'Unity/Assets/QUB3/Runtime', name), 'utf8');
const app = read('NativeApp.cs');
const hud = read('NativeHUD.cs');
const panel = read('NativeSettingsPanel.cs');
function guard(source, drawing, settings) {
  const start = source.indexOf('public ContextControlLegend.Row[] ControlLegendRows()');
  const end = source.indexOf('public Command LastCommand', start);
  assert(start >= 0 && end > start);
  const host = source.slice(start, end);
  for (const expression of [
    'pad != null && pad.added && flightInput.PadActive',
    'padWitnessed && flightInput.PadInputReady',
    'flightInput.FreecamSticks(pad, out var left, out var right)',
    'Alive = game.LocalAlive, Released = !FlightControlsReady || !focused || appPaused',
    'Overlay = IsOverlayOpen || TutorialCompletionOwnsInput, Cockpit = view.Cockpit',
    'TutorialStep = game.Tutorial.Step',
    'NativeFlightInput.ReadKey(code, k, m)',
    'flightInput.PadHeld(action, pad)',
    'ContextControlLegend.Build(options, state)',
  ])
    assert(host.includes(expression), expression);
  assert(
    !/Session\.Send|session\.Send|Game\.Pump|game\.Step|SendInput|\.Poll\(/.test(host),
    'presentation does not send/poll/advance',
  );
  assert.match(
    drawing,
    /GUI\.matrix = old;\s*controls\.Draw\(app\.ControlLegendRows\(\), Screen\.width, Screen\.height, scale\);/,
  );
  assert.match(settings, /InputRow\(22, "Show controls", Input\.ShowControls \? "On" : "Off"\);/);
  assert(!settings.includes('Control-hint visibility: not supported'));
}
test('installed legend host observes current gated input and draws after restoring HUD matrix', () => {
  guard(app, hud, panel);
  for (const expression of [
    'flightInput.PadActive',
    'flightInput.PadInputReady',
    'TutorialCompletionOwnsInput',
    'Cockpit = view.Cockpit',
  ]) {
    const start = app.indexOf('public ContextControlLegend.Row[] ControlLegendRows()');
    const before = app.slice(0, start),
      host = app.slice(start);
    assert.throws(() => guard(before + host.replace(expression, 'false'), hud, panel), assert.AssertionError);
  }
  assert.throws(
    () => guard(app, hud, panel.replace('InputRow(22, "Show controls"', 'InputRow(21, "Show controls"')),
    assert.AssertionError,
  );
});
