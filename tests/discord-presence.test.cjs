'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = fs.existsSync(path.join(__dirname, '../native/Unity')) ? path.resolve(__dirname, '..') : __dirname;
const read = file => fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3', file), 'utf8');

test('Discord activity retains a single opt-in authenticated installation', () => {
  const app = read('Runtime/NativeApp.cs');
  assert.equal((app.match(/AddComponent<NativeDiscordPresence>/g) || []).length, 1);
  const start = app.indexOf('gameObject.AddComponent<NativeDiscordPresence>()');
  const end = app.indexOf('gameObject.AddComponent<NativeSteamHost>()', start);
  assert(start >= 0 && end > start);
  const callback = app.slice(start, end);
  assert(callback.includes('PlayerPrefs.GetInt("QUB3.DiscordActivity", 0) == 1'));
  assert(callback.includes('game?.Welcomed == true') && callback.includes('game.Session.Connected'));
  assert(callback.includes('SectorNotices.Presence(game.Sector)') && callback.includes(': null;'));
  assert(
    !/Profile|PilotName|callsign|Position|BuildDiscordPresence/.test(callback),
    'sector-only sharing must not acquire account or location details',
  );
  const ui = read('Runtime/NativeApp.AccountScreen.cs');
  assert(ui.includes('Show my sector on Discord') && ui.includes('requested ? 1 : 0'));
});

test('Playing QUB3 uses a separate application from the unchanged Dockbot OAuth flow', () => {
  const presence = read('Runtime/NativeDiscordPresence.cs');
  const oauth = read('Core/DiscordOAuth.cs');
  const activityApp = /const string ApplicationId = "(\d+)"/.exec(presence);
  const loginApp = /const string ClientId = "(\d+)"/.exec(oauth);
  assert(
    activityApp && loginApp && activityApp[1] !== loginApp[1],
    'activity and consent application roles must stay separate',
  );
  assert(!presence.includes('["assets"]'), 'unverified artwork must not prevent activity publication');
  assert(presence.includes('Application.isBatchMode'));
  assert(
    !presence.includes('PresenceSnapshot') && !presence.includes('Preparing for Launch'),
    'no automatic menu sharing',
  );
});
