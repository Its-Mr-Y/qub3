'use strict';
const fs = require('node:fs'),
  path = require('node:path'),
  assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../..');
const app = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs'), 'utf8');
const world = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/WorldView.cs'), 'utf8');
const input = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeFlightInput.cs'), 'utf8');
const settings = fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/Runtime/NativeSettingsPanel.cs'), 'utf8');
const requirements = [
  [
    'mapped key & pad',
    /flightInput.Pressed\("freecam", k, mouse\)[\s\S]*flightInput.PadPressed\("freecam", pad\)/.test(app),
  ],
  [
    'public match/alive/ready/tutorial gate',
    /FreecamAdmission => FlightControlsReady && game.LocalAlive && !game.Fatal[\s\S]*game.Sector != "tut"/.test(app),
  ],
  ['scope revalidation', /freecam.SameScope\(game.Generation,[\s\S]*game.Predictor.Spawn, game.Sector/.test(app)],
  [
    'flight HUD and dock services excluded',
    /\|\| freecam.Active \/\/ original #hud.freecam/.test(app) &&
      /StationInputBlocked =>[\s\S]*\|\| freecam.Active/.test(app),
  ],
  ['social exclusive', /!freecam.Active && nativeSocialRequested && socialPanel.Capture/.test(app)],
  [
    'held scoreboard retired on camera entry',
    /freecam.Start\(true,[\s\S]*socialPanel\?\.Retire\(\); \/\/ held board must not persist/.test(app),
  ],
  [
    'source physical Start exit on pad only',
    /flightInput\.PhysicalStartPressed\(pad\)/.test(app) &&
      /releaseGate\.PadAllowed\(9, pad\.startButton\.isPressed\)/.test(input),
  ],
  [
    'toggle resumes and menu exits',
    /if \(toggle\) \/\/ toggleFreecam -> takeStick\(false\)[\s\S]*freecam.Stop\(\); menu = false;/.test(app) &&
      /freecam.Stop\(\); menu = true; menuFocusRequested = true;/.test(app),
  ],
  ['menu/open-edge ownership', /if \(freecamFrameOwned\) menuAtFrameStart = true/.test(app)],
  ['flight stopped', /&& !freecam.Active\s*&& !freecamFrameOwned\s*&& !tutorialInputOwned;/.test(app)],
  [
    'target frame stopped',
    /TargetFrameClock.TrySeconds/.test(app) &&
      /nativeTargetingRequested && game.CombatFireSupported && enabled/.test(app),
  ],
  ['no weapon fires', /enabled && game.CombatFireSupported/.test(app)],
  [
    'neutral before last command and game step',
    /if \(freecam.Active \|\| freecamFrameOwned\)\s*cmd = SourceFreecam.Neutral\(engineOff, gearDown\);[^\n]*\n\s*LastCommand = cmd;[\s\S]*game.Step\(cmd\)/.test(
      app,
    ),
  ],
  ['world-double rebase', /FlightCamera.transform.position = Relative\(Freecam.Position\)/.test(world)],
  [
    'camera override after chase',
    /FlightCamera.transform.rotation = cameraRotation;[\s\S]*FlightCamera.transform.rotation = Rotation\(Freecam.Rotation\)/.test(
      world,
    ),
  ],
  [
    'camera FOV and cockpit',
    /FlightCamera.fieldOfView = BaseFov;[\s\S]*cockpitView.Draw\(game\.LocalAlive && Cockpit && \(Freecam == null \|\| !Freecam.Active\)/.test(
      world,
    ),
  ],
  ['settings full26', /22, 23, 24, 25 \}/.test(settings)],
  [
    'camera sticks use individual retained-control release',
    /flightInput\.FreecamSticks\(pad, out var left, out var right\)/.test(app) &&
      /releaseGate\.StickAllowed\(0, l\.x\)/.test(input) &&
      /releaseGate\.StickAllowed\(3, r\.y\)/.test(input),
  ],
  [
    'pending pad release preserved',
    /public void Reset\(\)[\s\S]*\/\/ Poll retires padAwaitRelease only/.test(input) &&
      !/public void Reset\(\)\s*\{[^}]*padAwaitRelease\s*=\s*false/.test(input),
  ],
];
for (const [name, pass] of requirements) {
  assert(pass, name);
  console.log('PASS ' + name);
}
for (const [name, text, from, to] of [
  ['neutral override removed', app, 'cmd = SourceFreecam.Neutral(engineOff, gearDown);', 'cmd = cmd;'],
  [
    'camera override removed',
    world,
    'FlightCamera.transform.position = Relative(Freecam.Position);',
    'FlightCamera.transform.position = local;',
  ],
  ['freecam binding removed', settings, '22, 23, 24, 25', '22, 24, 25'],
  [
    'ungated raw camera pad',
    app,
    'flightInput.FreecamSticks(pad, out var left, out var right);',
    'var left = pad.leftStick.ReadUnprocessedValue(); var right = pad.rightStick.ReadUnprocessedValue();',
  ],
  [
    'board persists after camera entry',
    app,
    'socialPanel?.Retire(); // held board must not persist under the exclusive camera',
    '/* board not cleared */',
  ],
  [
    'ungated physical Start',
    app,
    'flightInput.PhysicalStartPressed(pad)',
    '(pad?.startButton.wasPressedThisFrame ?? false)',
  ],
]) {
  const altered = text.replaceAll(from, to);
  assert.notEqual(text, altered, name + ' seam absent');
  const check = requirements.find(
    ([n]) =>
      n ===
      (name === 'neutral override removed'
        ? 'neutral before last command and game step'
        : name === 'camera override removed'
          ? 'world-double rebase'
          : name === 'board persists after camera entry'
            ? 'held scoreboard retired on camera entry'
            : name === 'ungated raw camera pad'
              ? 'camera sticks use individual retained-control release'
              : name === 'ungated physical Start'
                ? 'source physical Start exit on pad only'
                : 'settings full26'),
  )[0];
  const re =
    check === 'neutral before last command and game step'
      ? /cmd = SourceFreecam.Neutral\(engineOff, gearDown\);[^\n]*\n\s*LastCommand = cmd;[\s\S]*game.Step\(cmd\)/
      : check === 'world-double rebase'
        ? /FlightCamera.transform.position = Relative\(Freecam.Position\)/
        : check === 'held scoreboard retired on camera entry'
          ? /socialPanel\?\.Retire\(\); \/\/ held board must not persist/
          : check === 'camera sticks use individual retained-control release'
            ? /flightInput\.FreecamSticks\(pad, out var left, out var right\)/
            : check === 'source physical Start exit on pad only'
              ? /flightInput\.PhysicalStartPressed\(pad\)/
              : /22, 23, 24, 25 \}/;
  assert(!re.test(altered), 'host wrong variant escaped: ' + name);
  console.log('REJECT ' + name);
}
