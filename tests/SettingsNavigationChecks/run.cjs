'use strict';
// Compile the actual panel navigation, capture, and scrolling methods without Unity or player prefs.
const fs = require('node:fs');
const path = require('node:path');
const { execFileSync } = require('node:child_process');
const assert = require('node:assert/strict');
const source = fs.readFileSync(
  path.join(__dirname, '../../native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs'),
  'utf8',
);
function between(start, end) {
  const i = source.indexOf(start);
  const j = source.indexOf(end, i + start.length);
  assert(i >= 0 && j > i, start);
  return source.slice(i, j);
}
const panel = `using System; using Qub3.Native; using Qub3.UnityClient;
partial class Panel {
${between('static readonly int[] Bindable', 'GUIStyle text,')}
${between('Vector2 scroll;', 'bool windowChoiceMade,')}
${between('public void ClosePanel()', 'public void SetCockpit(')}
${between('string[] ControllerReference()', 'void DrawControllerQuickReference()')}
${between('void MeasureViewport(', '\n    }')}
}`;
const out = fs.mkdtempSync(path.join(require('node:os').tmpdir(), 'qub3-settings-'));
try {
  const extracted = path.join(out, 'Panel.cs');
  fs.writeFileSync(extracted, panel);
  const run = args => execFileSync(process.env.DOTNET || 'dotnet', args, { stdio: 'inherit', timeout: 60000 });
  run([
    'build',
    path.join(__dirname, 'SettingsNavigationChecks.csproj'),
    '--nologo',
    '-v:q',
    '-p:ExtractedPanel=' + extracted,
    '-p:BaseIntermediateOutputPath=' + path.join(out, 'obj') + path.sep,
    '-p:RestoreSources=' + out,
    '-p:NuGetAudit=false',
    '-o',
    path.join(out, 'bin'),
  ]);
  run([path.join(out, 'bin/SettingsNavigationChecks.dll')]);
} finally {
  fs.rmSync(out, { recursive: true, force: true });
}
