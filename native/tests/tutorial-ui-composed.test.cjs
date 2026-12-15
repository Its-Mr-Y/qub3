'use strict';
// Source-execute the exact NativeApp UI and command gates; no Unity Editor/player.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { execFileSync } = require('node:child_process');
const root = path.resolve(__dirname, '../..');
const pin = process.env.QUB3_QA_SOURCE_SHA;
const source = file =>
  pin
    ? execFileSync('git', ['-C', root, 'show', `${pin}:${file}`], { encoding: 'utf8' })
    : fs.readFileSync(path.join(root, file), 'utf8');
const host = source('native/Unity/Assets/QUB3/Runtime/NativeApp.cs');
const flight = source('native/Unity/Assets/QUB3/Runtime/NativeFlightInput.cs');
const game = source('native/Unity/Assets/QUB3/Core/Game.cs');
const browser = source('public/_partB.js');
function extract(anchor) {
  assert.equal(host.split(anchor).length, 2, `one installed ${anchor.trim()} predicate`);
  return host.split(anchor)[1].split(';')[0].trim();
}
const gate = extract('        bool TutorialCompletionOwnsInput =>\n');
const input = extract('            bool enabled =\n');
const overlay = extract('        public bool IsOverlayOpen =>\n');
function context(sector = 'tut', complete = true) {
  return {
    game: {
      TutorialSupported: true,
      Sector: sector,
      Tutorial: { Active: true, Complete: complete },
      Playing: true,
      LocalAlive: true,
      Fatal: false,
      World: { Ready: true, StrictSector: true, AllowTutorial: true, Mid: 32 },
      MatchMid: 32,
      Generation: 3,
    },
    session: { Connected: true, Generation: 3 },
    FlightControlsReady: true,
    focused: true,
    SmokeMode: false,
    appPaused: false,
    menu: false,
    menuAtFrameStart: false,
    SettingsOpen: false,
    riskInput: false,
    stationUI: null,
    freecam: { Active: false },
    freecamFrameOwned: false,
    socialPanel: null,
    salvageView: null,
    riskPanel: null,
    hostFailed: false,
  };
}
const truth = (expression, vars) => Boolean(vm.runInNewContext(`(${expression})`, vars));
function admitted(sector, complete, mutate) {
  const vars = context(sector, complete);
  vars.tutorialInputOwned = truth(gate, vars);
  return { owned: vars.tutorialInputOwned, enabled: truth(mutate || input, vars), overlay: truth(overlay, vars) };
}
test('completed original tutorial owns input only in current source-accepted lesson', () => {
  const done = admitted('tut', true),
    earlier = admitted('tut', false),
    hub = admitted('hub', true);
  assert.deepEqual(
    done,
    { owned: true, enabled: false, overlay: false },
    'completion panel must remain visible with flight disabled',
  );
  assert.deepEqual(earlier, { owned: false, enabled: true, overlay: false }, 'lesson steps0–3 remain playable');
  assert.deepEqual(hub, { owned: false, enabled: true, overlay: false }, 'Hub flight not globally disabled');
  const wrongWorld = context();
  wrongWorld.game.World.Mid = 31;
  assert.equal(truth(gate, wrongWorld), false, 'wrong world match cannot own completion');
  const stale = context();
  stale.session.Generation = 2;
  assert.equal(truth(gate, stale), false, 'stale session never owns tutorial completion');
  const disconnected = context();
  disconnected.session.Connected = false;
  assert.equal(truth(gate, disconnected), false, 'disconnected state cannot own live tutorial');
  const disabled = context();
  disabled.game.TutorialSupported = false;
  assert.equal(truth(gate, disabled), false, 'legacy protocol does not grant tutorial UI');
  const mutant = input.replace('&& !tutorialInputOwned', '');
  assert.notEqual(mutant, input, 'specific guard exists exactly once');
  assert.throws(
    () => assert.equal(admitted('tut', true, mutant).enabled, false),
    /true !== false/,
    'independent missing-guard mutant reproduces original failure',
  );
});
test('completion releases pointer and held input before Poll, focuses original finish button', () => {
  const original = browser.slice(browser.indexOf('function nextTut() {'), browser.indexOf('function tutUpdate() {'));
  assert.match(
    original,
    /if \(st\.done\) \{[\s\S]*?for \(const k in K\) K\[k\] = false;[\s\S]*?unlockPointer\(\);[\s\S]*?\$\('#tutdone'\)\.focus/,
  );
  const transition = host.slice(
    host.indexOf('bool tutorialInputOwned = TutorialCompletionOwnsInput;'),
    host.indexOf('if (combatAudioWasAlive && !game.LocalAlive)'),
  );
  assert.match(
    transition,
    /if \(tutorialJustOpened\)\s*\{\s*ResetInput\(\);\s*game\.SkillEdges\.Clear\(\);\s*targetAdapter\?\.Suspend\(\);[\s\S]*?Cursor\.lockState = CursorLockMode\.None;\s*Cursor\.visible = true;\s*tutorialFocusRequested = true;/,
  );
  assert.ok(
    host.indexOf('bool tutorialInputOwned = TutorialCompletionOwnsInput;') <
      host.indexOf('FreeFlightCommandAxes axes = flightInput.Poll('),
    'release/reset occurs before pointer-lock-loss detector',
  );
  assert.match(
    flight,
    /public void Reset\(\)[\s\S]*?lockKnown = wasLocked = false;[\s\S]*?PointerLockReleased = false;/,
  );
  assert.match(host, /menuAtFrameStart \|= tutorialInputOwned;/);
  assert.match(host, /socialPanel\.Capture\(game,[\s\S]*?tutorialInputOwned \|\| riskInput/);
  assert.match(
    host,
    /GUI\.SetNextControlName\("tutorialDone"\);[\s\S]*?GUI\.FocusControl\(tutorialSelection == 0 && !lesson\.Finishing \? "tutorialDone" : "tutorialLeave"\)/,
  );
  const bad = transition.replace('Cursor.lockState = CursorLockMode.None', 'Cursor.lockState = CursorLockMode.Locked');
  assert.throws(
    () => assert.match(bad, /Cursor\.lockState = CursorLockMode\.None;/),
    /The input did not match/,
    'independent wrong-lock mutant rejected',
  );
});
test('flight/skills/weapons neutralize while completion buttons retain controller and keyboard selection', () => {
  assert.match(
    host,
    /&& !tutorialInputOwned;\s*(?:\/\/ Original act\('board'\)|\/\/ Same captured unrounded frame clock)/,
  );
  assert.match(host, /if \(!enabled && !freecam\.Active\)\s*ResetInput\(\)/);
  assert.match(host, /brake = !enabled \|\| axes\.Brake/);
  assert.match(host, /enabled && game\.CombatFireSupported/);
  assert.match(host, /game\.SkillEdges\.Observe\(game\.SkillScope,\s*enabled && game\.SkillRequestsSupported/);
  assert.match(
    host,
    /tutorialInputOwned && !tutorialJustOpened[\s\S]*?pad\?\.dpad\.down\.wasPressedThisFrame[\s\S]*?pad\?\.buttonSouth\.wasPressedThisFrame[\s\S]*?game\.FinishTutorial\(\)/,
  );
  assert.match(host, /GUI\.SetNextControlName\("tutorialLeave"\);[\s\S]*?game\.SkipTutorial\(\)/);
  const body = game.slice(game.indexOf('public void Step(Command command)'), game.indexOf('public void Flush()'));
  assert.match(body, /batch\.Add\(Predictor\.Predict\(command\)\)/);
  assert.doesNotMatch(body, /Tutorial\.Complete/, 'no Game authority bypass or forced lesson completion added');
});

// The completion panel is not just a flight/fire barrier: the browser's
// released keyboard and pad never latch the cockpit/chase POV action either.
test('completed tutorial cannot toggle POV before the main enabled input gate', () => {
  const controls = source('public/_partC.js');
  assert.match(browser, /if \(st\.done\) \{[\s\S]*?G\.released = true;/);
  assert.match(controls, /if \(!e\.repeat && !G\.released\) latchSkill\(e\.code\)/);
  assert.match(
    controls,
    /if \(G\.state === 'match' && !G\.released && !topOverlay\(\)\)\s*for \(const \[a\] of ACTIONS\) if \(padBindingEdge\(BP\[a\]\)\) latchSkill\(a, true\)/,
  );
  assert.match(browser, /if \(pad \? code === 'pov' : BK\.pov === code\) togglePov\(\)/);
  const action = 'settings.SetCockpit(cockpit);';
  assert.equal(host.split('flightInput.Pressed("pov", k, Mouse.current)').length, 2, 'one mapped POV input branch');
  const i = host.indexOf(action, host.indexOf('flightInput.Pressed("pov", k, Mouse.current)'));
  const start = host.lastIndexOf('            if (\n', i);
  assert.ok(start >= 0, 'POV is a discrete preflight branch');
  const statement = host.slice(start, host.indexOf('            {', start));
  const expression = statement.slice(statement.indexOf('if (') + 4, statement.lastIndexOf(')')).trim();
  const actual = (sector, complete, keyboard, pad, mutate = expression) => {
    const vars = context(sector, complete);
    vars.tutorialInputOwned = truth(gate, vars);
    vars.game.Death = { Show: false };
    Object.assign(vars, {
      settingsAtFrameStart: false,
      servicesAtFrameStart: false,
      k: {},
      pad: {},
      Mouse: { current: null },
      flightInput: { Pressed: () => keyboard, PadPressed: () => pad },
    });
    return truth(mutate, vars);
  };
  assert.equal(actual('tut', true, true, false), false, 'finished lesson blocks mapped keyboard POV');
  assert.equal(actual('tut', true, false, true), false, 'finished lesson blocks mapped pad POV');
  assert.equal(actual('tut', false, true, false), true, 'early playable lesson retains keyboard POV');
  assert.equal(actual('hub', true, false, true), true, 'Hub retains controller POV');
  const wrong = expression.replace('&& !tutorialInputOwned', '');
  assert.notEqual(wrong, expression, 'specific ownership guard exists in installed POV predicate');
  assert.equal(actual('tut', true, true, false, wrong), true, 'production missing-guard mutant leaks key POV');
  assert.equal(actual('tut', true, false, true, wrong), true, 'production missing-guard mutant leaks pad POV');
});
