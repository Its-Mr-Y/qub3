'use strict';
// Installed source checks, not a substitute for lead-owned Editor/player acceptance.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const root = path.join(__dirname, '../../..');
const panel = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeSocialPanel.cs'), 'utf8');
const app = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
let checks = 0;
function need(ok, why) {
  assert(ok, why);
  checks++;
}
function admitted(code) {
  const start = code.indexOf('if (!open && enter &&');
  const end = code.indexOf('if (!open) return false;', start);
  const direct = code.slice(start, end);
  return (
    start >= 0 &&
    end > start &&
    direct.includes('!app.MenuOpenForSocial && app.FlightControlsReady && game.LocalAlive') &&
    direct.includes('&& game.Playing && !game.Social.ChatDisabled') &&
    direct.includes('open = chatEntry = true;') &&
    direct.includes('return true; // neutralize the opening edge')
  );
}
need(admitted(panel), 'source Enter directly opens chat from admitted flight');
need(
  !admitted(panel.replace('&& game.Playing && !game.Social.ChatDisabled', '&& game.Playing && true')),
  'disabled-chat opening mutation rejected',
);
need(
  !admitted(
    panel.replace(
      'if (!open && enter && !app.MenuOpenForSocial && app.FlightControlsReady && game.LocalAlive',
      'if (!open && enter && !app.MenuOpenForSocial && true && game.LocalAlive',
    ),
  ),
  'pre-world chat opening mutation rejected',
);
need(
  panel.includes('(keyboard?.uKey.wasPressedThisFrame ?? false)') &&
    panel.includes('game.SendSocial("pjoin", game.Social.InvitationCode)'),
  'original U requires accepted invite code',
);
need(!panel.includes('keyboard?.gKey.wasPressedThisFrame'), 'unknown camera-aim target never guessed');
const gui = panel.slice(panel.indexOf('        void OnGUI()'));
need(
  gui.includes('GUILayout.BeginScrollView(outerScroll') &&
    gui.indexOf('GUILayout.BeginScrollView(outerScroll') < gui.indexOf('CREATE PARTY') &&
    gui.indexOf('GUILayout.BeginScrollView(outerScroll') < gui.indexOf('INVITE " + pilot.Name') &&
    gui.lastIndexOf('GUILayout.EndScrollView();') > gui.indexOf('INVITE " + pilot.Name'),
  'outer scroll contains party, join and Hub invite actions',
);
need(
  gui.includes('Reveal(action++, viewport)') && gui.includes('Reveal(2, viewport)'),
  'pad action changes reveal offscreen controls',
);
need(
  gui.includes('Mathf.Min(530, Screen.height - 24)') && gui.includes('Mathf.Max(96f, h - 48f)'),
  'small 640x360 display retains scroll viewport',
);
need(
  !gui.includes('new GUIStyle(') && panel.includes('NativeFonts.Apply(') && gui.includes('NativeFonts.ForText('),
  'cached native Chakra/Oxanium and plaintext fallback, not per-frame GUIStyle allocation',
);
need(
  gui.includes('richText = false') === false && panel.includes('richText = false'),
  'plaintext rendered only through cached richText-false styles',
);
need(app.indexOf('socialPanel.Capture(game,') < app.indexOf('game.Step('), 'host captures social before flight step');
console.log('social8 installed text/font/Enter/U/viewport/neutralization checks=' + checks);
