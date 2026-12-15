'use strict';
// Compare only the existing hosts/options with the frozen source baseline.
// Presentation wiring may change; command input and preference behavior may not.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const base = 'df673bf7871157b62b05f2bdd692ad3031bda4f1';
const dir = 'native/Unity/Assets/QUB3/';
const original = file => execFileSync('git', ['show', `${base}:${dir + file}`], { cwd: root, encoding: 'utf8' });
const current = file => fs.readFileSync(path.join(root, dir, file), 'utf8');
assert.equal(
  current('Core/NativeInputOptions.cs'),
  original('Core/NativeInputOptions.cs'),
  'input bindings/options/prefs unchanged',
);
assert.equal(
  current('Runtime/NativeFlightInput.cs'),
  original('Runtime/NativeFlightInput.cs'),
  'flight command input unchanged',
);
const app = original('Runtime/NativeApp.cs');
assert.equal(
  current('Runtime/NativeApp.cs'),
  app
    .replace(
      'return settings.Input.BindingHint(action, padWasUsed);',
      'return SourceControlLabels.Hud(settings.Input, action, padWasUsed);',
    )
    .replace(
      'string Hint(string action) => settings.Input.BindingHint(action, padHint);',
      'string Hint(string action) => SourceControlLabels.Hud(settings.Input, action, padHint);',
    ),
  'only hint rendering changed in host',
);
const panel = original('Runtime/NativeSettingsPanel.cs');
const start = panel.lastIndexOf(
  '                GUILayout.BeginHorizontal();',
  panel.indexOf('                string actionLabel = i == Input.Index("menu")'),
);
const end = panel.indexOf('                int kIndex', start);
assert(start > 0 && end > start);
assert.equal(
  current('Runtime/NativeSettingsPanel.cs'),
  (
    panel.slice(0, start) +
    '                // Full browser action and physical names need their own line at the\n' +
    '                // native 520px panel width; a single three-column row clips chords.\n' +
    '                GUILayout.Label(SourceControlLabels.Action(i), text);\n                GUILayout.BeginHorizontal();\n' +
    panel.slice(end)
  )
    .replace('NativeInputOptions.KeyLabel(Input.Key(i))', 'SourceControlLabels.Key(Input.Key(i))')
    .replace(
      'NativeInputOptions.PadLabel(Input.Pad(i))',
      'SourceControlLabels.PadAction(Input, NativeInputOptions.Actions[i])',
    ),
  'only binding labels changed in panel',
);
console.log('Scope PASS: baseline command input, options, prefs and host behavior unchanged except label rendering');
