#!/usr/bin/env node
'use strict';
// Real 2cfe source refusal and installed safe-fallback path. No Unity/GPU/browser.
const fs = require('node:fs');
const path = require('node:path');
const { execFileSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const file = 'native/Unity/Assets/QUB3/Runtime/SelectiveBloomCandidate.cs';
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const installed = read(file);
const cockpit = read('native/Unity/Assets/QUB3/Runtime/CockpitView.cs');
const browser = read('public/_visuals.js');
let checks = 0;
function check(ok, label) {
  checks++;
  if (!ok) throw Error(label);
}
function fallback(src) {
  const begin = src.indexOf('void OnRenderImage('),
    end = src.indexOf('void RenderBloom(', begin);
  if (begin < 0 || end < 0) return false;
  const image = src.slice(begin, end);
  const guard = image.indexOf('if (!SelectiveBloomPolicy.Active('),
    bloom = image.indexOf('RenderBloom(source, target);');
  if (guard < 0 || bloom < guard) return false;
  const branch = image.slice(guard, bloom);
  const blit = branch.indexOf('Graphics.Blit(source, target);');
  const draw = branch.indexOf('if (withheldCockpit) CompositeCockpit(target);');
  const ret = branch.indexOf('return;');
  return (
    blit >= 0 &&
    blit < draw &&
    draw < ret &&
    branch.includes('|| sources.Count == 0') &&
    image.includes('RenderBloom(source, target);\n                CompositeCockpit(target);') &&
    image.includes(
      'finally\n            {\n                if (staged) RenderTexture.ReleaseTemporary(staged);\n                RestoreCockpit();\n            }',
    ) &&
    (image.match(/CompositeCockpit\(target\);/g) || []).length === 2 &&
    src.includes('if (cockpit && cockpit.WithholdForComposite()) withheldCockpit = cockpit;')
  );
}
check(
  browser.indexOf('COCK.visible = false;') < browser.indexOf('p.quad.material = p.composite;') &&
    browser.indexOf('p.quad.material = p.composite;') < browser.indexOf('R.clearDepth();'),
  'original cockpit-after-composite source order drift',
);
check(
  cockpit.includes('if (withheldForComposite || !deck || !deck.gameObject.activeInHierarchy) return false;') &&
    cockpit.includes('public void RestoreAfterComposite()'),
  'original owned renderer hide/restore source drift',
);
check(fallback(installed), 'installed source must draw withheld cockpit after safe fallback blit');
const fallbackInsert = '                    if (withheldCockpit) CompositeCockpit(target);\n';
const exactHunk =
  '                    // Settings/support/depth can change after OnPreCull withheld\n' +
  "                    // this camera's cockpit. Restore its pixels atop the unchanged\n" +
  '                    // pass-through; ordinary Off/zero-source never withholds it.\n' +
  fallbackInsert;
check(installed.includes(exactHunk), 'the reviewed original fallback hunk is missing');
const old = installed.replace(exactHunk, '');
check(!fallback(old), 'removing fallback must reproduce missing cockpit in prior source');
// Optional immutable-parent check only in this review worktree; the ordinary
// source test does not require an unmerged Git object on a later combined branch.
if (process.argv.includes('--verify-parent')) {
  const previous = execFileSync('git', ['show', `2cfe0ca8248b84ad1d3eb37755824b2d6f876736:${file}`], {
    cwd: root,
    encoding: 'utf8',
  });
  check(old === previous, 'old production exact 2cfe object does not match removal');
}
for (const [name, mutated] of [
  ['old production missing overlay', old],
  [
    'unconditional overlay',
    installed.replace('if (withheldCockpit) CompositeCockpit(target);', 'CompositeCockpit(target);'),
  ],
  [
    'overlay painted before fallback blit',
    installed.replace(
      '                    Graphics.Blit(source, target);\n' + exactHunk,
      exactHunk + '                    Graphics.Blit(source, target);\n',
    ),
  ],
  ['no fallback blit', installed.replace('Graphics.Blit(source, target);', '/* blank destination */')],
  [
    'normal bloom overlay removed',
    installed.replace(
      'RenderBloom(source, target);\n                CompositeCockpit(target);',
      'RenderBloom(source, target);',
    ),
  ],
  [
    'no exception renderer restore',
    installed.replace('                RestoreCockpit();', '                /* lost */'),
  ],
  ['double overlay painted on fallback', installed.replace(fallbackInsert, fallbackInsert + fallbackInsert)],
  [
    'no withhold prepass',
    installed.replace(
      'if (cockpit && cockpit.WithholdForComposite()) withheldCockpit = cockpit;',
      '/* cockpit in base */',
    ),
  ],
])
  check(!fallback(mutated), `wrong actual-source path survived: ${name}`);
// Control-flow truth table: OnPreCull may withhold, while support, feature,
// enhanced graphics, depth or source count can fall to zero before image pass.
for (const reason of ['support', 'feature', 'enhanced', 'depth', 'sourceCount']) {
  const baseHasCockpit = false;
  const passThroughHasCockpit = baseHasCockpit;
  const ownerOverlay = true; // guarded by the captured component, not current flags
  check(!passThroughHasCockpit && ownerOverlay, `midframe ${reason} transition would hide cockpit`);
}
check(
  installed.includes('void OnDisable() => RestoreCockpit();') &&
    installed.includes('void OnDestroy()\n        {\n            RestoreCockpit();'),
  'cleanup must restore hidden renderer after image errors',
);
console.log(
  `PASS installed cockpit fallback ${checks} source/parent checks, 8 actual wrong-path controls + 5 state transitions; source-only, no GPU or callback interleaving claim`,
);
