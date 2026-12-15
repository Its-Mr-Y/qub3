'use strict';
// SOURCE-ONLY ordering/owner contract; no Editor, player, GPU, device or socket.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.resolve(__dirname, '../../..');
const read = rel => fs.readFileSync(path.join(root, 'native/Unity/Assets/QUB3/', rel), 'utf8');
const game = read('Core/Game.cs'),
  view = read('Runtime/WorldView.cs'),
  app = read('Runtime/NativeApp.cs');
const camera = read('Runtime/NativeDeathSpectatorCamera.cs');
let count = 0;
function check(yes, why) {
  assert.ok(yes, why);
  count++;
}
const index = (text, what) => {
  let x = text.indexOf(what);
  check(x >= 0, 'missing ' + what);
  return x;
};
const slice = (text, start, end) => text.slice(index(text, start), index(text, end));
const draw = slice(view, 'public void Draw(Game game, V3 visualPosition, double now)', 'void LateUpdate()');
check(
  draw.indexOf('FlightCamera.transform.position = Relative(Freecam.Position);') <
    draw.indexOf('DeathSpectator.Sample(game, now'),
  'freecam camera priority',
);
for (const cameraUser of ['beaconView?.Tick(', 'turretView?.Tick(', 'shipShield?.Draw(', 'shipFx?.Draw('])
  check(
    draw.indexOf('DeathSpectator.Draw(this, frame, false);') < draw.indexOf(cameraUser),
    'current death camera precedes ' + cameraUser,
  );
check(
  draw.indexOf('DeathSpectator.Draw(this, frame, false);') < draw.indexOf('cockpitView.Draw(game.LocalAlive'),
  'death pose before cockpit',
);
check(
  draw.indexOf('DeathSpectator.Draw(this, frame, false);') < draw.indexOf('combatView?.Draw('),
  'death pose before combat camera FX',
);
check(
  draw.indexOf('DeathSpectator.Draw(this, frame, false);') < draw.indexOf('deathParticles?.Draw(this, FlightCamera'),
  'death pose before death FX projection',
);
check(
  draw.includes('DeathSpectator.Retire(); /* Optional camera cannot invalidate the world. */'),
  'optional death renderer does not fault world draw',
);
const update = slice(app, 'void Update()', 'bool FreecamAdmission =>');
check(
  update.indexOf('game.Pump(remoteFrameSeconds);') < update.indexOf('RetireDeathAfterPump();') &&
    update.indexOf('RetireDeathAfterPump();') < update.indexOf('hapticOutput?.Frame(game,'),
  'same receive-frame death retirement before haptics',
);
check(
  update.indexOf('RetireDeathAfterPump();') < update.indexOf('view.Draw(game, visual, remoteFrameSeconds);'),
  'death scope bound before dependent camera draw',
);
check(
  update.includes('bool spectatorAtFrameStart = game != null && game.Death.Show && deathSpectator.Active;') &&
    update.indexOf('bool spectatorAtFrameStart') < update.indexOf('game.Pump(remoteFrameSeconds);'),
  'opening death press cannot click through accepted Pump',
);
check(
  update.indexOf('if (feedback.Draft.Open)') < update.indexOf('bool spectatorOwner') &&
    update.indexOf('socialPanel.Capture(') < update.indexOf('bool spectatorOwner') &&
    update.indexOf('HandleFreecam(k, pad,') < update.indexOf('bool spectatorOwner'),
  'feedback, social, freecam take input before spectator',
);
const owner = slice(update, 'bool spectatorOwner =', 'if (!spectatorOwner)');
for (const flag of [
  '!menuAtFrameStart',
  '!menuOpenedThisFrame',
  '!SettingsOpen',
  '!riskInput',
  '!hackModal',
  '!freecam.Active',
  '!freecamFrameOwned',
  '!tutorialInputOwned',
  '!flightInput.Held("board",',
  '!flightInput.PadHeld("board",',
  'GUIUtility.hotControl == 0',
  'GUIUtility.keyboardControl == 0',
  '!feedback.Draft.Open',
  '!accountNeedsNaming',
])
  check(owner.includes(flag), 'spectator owner must exclude ' + flag);
check(!owner.includes('FlightControlsReady'), 'dead switch MUST NOT require alive-only flight admission');
check(
  update.includes('else if (!spectatorHeld) spectatorPhysicalReleased = true;') &&
    update.includes('if (spectatorPhysicalReleased &&') &&
    update.includes('spectatorPhysicalReleased = false; // next switch needs a fresh physical release'),
  'release/repress latch prevents held/click-through',
);
check(
  app.includes('bool deathCard = game.Death.Show') && app.includes('&& !deathCard;'),
  'mouse cannot press death overlay menu button',
);
check(
  update.includes('menuAtFrameStart = true; // no flight/pov/skill edge in this same frame') &&
    update.includes('&& !game.Death.Show\n                && (\n                    (flightInput.Pressed("pov",'),
  'spectator edge cannot toggle cockpit or flight preference',
);
check(
  app.includes('spectatorSceneSeconds += dt;') &&
    (app.match(/spectatorSceneSeconds \+= dt;/g) || []).length === 1 &&
    !app.slice(app.indexOf('void OnGUI()')).includes('spectatorSceneSeconds +='),
  'bounded source scene clock advances once in Update, never OnGUI',
);
check(
  game.indexOf('PublishOwnDeath(new SpectatorDeathFact') > game.indexOf('Death.Snapshot(id2, LocalAlive,') &&
    game.indexOf('PublishOwnDeath(new SpectatorDeathFact') < game.indexOf('Haptics.Snapshot('),
  'typed fallback only after actual snapshot and before haptic read',
);
check(
  game.includes('if (acceptedKill && ownDeathAcceptedScope && ownKillPosition.HasValue') &&
    game.includes('try { OwnDeathSpectatorAccepted?.Invoke(fact); }'),
  'accepted typed own kill only and optional listener failure isolated',
);
check(
  game.includes('TypedHudHealth(frame["mid"]) == MatchMid') &&
    game.includes('MotionVector(e, 3)') &&
    game.includes('MotionVector(row, 1)'),
  'MID and death position come from exact typed wire fields',
);
check(
  camera.includes('ReferenceEquals(ownActor, admitted) && admitted.AdmissionOrder == ownOrder') &&
    camera.includes('ship.AdmissionOrder <= 0') &&
    camera.includes('game.TryRemotePose(pair.Key, drawSeconds,'),
  'current own identity and server-time admitted remote identity, not a callsign',
);
check(
  camera.includes('public void Clear() { Retire(); hasAliveFov = false; }') &&
    view.includes('if (hasAliveFov) camera.fieldOfView = lastAliveFov;') === false,
  'last living FOV belongs only to the optional spectator bridge',
);
console.log('PASS source35 SOURCE-ONLY camera ordering, optional failure, bounded clock and input ownership: ' + count);
