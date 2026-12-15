#!/usr/bin/env node
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const repoRoot = path.resolve(__dirname, '../../..');
const runtimeDir = path.join(repoRoot, 'native/Unity/Assets/QUB3/Runtime');
const source = fs.readFileSync(path.join(runtimeDir, 'NativeApp.cs'), 'utf8');
const flightDeck = fs.readFileSync(path.join(runtimeDir, 'NativeApp.FlightDeck.cs'), 'utf8');
const authSource = fs.readFileSync(path.join(runtimeDir, 'NativeApp.Authentication.cs'), 'utf8');
const begin = source.indexOf(
  '            // The feedback form owns every keyboard/pad/fire/freecam/menu edge after Pump.',
);
const end = source.indexOf('            // Social capture precedes menu/flight dispatch;', begin);
if (begin < 0 || end <= begin) throw Error('Installed NativeApp feedback input gate not found');
let body = source.slice(begin, end);
if (process.argv[3] === '--leaky') {
  const guard = 'return; // closing pad/escape edge is also neutral; no action falls through.';
  if (!body.includes(guard)) throw Error('Cannot mutate return in extracted host gate');
  body = body.replace(guard, '; // deliberately leaky negative control');
} else if (process.argv[3] && process.argv[3] !== '--no-feedback-row') throw Error('Unknown extraction mode');
const before = source.slice(0, begin);
const after = source.slice(end);
for (const marker of [
  'game.Pump(remoteFrameSeconds)',
  'riskPanel.HandleInput(SmokeMode)',
  'flightInput.ObserveActionFrame(pad, Time.frameCount)',
])
  if (!before.includes(marker)) throw Error('Feedback input gate precedes ' + marker);
for (const marker of [
  'socialPanel.Capture(game',
  'HandleFreecam(k, pad',
  'flightInput.Poll(',
  'game.SkillEdges.Observe(',
  'game.Step(',
])
  if (!after.includes(marker)) throw Error('Feedback input gate follows ' + marker);
if (
  !source.includes(
    'if (feedback.Draft.Open)\n            {\n                RetireMenuFleet();\n                // Never draw an underlying menu action beneath a text-entry form.',
  )
)
  throw Error('Feedback form does not own the IMGUI menu branch');
if (
  !source.includes(
    'feedback.Draw(session, !game.Fatal && !hostFailed && !busy,\n                    () => session, NeutralizeFeedbackInput);',
  ) ||
  !source.includes('feedback.Show();\n            NeutralizeFeedbackInput();')
)
  throw Error('Mouse/pad menu entry does not neutralize immediately');
const output = process.argv[2];
if (!output || !path.isAbsolute(output)) throw Error('Usage: extract-host.cjs ABSOLUTE_OUTPUT');
const resolvedOutput = path.resolve(output);
// Generate ONLY outside the source checkout, never in a combined checkout.
if (resolvedOutput === repoRoot || resolvedOutput.startsWith(repoRoot + path.sep))
  throw Error('Generated output must live outside the source checkout');
const journeyBegin = source.indexOf('            if (firstOuting != null && firstOuting.WorkshopAction(game))');
const journeyEnd = source.indexOf('            GUILayout.EndVertical();', journeyBegin);
if (journeyBegin < 0 || journeyEnd <= journeyBegin) throw Error('Installed journey menu row not found');
const journeyRow = source.slice(journeyBegin, journeyEnd);
const feedbackRowMarker =
  '            if (!game.Fatal && !hostFailed && session != null && session.Connected)\n                MenuRowButton("feedback", "Feedback", NativeMenuSkin.Link, !busy, OpenFeedback);';
if (!flightDeck.includes(feedbackRowMarker)) throw Error('Installed FlightDeck feedback menu row not found');
let feedbackRow = feedbackRowMarker;
if (process.argv[3] === '--no-feedback-row') {
  feedbackRow = '            // deliberately omitted feedback row';
}
const menuBegin = source.indexOf('                // Live moveFocus(dy || dx): sideways steps the same list.');
const menuEnd = source.indexOf('            }\n            if (!freecam.Active', menuBegin);
if (menuBegin < 0 || menuEnd <= menuBegin) throw Error('Installed FlightDeck menu dispatch not found');
const menuBody = source.slice(menuBegin, menuEnd);
const signout = authSource.slice(
  authSource.indexOf('        async void SignOut()'),
  authSource.indexOf('        void Update()') >= 0 ? authSource.indexOf('        void Update()') : authSource.length,
);
if (
  !signout.includes('feedback.Forget(); // browser logout replaces the page: never carry draft into another account') ||
  signout.indexOf('feedback.Forget()') > signout.indexOf('await session.SignOut()')
)
  throw Error('Sign-out does not forget prior-account draft before awaiting HTTP');
const ui = fs.readFileSync(path.join(runtimeDir, 'NativeFeedbackUI.cs'), 'utf8');
if (!ui.includes('Draft.Submit(captured == null ? null : captured.Feedback.Send, valid)'))
  throw Error('Feedback form bypasses session-bound HTTP receipt validation');
fs.writeFileSync(
  output,
  'public partial class FeedbackProbe\n{\n    partial void ExtractedFeedbackGate()\n    {\n' +
    body +
    '        ObserveFallthrough();\n    }\n}\n' +
    'public partial class MenuProbe\n{\n    partial void ExtractedMenuRows()\n    {\n' +
    journeyRow +
    '\n' +
    feedbackRow +
    '\n    }\n    partial void ExtractedMenuDispatch()\n    {\n' +
    menuBody +
    '    }\n}\n',
);
console.log('Extracted actual NativeApp input gate into ' + output);
