'use strict';
// Compiles the unchanged production MenuCommandNeutral METHOD, extracted from
// the real observer, against actual Core. No Unity/player or simulation stubs.
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const cp = require('node:child_process');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const text = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFreecamSmoke.cs'), 'utf8');
const match = text.match(
  /        static bool MenuCommandNeutral\(Command sampled, bool engineOff, bool gearDown\)\s*\{[\s\S]*?\n        \}/g,
);
assert.equal(match?.length, 1, 'one actual production observer method, not a replacement model');
const scratch = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-freecam-menu-source-'));
try {
  const file = path.join(scratch, 'MenuNeutralProbe.cs');
  fs.writeFileSync(
    file,
    `using System;\nusing Qub3.Native;\nnamespace Qub3.UnityClient { public static class MenuNeutralProbe {\n${match[0]}\npublic static bool Run(Command c, bool engine, bool gear) => MenuCommandNeutral(c, engine, gear);\n}}\n`,
  );
  const dotnet = process.env.DOTNET || 'dotnet';
  const result = cp.spawnSync(
    dotnet,
    [
      'run',
      '--project',
      path.join(__dirname, 'FreecamSmokeChecks.csproj'),
      `-p:MenuNeutralSource=${file}`,
      '-p:NoIncremental=true',
      '-p:UseSharedCompilation=false',
    ],
    { encoding: 'utf8', timeout: 60000 },
  );
  if (result.error || result.status !== 0 || !result.stdout.includes('PASS extracted actual observer menu predicate:'))
    throw Error(
      `actual source extraction/C#9 Core test failed: ${result.error || result.status}\n${result.stdout}\n${result.stderr}`,
    );
  process.stdout.write(result.stdout);
} finally {
  fs.rmSync(scratch, { recursive: true, force: true });
}
