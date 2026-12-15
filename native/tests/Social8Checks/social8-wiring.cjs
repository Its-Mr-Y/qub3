'use strict';
// Check staged production hooks; offline references compile actual installed Core/UI, not a copy.
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const root = path.join(__dirname, '../../..');
const read = p => fs.readFileSync(path.join(root, p), 'utf8');
const app = read('native/Unity/Assets/QUB3/Runtime/NativeApp.cs');
const game = read('native/Unity/Assets/QUB3/Core/Game.cs');
const session = read('native/Unity/Assets/QUB3/Core/Session.cs');
const protocol = read('native-protocol.cjs');
for (const part of [
  'bool social = matches || Flag("--native-social");',
  ': matches ? 9\n                    : social ? 8 : mining ? 7 : fishing ? 6',
  'bool mining = social || Flag("--native-mining");',
  'nativeSocialRequested = launch.Social;',
  'nativeMiningRequested = launch.Mining;',
  'socialPanel = gameObject.AddComponent<NativeSocialPanel>()',
  'socialPanel.Capture(game,',
  'game.SkillEdges.Clear();',
  '|| (socialPanel?.OwnsInput ?? false)',
])
  assert(app.includes(part), 'missing native app social hook: ' + part);
for (const part of [
  'public readonly NativeSocial Social = new NativeSocial();',
  'Social.Negotiate(',
  'Social.Accept(m, now)',
  'Social.ChangeSector();',
  'Social.Reset();',
  'public bool SendSocial(',
])
  assert(game.includes(part), 'missing Game social hook: ' + part);
assert(session.includes('nativeMinor != 6 && nativeMinor != 7 && nativeMinor != 8'), 'Session allows exact7+8+9');
assert(
  session.includes('internal static bool MiningWelcome(') && session.includes('internal static bool SocialWelcome('),
  'Session has distinct mining7 and social8 gates',
);
assert(
  game.includes('MiningSupported = Session.RequestedMinor >= 7') &&
    game.includes('&& MiningSupported && (Session.RequestedMinor == 8 ? Session.SocialWelcome(m)') &&
    game.includes('Session.RequestedMinor == 8 && !Social.Supported') &&
    game.includes('&& Social.Supported && MiningSupported'),
  'Game8 actually enables negotiated mining',
);
assert(
  session.includes('["minor"] = HelloMinor') &&
    session.includes('public int HelloMinor => OfferTrial ? 13 : RequestedMinor;') &&
    session.includes('OfferTrial = offerTrial && nativeMinor == 12;'),
  'Session requests only explicit minor',
);
assert(
  protocol.includes('protocol.minor >= 8') &&
    protocol.includes("'sector-social'") &&
    protocol.includes('social(protocol) && socialOperations.has(operation)'),
  'backend social allowlist capability',
);
for (const forbidden of ['queue', 'ready', 'practice', 'rank', 'hack', 'tp', 'fishx'])
  assert(
    !protocol.match(new RegExp("socialOperations = new Set\\(\\[[^\\]]*'" + forbidden + "'")),
    'social operation leak: ' + forbidden,
  );
console.log('social8 staged Core/Runtime/Session/server hook assertions passed');
