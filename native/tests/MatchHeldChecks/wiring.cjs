'use strict';
// Source-only host seam check. Does NOT execute Unity or claim held input observed.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const app = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
const leaf = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeMatchScoreboard.cs'), 'utf8');
const input = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFlightInput.cs'), 'utf8');
function check(a = app, l = leaf) {
  const contains = (s, snippet) => assert.ok(s.includes(snippet), 'missing exact host seam: ' + snippet);
  const index = s => a.indexOf(s);
  contains(a, 'matchScoreboard.BeginFrame();');
  contains(a, 'flightInput.Held("board", k, Mouse.current)');
  contains(a, 'flightInput.PadHeld("board", pad)');
  contains(a, 'bool menuOpenedThisFrame = false;');
  contains(a, 'matchScoreboard.Capture(game,');
  contains(a, 'matchScoreboard.Draw(game, focused && !appPaused && !busy,');
  contains(a, 'freecam.Active || freecamFrameOwned || hostFailed || game.Fatal');
  assert.ok(index('matchScoreboard.BeginFrame();') < index('if (game == null)'));
  assert.ok(index('bool menuOpenedThisFrame = false;') < index('matchScoreboard.Capture(game,'));
  assert.ok(index('matchScoreboard.Capture(game,') < index('game.SkillEdges.Observe('));
  assert.ok(index('matchScoreboard.Draw(game,') < index('if (menu || game.Fatal || hostFailed)'));
  contains(l, 'MatchScoreLayout.CanShowHeld(game.Matches,');
  contains(l, 'actor.ScopeGeneration == game.Generation');
  contains(l, 'actor.ScopeWorldEpoch == game.WorldEpoch');
  contains(l, 'actor.ScopeMid == game.MatchMid');
  contains(l, 'MatchScoreLayout.Loadout(actor.Loadout, catalog)');
  assert.doesNotMatch(l, /\.MatchControl\(|\.Send\(|\.Step\(|\.Snapshot\(|\.Begin\(/);
}
check();
assert.match(input, /public bool Held\(string action, Keyboard k, Mouse m\) => KeyAction\(action, k, m, false\)/);
assert.match(input, /public bool PadHeld\(string action, Gamepad p\) => !padAwaitRelease/);
for (const [label, wrongApp, wrongLeaf] of [
  ['keyboard hold removed', app.replaceAll('flightInput.Held("board", k, Mouse.current)', 'false'), leaf],
  ['unchorded pad hold removed', app.replaceAll('flightInput.PadHeld("board", pad)', 'false'), leaf],
  ['early return keeps previous board', app.replace('matchScoreboard.BeginFrame();', ''), leaf],
  ['menu opening order reversed', app.replace('bool menuOpenedThisFrame = false;', ''), leaf],
  ['world epoch removed', app, leaf.replaceAll('actor.ScopeWorldEpoch == game.WorldEpoch', 'true')],
  ['loadout made up', app, leaf.replaceAll('MatchScoreLayout.Loadout(actor.Loadout, catalog)', '"SYNTHETIC"')],
]) {
  assert.notEqual(wrongApp + wrongLeaf, app + leaf);
  assert.throws(() => check(wrongApp, wrongLeaf), undefined, label);
}
console.log('PASS exact held-board source seam and six in-memory wrong variants');
