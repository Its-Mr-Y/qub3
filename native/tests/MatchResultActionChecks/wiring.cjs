'use strict';
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const read = name => fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3', name), 'utf8');
const panel = read('Runtime/NativeMatchPanel.cs');
const app = read('Runtime/NativeApp.cs');
const game = read('Core/Game.cs');
const state = read('Core/CompetitiveMatchState.cs');
function verify(p, a, g, s) {
  assert.match(p, /r\.Trial != null && r\.Mode != "duel"/);
  assert.match(
    p,
    /Row\("result-again", MatchResultActions\.AgainLabel\(r\), \(\) => game\.MatchResultAction\(true, Mode\)\);/,
  );
  assert.match(p, /Row\("result-menu", "MENU", \(\) => game\.MatchResultAction\(false\)\);/);
  assert.match(p, /if \(game\.MatchResultPending\)/);
  assert.doesNotMatch(
    p.slice(p.indexOf('if (state.Finished != null)'), p.indexOf('if (state.InMatch)')),
    /Session\.Send|MatchControl\(/,
  );
  assert.match(a, /matchPanel\.Draw\(game\)/);
  assert.match(g, /state\.FinishedMid != matchMid/);
  assert.match(g, /!MatchResultActions\.NativePermitted\(requests, TrialSupported\)/);
  assert.match(g, /Generation != Session\.Generation/);
  assert.match(g, /resultActionSent = true;[\s\S]*foreach \(var request in requests\) Session\.Send\(request\);/);
  assert.match(s, /Finished = result; FinishedMid = Mid; Mid = -1;/);
}
verify(panel, app, game, state);
const mutations = [
  [panel.replace('game.MatchResultAction(true, Mode)', 'game.MatchControl("queue", Mode)'), app, game, state],
  [panel.replace('r.Trial != null && r.Mode != "duel"', 'false'), app, game, state],
  [panel, app, game.replace('!MatchResultActions.NativePermitted(requests, TrialSupported)', 'false'), state],
  [panel.replace('game.MatchResultAction(false)', 'game.Reconnect()'), app, game, state],
  [panel.replace('if (game.MatchResultPending)', 'if (false)'), app, game, state],
  [panel, app.replace('matchPanel.Draw(game)', '/* match panel omitted */'), game, state],
  [panel, app, game.replace('state.FinishedMid != matchMid', 'false'), state],
  [panel, app, game.replace('resultActionSent = true;', 'resultActionSent = false;'), state],
  [panel, app, game, state.replace('FinishedMid = Mid;', 'FinishedMid = -1;')],
];
for (const variant of mutations) {
  assert.notDeepEqual(variant, [panel, app, game, state]);
  assert.throws(() => verify(...variant), assert.AssertionError);
}
console.log('PASS installed UI->typed Game->accepted receipt wiring and ' + mutations.length + ' wrong variants');
