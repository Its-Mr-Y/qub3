'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const runtime = path.resolve(__dirname, '../Unity/Assets/QUB3/Runtime');
// NativeApp is a partial class (NativeApp.cs + NativeApp.*.cs); the menu rows and board wiring live in FlightDeck/Authentication.
const app = [
  fs.readFileSync(path.join(runtime, 'NativeApp.cs'), 'utf8'),
  ...fs
    .readdirSync(runtime)
    .filter(f => /^NativeApp\.[^/]*\.cs$/.test(f))
    .sort()
    .map(f => fs.readFileSync(path.join(runtime, f), 'utf8')),
].join('\n');
const station = fs.readFileSync(path.join(runtime, 'NativeStationHangar.cs'), 'utf8');
function guard(source) {
  for (const part of [
    'bool boardAtFrameStart = humanBoards.Opened;',
    'menu || boardAtFrameStart || servicesAtFrameStart',
    'boardAtFrameStart || humanBoards.Opened || servicesAtFrameStart',
    'if (focused && !appPaused) humanBoards.Navigate(',
    '!boardAtFrameStart && !humanBoards.Opened\n                && (menu || !game.SkillRequestsSupported)',
    'if (humanBoards.Opened) { humanBoards.Draw(); return; }',
    'game.Generation != session.Generation || game.Fatal || hostFailed || feedback.Draft.Open',
    '|| !menu || busy || SettingsOpen || (stationUI?.Open ?? false)',
    'NativeMenuSkin.Nav, HumanBoardAvailable, OpenHumanBoard, o);',
    'if (!on) return rect;',
    'selected = at;',
    'humanBoards.Dispose();',
    'flightManifest.Clear();',
    'ReferenceEquals(game, CurrentGame)',
    'game.Generation != session?.Generation',
    '!game.Docked || game.Station.Receipt == null',
    'stationUI.ShowPage(3);',
    'if (!stationUI.Open) { menu = true; return; }',
    'game.Service(new JObject',
  ])
    assert(source.includes(part), part);
  for (const method of ['OnMatchAccepted', 'Reconnect', 'SignOut']) {
    const a = source.indexOf('void ' + method + '(');
    assert(a >= 0, method);
    assert(source.slice(a, a + 500).includes('humanBoards.Close();'), method + ' cancels board');
  }
  // Rows are registered in order and disabled rows are never published as navigable, so the board
  // row exists in keyboard order exactly when it is available, and selection follows the row by id.
  // DrawMinimalPauseMenu is an early-return alternate menu path, and DrawMenuHero switches
  // between Playing ("Resume") and non-Playing ("Fly to the Hub") on the single "resume" row id.
  const minStart = source.indexOf('void DrawMinimalPauseMenu(');
  const minEnd = source.indexOf('void DrawMenuFooter()', minStart);
  assert.ok(minStart >= 0 && minEnd > minStart, 'DrawMinimalPauseMenu section present');
  const minimalIds = [...source.slice(minStart, minEnd).matchAll(/MenuRowButton\("([a-z]+)"/g)].map(x => x[1]);
  assert.equal(new Set(minimalIds).size, minimalIds.length, 'no duplicate minimal pause row id');
  const fullMenuSource = (source.slice(0, minStart) + source.slice(minEnd)).replace(
    'MenuRowButton("resume", "Fly to the Hub"',
    '/* else resume */ MenuRowButton_Alt("resume", "Fly to the Hub"',
  );
  const rowIds = [...fullMenuSource.matchAll(/MenuRowButton\("([a-z]+)"/g)].map(x => x[1]);
  assert.equal(new Set(rowIds).size, rowIds.length, 'no duplicate menu row id');
  const navPos = ['workshop', 'hangar', 'skills', 'board', 'settings'].map(id =>
    source.indexOf('MenuRowButton("' + id + '"'),
  );
  assert.ok(
    navPos.every(p => p >= 0),
    'nav rows registered',
  );
  assert.deepEqual(
    [...navPos].sort((a, b) => a - b),
    navPos,
    'nav registration order',
  );
  assert.ok(source.includes('selectedRowId'), 'selection follows row id');
}
test('new menu journeys preserve current-session input, cancellation and docked request barriers', () => {
  guard(app);
  assert.match(
    station,
    /void HangarView\(\)[\s\S]*?NativeHangarStatistics\.Draw\(Catalog, profile, text, title, comparedHullId\);/,
  );
  for (const part of [
    'boardAtFrameStart || humanBoards.Opened || servicesAtFrameStart',
    'if (focused && !appPaused) humanBoards.Navigate(',
    'game.Generation != session?.Generation',
    '!game.Docked || game.Station.Receipt == null',
  ])
    assert.throws(() => guard(app.replace(part, 'false')), assert.AssertionError);
});
