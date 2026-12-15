'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const panel = fs.readFileSync(path.join(__dirname, '../Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs'), 'utf8');
const settings = fs.readFileSync(path.join(__dirname, '../Unity/Assets/QUB3/Runtime/NativeSettings.cs'), 'utf8');
const combat = fs.readFileSync(path.join(__dirname, '../Unity/Assets/QUB3/Runtime/CombatSfxVoice.cs'), 'utf8');
const appSource = fs.readFileSync(path.join(__dirname, '../Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');

// Execute the actual installed C# numeric navigation expressions (not a
// reimplemented input algorithm). The genuine Unity C#9 compile is separate.
function navigation(source) {
  const begin = source.indexOf('public void Navigate(Keyboard keyboard, Gamepad pad)');
  const end = source.indexOf('bool ModelValue(int i)', begin);
  assert(begin >= 0 && end > begin);
  const nav = source.slice(begin, end);
  const one = (text, re, label) => {
    const matches = [...text.matchAll(re)];
    assert.equal(matches.length, 1, `one production ${label}`);
    return matches[0];
  };
  const flatBegin = nav.indexOf('if (FlatSmokeLayout)');
  const flatEnd = nav.indexOf('else if (up || down)', flatBegin);
  assert(flatBegin >= 0 && flatEnd > flatBegin);
  const flat = nav.slice(flatBegin, flatEnd);
  const count = one(flat, /^                int count = ([^;]+);$/gm, 'row count')[1];
  const toVisual = one(
    flat,
    /int visualPosition = ([\s\S]*?);\r?\n                if \(up\)/g,
    'visualPosition mapping',
  )[1].replace(/\s+/g, ' ');
  const up = one(flat, /if \(up\) visualPosition = ([^;]+);/g, 'up')[0];
  const down = one(flat, /if \(down\) visualPosition = ([^;]+);/g, 'down')[0];
  const toSelected = one(flat, /selected = ([\s\S]*?);\r?\n            \}/g, 'selected mapping')[1].replace(
    /\s+/g,
    ' ',
  );
  const capture = one(
    nav,
    /else if \(selected < (\d+) \+ Bindable\.Length \* 2\) StartCapture\(Bindable\[\(selected - (\d+)\) \/ 2\], \(selected - (\d+)\) % 2 != 0, keyboard, pad\);/g,
    'capture',
  );
  const draw = one(source, /int kIndex = (\d+) \+ row \* 2, pIndex = kIndex \+ 1;/g, 'draw binding');
  const reset = one(source, /int resetInputIndex = (\d+) \+ Bindable\.Length \* 2;/g, 'draw reset input');
  assert.equal(count, '22 + 7 + Bindable.Length * 2 + 3');
  const total = Function('Bindable', `return ${count}`)({ Length: 26 });
  assert.equal(total, 84);
  assert.deepEqual(capture.slice(1).map(Number), [27, 27, 27]);
  assert.equal(+draw[1], 27);
  assert.equal(+reset[1], 27);
  assert.match(
    nav,
    /if \(direction != 0 && selected >= 20 && selected < 27\) \{ AdjustInput\(selected - 20, direction\); return; \}/,
  );
  assert.match(nav, /if \(direction != 0 && selected < 18\)/);
  assert.match(nav, /if \(selected < 18\)\s*\{\s*Model\.Adjust\(selected,/);
  assert.match(nav, /else if \(selected == 18\)\s*\{\s*Model\.Reset\(\);[\s\S]*?Changed\(true, true\);/);
  assert.match(nav, /else if \(selected == 19\) ClosePanel\(\);/);
  assert.match(nav, /else if \(selected < 27\) AdjustInput\(selected - 20, 1\);/);
  assert.match(source, /Row\(9, "Enhanced graphics \(shield impacts\)", Model\.EnhancedGraphics \? "On" : "Off"\);/);
  assert.match(source, /Row\(10, "Effects", \(int\)\(Model\.Sfx \* 100 \+ \.5f\) \+ "%"\);/);
  assert.match(source, /Row\(11, "Vibration", Model\.Vibration \? "On" : "Off"\);/);
  assert.match(source, /Row\(12, "Bloom \(graphics\)", Model\.VisualBloom \? "On" : "Off"\);/);
  assert.match(source, /Row\(13, "Flight shadows", Model\.VisualShadows \? "On" : "Off"\);/);
  assert.match(source, /Row\(14, "Effects quality", Model\.VisualQuality\.ToString\(\)\);/);
  assert.match(source, /Row\(15, "Cloud atmosphere", Model\.VisualAtmosphere \? "On" : "Off"\);/);
  assert.match(source, /Row\(16, "Ship finishes", Model\.VisualMaterials \? "On" : "Off"\);/);
  assert.match(source, /Row\(17, "Surface detail", Model\.VisualDetail \? "On" : "Off"\);/);
  const inputRows = [...source.matchAll(/^            InputRow\((\d+),/gm)].map(x => +x[1]);
  assert.deepEqual(inputRows, [20, 21, 22, 23, 24, 25, 26]);
  assert.match(source, /AdjustInput\(index - 20, -1\);/);
  assert.match(source, /AdjustInput\(index - 20, 1\);/);
  assert.match(source, /GUILayout\.Button\("Reset display and audio defaults", control[\s\S]*?MeasureSelection\(18\);/);
  assert.match(
    source,
    /GUILayout\.Button\("Close", control,\s*GUILayout\.Width\(96\),\s*GUILayout\.Height\(40\)\)\)\s*ClosePanel\(\);\s*if \(selected == 19 && Event\.current\.type == EventType\.Repaint\)\s*Outline\(/,
  );
  const step = (statement, index) =>
    Function(
      'selected',
      'count',
      'up',
      'down',
      `let visualPosition = (${toVisual}); ${statement}; return (${toSelected});`,
    )(index, total, statement.startsWith('if (up)'), statement.startsWith('if (down)'));
  for (const [from, to] of [
    [0, 79],
    [80, 2],
    [81, 80],
    [82, 81],
    [83, 82],
    [3, 83],
    [23, 22],
    [22, 21],
    [21, 20],
    [20, 19],
    [19, 18],
    [18, 17],
    [17, 16],
    [16, 15],
  ])
    assert.equal(step(up, from), to, `up from ${from}`);
  for (const [from, to] of [
    [79, 0],
    [2, 80],
    [80, 81],
    [81, 82],
    [82, 83],
    [83, 3],
    [15, 16],
    [16, 17],
    [17, 18],
    [18, 19],
    [19, 20],
    [20, 21],
    [21, 22],
    [22, 23],
  ])
    assert.equal(step(down, from), to, `down from ${from}`);
  const visited = new Set([0]);
  let current = 0;
  for (let i = 0; i < total - 1; i++) {
    current = step(down, current);
    visited.add(current);
  }
  assert.equal(current, 79);
  assert.equal(step(down, current), 0);
  assert.equal(visited.size, 84);
  assert(visited.has(22), 'implemented ShowControls is keyboard/controller reachable');
  assert.match(source, /InputRow\(22, "Show controls", Input\.ShowControls \? "On" : "Off"\);/);
  assert.match(source, /case 2: Input\.ShowControls = direction > 0; break;/);
  for (let i = 0; i < 26; i++) assert(visited.has(27 + 2 * i) && visited.has(28 + 2 * i), `both binding controls ${i}`);
  for (const index of [9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 26, 27, 78, 79, 80, 81, 82, 83])
    assert(visited.has(index));
  return total;
}

test('actual installed SFX row keeps Video, input, reset and bindings reachable', () => {
  assert.equal(navigation(panel), 84);
  assert.match(settings, /case 10:\s*Sfx \+= direction \* \.05f;/);
  assert.match(settings, /AudioPrefix \+ "sfx"/);
  assert.match(combat, /PlayerPrefs\.GetFloat\(Pref \+ "sfx", 1f\)/);
  assert.match(panel, /Model\.Sfx = fresh\.Sfx;/);
  assert.match(panel, /Model\.Save\(store\);[\s\S]*PlayerPrefs\.Save\(\);\s*Apply\(\);/);
  assert.match(
    panel,
    /var app = engine.GetComponent<NativeApp>\(\);\s*app\?\.ApplyAudioPolicy\(\);\s*app\?\.ApplyHapticPolicy\(\);/,
  );
  for (const [find, mutate] of [
    ['22 + 7 + Bindable.Length * 2 + 3', '20 + 7 + Bindable.Length * 2 + 1'],
    [
      'if (down) visualPosition = (visualPosition + 1) % count;',
      'if (down) { visualPosition = (visualPosition + 1) % count; if (visualPosition == 26) visualPosition = 27; }',
    ],
    ['int kIndex = 27 + row * 2', 'int kIndex = 26 + row * 2'],
    ['(selected - 27) / 2', '(selected - 26) / 2'],
    [
      'selected == 18)\n                {\n                    Model.Reset(); NativeHUD.ShowFps = false; CockpitInstruments.HighContrast = true;',
      'selected == 17)\n                {\n                    Model.Reset(); NativeHUD.ShowFps = false; CockpitInstruments.HighContrast = true;',
    ],
    ['Row(10, "Effects",', 'Row(11, "Effects",'],
    ['Row(13, "Flight shadows",', 'Row(13, "Not flight shadows",'],
    ['Row(14, "Effects quality",', 'Row(14, "Unavailable quality",'],
    ['Row(15, "Cloud atmosphere",', 'Row(15, "Atmosphere unavailable",'],
    ['Row(16, "Ship finishes",', 'Row(16, "Finishes unavailable",'],
    ['Row(17, "Surface detail",', 'Row(17, "Detail unavailable",'],
    ['InputRow(26, "Swap sticks"', 'InputRow(25, "Swap sticks"'],
  ]) {
    assert.equal(panel.split(find).length, 2, `unique production mutant: ${find}`);
    assert.throws(() => navigation(panel.replace(find, mutate)), assert.AssertionError);
  }
});

test('existing smoke guards SFX, vibration and Bloom key restoration, navigation, reset and back', () => {
  const smoke = fs.readFileSync(path.join(__dirname, '../Unity/Assets/QUB3/Runtime/NativeSettingsSmoke.cs'), 'utf8');
  function guard(source) {
    assert.match(source, /NativeSettings\.AudioPrefix \+ "sfx",\s*NativeSettings\.AudioPrefix \+ "bgMute",/);
    assert.match(source, /NativeSettings\.Prefix \+ "vibration",/);
    assert.match(source, /NativeSettings\.VisualPrefix \+ "bloom",/);
    assert.match(source, /NativeSettings\.VisualPrefix \+ "shadows",/);
    assert.match(source, /NativeSettings\.Prefix \+ "quality",/);
    assert.match(source, /NativeSettings\.VisualPrefix \+ "atmosphere",/);
    assert.match(source, /NativeSettings\.VisualPrefix \+ "materials",/);
    assert.match(source, /NativeSettings\.VisualPrefix \+ "detail",/);
    assert.match(source, /NativeSettings\.VisualPrefix \+ "combat",/);
    assert.match(source, /static int Actions => Plan\.Length;/);
    const planBlock = source.match(/static readonly StepSpec\[\] Plan =\s*\{([\s\S]*?)\};/)?.[1];
    assert(planBlock, 'declarative Plan array present');
    const steps = [...planBlock.matchAll(/new StepSpec\(StepKind\.(\w+),\s*(\d+),\s*(-?\d+),\s*"([^"]+)"\)/g)].map(
      m => ({ kind: m[1], tab: Number(m[2]), row: Number(m[3]), label: m[4] }),
    );
    assert(steps.length >= 60, 'complete multi-tab smoke plan');
    for (const [kind, tab, row] of [
      ['Adjust', 0, 11],
      ['MoveDown', 1, 10],
      ['Adjust', 1, 10],
      ['TabNextKey', 2, 9],
      ['Adjust', 2, 9],
      ['MoveDown', 2, 12],
      ['Adjust', 2, 12],
      ['MoveDown', 2, 13],
      ['Adjust', 2, 13],
      ['MoveDown', 2, 89],
      ['Adjust', 2, 89],
      ['MoveDown', 2, 15],
      ['Adjust', 2, 15],
      ['MoveDown', 2, 14],
      ['Adjust', 2, 14],
      ['MoveDown', 2, 18],
      ['PressReset', 2, 18],
      ['PressClose', 2, -1],
      ['PadEast', 0, -1],
    ]) {
      assert(
        steps.some(s => s.kind === kind && s.tab === tab && s.row === row),
        `missing Plan step ${kind}(tab=${tab}, row=${row})`,
      );
    }
    const videoOrder = panel
      .match(/else l\.AddRange\(new\[\] \{ ([^}]+) \}\);/)?.[1]
      ?.split(',')
      .map(s => Number(s.trim()));
    assert(videoOrder && videoOrder.length > 0, 'Video Order() list');
    const expectedVideo = [...videoOrder, 18, 19, 19];
    const visitedVideo = [];
    for (const s of steps) {
      if (s.tab === 2 && (s.kind === 'TabNextKey' || s.kind === 'MoveDown') && s.row >= 0) {
        visitedVideo.push(s.row);
      }
    }
    assert.deepEqual(visitedVideo, expectedVideo, 'Video smoke Plan walks every Order() row in exact sequence');
    assert.match(source, /if \(key == Keys\[9\]\)\s*return PlayerPrefs\.GetInt\(key, -1\)\.ToString\(\);/);
    assert.match(source, /if \(key == Keys\[5\] \|\| key == Keys\[6\] \|\| key == Keys\[7\] \|\| key == Keys\[8\]\)/);
    assert.match(
      source,
      /Text = Exists && idx != 9 && \(idx < 5 \|\| idx > 8\) \? PlayerPrefs\.GetString\(key, ""\) : null;/,
    );
    assert.match(source, /else if \(idx == 9\)\s*PlayerPrefs\.SetInt\(key, Int\);/);
    assert.match(source, /else if \(idx >= 5 && idx <= 8\)\s*PlayerPrefs\.SetFloat\(key, Float\);/);
    assert.match(source, /else\s*PlayerPrefs\.SetString\(key, Text\);/);
    for (const [row, expr] of [
      [10, 'm\\.Sfx >= 1f'],
      [11, 'm\\.Vibration'],
      [12, 'm\\.VisualBloom'],
      [13, 'm\\.VisualShadows'],
      [14, 'm\\.VisualQuality == NativeVisualQuality\\.Ultra'],
      [15, 'm\\.VisualAtmosphere'],
      [16, 'm\\.VisualMaterials'],
      [17, 'm\\.VisualDetail'],
      [89, 'm\\.VisualCombat'],
    ]) {
      assert.match(source, new RegExp(`row == ${row} \\? ${expr}`));
    }
    for (const [row, prop] of [
      [10, 'Sfx'],
      [11, 'Vibration'],
      [12, 'VisualBloom'],
      [13, 'VisualShadows'],
      [14, 'VisualQuality'],
      [15, 'VisualAtmosphere'],
      [89, 'VisualCombat'],
    ]) {
      assert.match(source, new RegExp(`case ${row}:\\s*return a\\.${prop} != b\\.${prop};`));
    }
    assert.equal([...source.matchAll(/Math\.Abs\(a\.Sfx - b\.Sfx\) < \.00001f/g)].length, 2);
    assert.equal([...source.matchAll(/a\.VisualBloom == b\.VisualBloom/g)].length, 2);
    assert.equal([...source.matchAll(/a\.VisualCombat == b\.VisualCombat/g)].length, 2);
    assert.match(
      source,
      /case StepKind\.Adjust:[\s\S]*?SamePersisted\(panel\.Model, actual\)[\s\S]*?Changed\(s\.Row, before, actual\)/,
    );
    assert.match(
      source,
      /case StepKind\.PressReset:[\s\S]*?Same\(defaults, panel\.Model\) && Same\(defaults, NativeSettings\.Load\(prefs\)\)[\s\S]*?foreach \(string key in Keys\)\s*Check\(PlayerPrefs\.HasKey\(key\),/,
    );
  }
  guard(smoke);
  for (const [find, bad] of [
    ['static int Actions => Plan.Length;', 'const int Actions = 45;'],
    [
      'new StepSpec(StepKind.Adjust, 1, 10, "Effects volume adjusted"),',
      'new StepSpec(StepKind.Adjust, 1, 9, "Effects volume adjusted"),',
    ],
    [
      'new StepSpec(StepKind.Adjust, 0, 11, "Vibration adjusted"),',
      'new StepSpec(StepKind.Adjust, 0, 10, "Vibration adjusted"),',
    ],
    [
      'new StepSpec(StepKind.Adjust, 2, 12, "Bloom adjusted"),',
      'new StepSpec(StepKind.Adjust, 2, 11, "Bloom adjusted"),',
    ],
    [
      'new StepSpec(StepKind.Adjust, 2, 13, "Flight shadows adjusted"),',
      'new StepSpec(StepKind.Adjust, 2, 12, "Flight shadows adjusted"),',
    ],
    [
      'new StepSpec(StepKind.Adjust, 2, 89, "Engine exhaust + shield impacts adjusted"),',
      'new StepSpec(StepKind.Adjust, 2, 15, "Engine exhaust + shield impacts adjusted"),',
    ],
    [
      'new StepSpec(StepKind.Adjust, 2, 14, "Effects quality adjusted"),',
      'new StepSpec(StepKind.Adjust, 2, 13, "Effects quality adjusted"),',
    ],
    [
      'new StepSpec(StepKind.Adjust, 2, 15, "Cloud atmosphere adjusted"),',
      'new StepSpec(StepKind.Adjust, 2, 14, "Cloud atmosphere adjusted"),',
    ],
    ['case 10:\n                    return a.Sfx != b.Sfx;', 'case 10:\n                    return false;'],
    [
      'case 12:\n                    return a.VisualBloom != b.VisualBloom;',
      'case 12:\n                    return false;',
    ],
    [
      'case 89:\n                    return a.VisualCombat != b.VisualCombat;',
      'case 89:\n                    return false;',
    ],
    [
      'Text = Exists && idx != 9 && (idx < 5 || idx > 8) ? PlayerPrefs.GetString(key, "") : null;',
      'Text = Exists && idx < 5 ? PlayerPrefs.GetString(key, "") : null;',
    ],
  ]) {
    assert.equal(smoke.split(find).length, 2, `unique test guard mutant: ${find}`);
    assert.throws(() => guard(smoke.replace(find, bad)), assert.AssertionError);
  }
});

test('existing combat voice consumes saved effects pref through master × SFX × proximity, without editing voice', () => {
  const equation = combat.match(/voices\[i\]\.volume = (muted \? 0 : [^;]+);/);
  assert(equation, 'actual combat AudioSource volume calculation');
  const volume = (source, master, effects, proximity, muted) => {
    const match = source.match(/voices\[i\]\.volume = (muted \? 0 : [^;]+);/);
    assert(match);
    return Function(
      'master',
      'effects',
      'proximity',
      'muted',
      'i',
      `return ${match[1]}`,
    )(master, effects, [proximity], muted, 0);
  };
  assert.equal(volume(combat, 0.8, 0.5, 0.25, false), 0.1);
  assert.equal(volume(combat, 0.8, 0.5, 0.25, true), 0);
  assert.equal(volume(combat, 0, 0.5, 0.25, false), 0);
  assert.equal(volume(combat, 0.8, 0, 0.25, false), 0);
  assert.match(combat, /PlayerPrefs\.GetFloat\(Pref \+ "master", \.8f\)/);
  assert.match(combat, /PlayerPrefs\.GetFloat\(Pref \+ "sfx", 1f\)/);
  assert.match(settings, /store\.Write\(\s*AudioPrefix \+ "master",/);
  assert.match(panel, /app\?\.ApplyAudioPolicy\(\);/);
  assert.match(appSource, /public void ApplyAudioPolicy\(\)[\s\S]*?combatSfx\?\.SetBus\(EngineBusMuted\);/);
  const bypass = combat.replace(equation[0], 'voices[i].volume = muted ? 0 : master * proximity[i];');
  assert.notEqual(bypass, combat);
  assert.notEqual(volume(bypass, 0.8, 0.5, 0.25, false), 0.1, 'effect bypass mutant is rejected');
});

test('Effects row preserves installed source-control action, key and pad labels', () => {
  const start = panel.indexOf('bool anyBindingVisible = false;');
  const end = panel.indexOf('if (!anyBindingVisible)', start);
  assert(start >= 0 && end > start);
  const drawBlock = panel.slice(start, end);
  const signatures = [
    'string actionLabel = SourceControlLabels.Action(i);',
    'GUILayout.Label(actionLabel, NativeFonts.ForText(text, actionLabel));',
    'SourceControlLabels.Key(Input.Key(i))',
    'SourceControlLabels.PadAction(Input, NativeInputOptions.Actions[i])',
    'int kIndex = 27 + row * 2, pIndex = kIndex + 1;',
  ];
  for (const signature of signatures) {
    assert(drawBlock.includes(signature), `missing composed original control label/offset: ${signature}`);
    const mutant = drawBlock.replace(signature, '/* removed source control label */');
    assert.notEqual(mutant, drawBlock);
    assert(!mutant.includes(signature), 'deleted label must fail source guard');
  }
  assert(!panel.includes('GUILayout.Label(actionLabel, text);'), 'do not restore old shortened action text');
  assert(!panel.includes('NativeInputOptions.KeyLabel(Input.Key(i))'), 'do not restore old physical key shortcut');
});

test('Video Ultra tier navigation, quality settings, and Enter-toggle bounds', () => {
  assert.match(settings, /public enum NativeVisualQuality \{ Low, Medium, High, Ultra \}/);
  assert.match(settings, /public enum NativeGraphicsPreset \{ Custom, Low, Medium, High, Ultra \}/);
  assert.match(settings, /public NativeVisualQuality VisualQuality = NativeVisualQuality\.Ultra;/);
  assert.match(settings, /Math\.Min\(\(int\)NativeVisualQuality\.Ultra, \(long\)VisualQuality \+ direction\)/);
  assert.match(panel, /selected == 14 \? \(Model\.VisualQuality == NativeVisualQuality\.Ultra \? -1 : 1\)/);
  assert.match(
    panel,
    /QualitySettings\.antiAliasing = Model\.VisualAntiAliasing && Model\.EnhancedGraphics[\s\S]*?Model\.VisualQuality == NativeVisualQuality\.Ultra \? 8 : 4/,
  );
  assert.match(
    panel,
    /QualitySettings\.anisotropicFiltering = Model\.VisualQuality == NativeVisualQuality\.Ultra[\s\S]*?AnisotropicFiltering\.ForceEnable[\s\S]*?AnisotropicFiltering\.Enable/,
  );
  assert.match(
    panel,
    /QualitySettings\.pixelLightCount = Model\.VisualQuality == NativeVisualQuality\.Ultra[\s\S]*?\? 8/,
  );
});
