'use strict';
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const path = require('node:path');
const { test } = require('node:test');

// Source contracts across Unity components; no player, input devices or saved settings required.
const source = name => readFileSync(path.join(__dirname, '../native/Unity/Assets/QUB3/Runtime', name + '.cs'), 'utf8');
const guide = source('NativePilotGuide');
const host = source('NativeApp');

test('briefing and hands-on hints use dispatched flight actions, not other actions sharing a default key', () => {
  const actions = text => [...text.matchAll(/FlightHint\("(\w+)"\)/g)].map(m => m[1]).sort();
  const briefing = actions(guide.slice(0, guide.indexOf('void DrawInteractiveChecklist')));
  const checklist = actions(guide.slice(guide.indexOf('void DrawInteractiveChecklist')));
  assert.deepEqual(briefing, ['boost', 'brake', 'gear', 'pov', 'rollL', 'rollR', 'thrDown', 'thrUp']);
  assert.deepEqual(checklist, ['boost', 'gear', 'pov', 'thrUp']);
  const dispatch = source('NativeFlightInput') + host;
  for (const action of briefing) assert.match(dispatch, new RegExp(`(?:Held|Pressed)\\("${action}"`));
  assert.match(guide, /InputCardHint\(action\)/);
  assert.match(guide, /Open Star Map \(M\)/);
  assert.match(guide, /Open Galactic Command \(G\)/);
});

test('station badges and OPEN targets agree with physical dock routing, including Workshop before Hangar', () => {
  const routes = (text, pattern) => [...text.matchAll(pattern)].map(m => [m[1], m[2]]).sort();
  const dispatch = routes(host, /digit(\d)Key\.wasPressedThisFrame\)\s*dockedPageKey\s*=\s*(\d+)/g);
  const directory = routes(guide, /Hotkey\s*=\s*"\[(\d)\]"[^}]*?StationPage\s*=\s*(\d+)/g);
  assert.equal(dispatch.length, 6);
  assert.deepEqual(directory, dispatch);
  // The guide routes even Skills through OpenDockedStationPage, not the pause menu's off-dock helper.
  assert.doesNotMatch(guide, /entry\.StationPage\s*==\s*5/);
});
