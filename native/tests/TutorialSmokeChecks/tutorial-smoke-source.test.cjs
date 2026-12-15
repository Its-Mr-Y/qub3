'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const boot = read('native/Unity/Assets/QUB3/Runtime/NativeTutorialSmoke.cs');
const helper = read('native/Unity/Assets/QUB3/Core/NativeTutorialSmokeGuard.cs');
const game = read('native/Unity/Assets/QUB3/Core/Game.cs');
const host = read('native/Unity/Assets/QUB3/Runtime/NativeApp.cs');
const browser = read('public/_partB.js');
const node = read('server.js');
test('actual original browser releases input at done and requires real step inputs', () => {
  assert.match(
    browser,
    /if \(st\.done\) \{[\s\S]*?for \(const k in K\) K\[k\] = false;[\s\S]*?unlockPointer\(\);[\s\S]*?\$\('#tutdone'\)\.focus/,
  );
  assert.match(browser, /P\.pos\.distanceTo\(tu\.mark\) < 35/);
  assert.match(browser, /st\.brake && act\('brake'\) && P\.vel\.length\(\) < 2/);
  assert.match(browser, /P\.kills - tu\.k0 >= st\.kills/);
  assert.match(browser, /P\.cd\[st\.use\] > tu\.c0 \+ 0\.5/);
  assert.match(node, /const TUT = \{ name: 'Tutorial', score: 1e9, time: 900, kill: 0, min: 0 \}/);
});
test('observer cannot silently substitute direct UI callback, game outcome or fake server authority', () => {
  assert.doesNotMatch(
    boot,
    /\b(?:app|g|game|session)\.(?:StartTutorial|FinishTutorial|SkipTutorial|Send|Step|Pump|Predict|Motion|Kill|Cooldown|Response)\s*\(/,
  );
  assert.doesNotMatch(boot, /\b(?:Tutorial|World|Ships|Predictor|Profile|SkillEdges)\.[A-Za-z]+\s*=(?!=)/);
  assert.doesNotMatch(boot, /ActivatePracticeForSmoke|\.Invoke\(g|\.Invoke\(app,\s*new/);
  assert.match(
    boot,
    /InputSystem\.QueueStateEvent\(mouse, fire \|\| mouseClick \? state\.WithButton\(MouseButton\.Left\)/,
  );
  assert.match(boot, /Need\(finishX > 0 && finishY > 0/);
  assert.match(boot, /Need\(clickX > 0 && clickY > 0/);
  assert.match(boot, /g\.Tutorial\.AcceptedDone/);
  assert.match(boot, /g\.SkillEdges\.Pending == 0/);
  assert.match(boot, /natural900SecondTimeoutTested/);
});
test('protocol12 strict tut practice and normal Hub buttons remain source routes', () => {
  assert.match(
    game,
    /TutorialSupported && mode == "tut"[\s\S]*?m\["tutorial"\].*?Boolean[\s\S]*?m\["practice"\].*?Boolean/,
  );
  assert.match(host, /MenuRowButton\("lesson", "Flight lesson",[\s\S]*?game\.StartTutorial\(\)/);
  assert.match(host, /MenuRowButton\("lesson-finish", "Fly to the Hub",[\s\S]*?game\.FinishTutorial\(\)/);
  assert.match(helper, /alreadyAuthenticated[\s\S]*?port != 18080/);
  assert.match(boot, /Need\(GetComponent<NativeSocialPanel>\(\) != null/);
});
