'use strict';
// Focused source22 host guards. No Unity, server, network, golden refresh or global QA.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const root = path.resolve(__dirname, '../../..');
const base = 'aeba46eb0a4cea76afc2b962ea98fc00d4760556';
const get = p => fs.readFileSync(path.join(root, p), 'utf8');
const G = 'native/Unity/Assets/QUB3/Core/Game.cs';
const V = 'native/Unity/Assets/QUB3/Runtime/WorldView.cs';
const game = get(G),
  world = get(V);
let checks = 0;
const yes = (v, name) => {
  checks++;
  assert(v, name);
};
const block = (src, a, b) => {
  const start = src.indexOf(a),
    end = src.indexOf(b, start + a.length);
  assert(start >= 0 && end > start);
  return src.slice(start, end);
};
// Source21 is an explicitly reviewed composition, not an exemption for arbitrary UI changes.
// Only its exact StationUI and four-preview camera mask differ from the author's source20 base.
const stationComposition = 'eeb0fb06b812aa965b84cb96cbc425f416f40002';
const pinned = p => {
  const approved = p === V || p === 'native/Unity/Assets/QUB3/Runtime/StationUI.cs' ? stationComposition : base;
  // NativeApp is the reviewed26-29 composition plus the tested first-scope fix;
  // final31da fishing retirement and all three post-Pump syncs are retained.
  const exact =
    p === 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs' ? '675e5fe7ddcabaa3c8eebbfd66634a4a5a56e4fe' : approved;
  // Settings model has a later reviewed independent preference/quality composition.
  const current =
    p === 'native/Unity/Assets/QUB3/Runtime/NativeSettings.cs' ? 'f498e3e11abdd8c1a8ce70312b9bea25c6ec4026' : exact;
  return execFileSync('git', ['show', current + ':' + p], { cwd: root, encoding: 'utf8' });
};
for (const p of [
  'server.js',
  'native-protocol.cjs',
  'shared.js',
  'public/_partA.js',
  'public/_partB.js',
  'native/Unity/Assets/QUB3/Core/Station.cs',
  'native/Unity/Assets/QUB3/Core/Session.cs',
  'native/Unity/Assets/QUB3/Runtime/NativeApp.cs',
  'native/Unity/Assets/QUB3/Runtime/StationUI.cs',
  'native/Unity/Assets/QUB3/Runtime/NativeHUD.cs',
  'native/Unity/Assets/QUB3/Runtime/NativeSettings.cs',
  'native/Unity/Assets/QUB3/Editor/Build.cs',
])
  yes(get(p) === pinned(p), 'unchanged protected path ' + p);
yes(
  game.includes('presentationAckActor') &&
    game.includes('IsAdmittedOwnActor(presentationAckActor)') &&
    game.includes('ReferenceEquals(presentationAckWorld, World)') &&
    game.includes('presentationAckSpawn == Predictor.Spawn') &&
    game.includes('presentationAckGeneration == Generation') &&
    game.includes('presentationAckEpoch == WorldEpoch') &&
    game.includes('presentationAckMid == MatchMid'),
  'private own actor/world/generation/epoch/MID/spawn ACK witness',
);
const capture = block(
  game,
  '        void AcceptPresentationSnapshot(JObject message)',
  '        static bool PresentationPoint',
);
yes(
  capture.includes('!WorldPresentationCurrent || !HapticEventScoped(message)') && capture.includes('Accept') === true,
  'snapshot strict scope required',
);
yes(
  capture.includes('MotionVector(ownRow, 1)') &&
    capture.includes('MotionVector(ownRow, 8)') &&
    capture.includes('PresentationPoint(p.Value)') &&
    capture.includes('PresentationPoint(v.Value)') &&
    !capture.includes('Predictor.State.Position'),
  'own smoke is exact finite snapshot, not prediction',
);
yes(!game.includes('SpawnShimmer.CaptureSpawn('), 'no raw unscoped e.sp duration certification');
yes(
  game.includes(
    'm["mid"]?.Type == JTokenType.Integer\n                                && WireInteger(m["mid"]) == MatchMid',
  ),
  'full add duration requires explicit current MID',
);
yes(world.includes('pose.ScopeSpawn') === false || !world.includes('pose.ScopeSpawn ='), 'never mint sample spawn');
yes(
  world.includes('if (isLocal) game.OwnStatusTimers(out siege, out repair, out bulwark);') &&
    world.includes('double? siege = null, repair = null, bulwark = null;'),
  'no remote skill timer fabrication',
);
yes(
  world.includes('game.TryOwnStatusPose(out V3 ownSnapshotP, out V3 ownSnapshotV)') &&
    world.includes('smoke = latest.P; sourceVelocity = latest.Velocity;'),
  'source-ranked own and latest remote smoke poses',
);
yes(
  world.includes('!info.Hidden') && world.includes('!sourceCloaked') && world.includes('fxVisible'),
  'hidden/cloaked/dead suppression',
);
yes(
  world.includes('utilityView?.Dispose(); utilityView = null;') &&
    world.includes('spawnShimmer?.Dispose(); spawnShimmer = null;') &&
    world.includes('statusParticles?.Dispose(); statusParticles = null;'),
  'all three owned pools disposed',
);
const late = block(world, '        void LateUpdate()', '        // SOURCE41-OWN-SKILL-HOST-BEGIN');
yes(
  late.includes('game == null || !game.WorldPresentationCurrent') &&
    late.includes('utilityView?.Clear(); spawnShimmer?.Clear(); statusParticles?.Clear();'),
  'no after-left ghost',
);
yes(
  block(world, 'FlightCamera.cullingMask', 'camera.AddComponent<AudioListener>') ===
    block(pinned(V), 'FlightCamera.cullingMask', 'camera.AddComponent<AudioListener>'),
  'source22 preserves reviewed source21 four-preview culling mask',
);
yes(
  get('native/Unity/Assets/QUB3/Runtime/NativeStatusParticles.cs').includes(
    'Resources.Load<Shader>("Shaders/FishingBasic")',
  ) &&
    get('native/Unity/Assets/Resources/Shaders/FishingBasic.shader').includes('"RenderType"="Opaque"') &&
    get('native/Unity/Assets/QUB3/Editor/Build.cs').includes('"QUB3/FishingBasic"'),
  'retained opaque unlit source-color shader, no optional Build broad edits',
);
for (const pair of [
  ['        public JArray AcceptedTesterLiveries', '        public readonly NativeTutorialLesson Tutorial'],
  ['        void BindAcceptedOwnSpawn', '        // Read-only private-scope'],
]) {
  let now = block(game, pair[0], pair[1]),
    old = block(pinned(G), pair[0], pair[1]);
  if (pair[0].includes('BindAcceptedOwnSpawn'))
    now = now.replace('            if (actor.ScopeSpawn != spawn) ForgetActorPresentation(actor);\n', '');
  yes(now === old, 'preserve accountlivery/own-spawn guards ' + pair[0]);
}
yes(
  game.includes('DeathBurstAccepted?.Invoke(defeated, deathVisualPose);') &&
    game.includes('Haptics.Kill(') &&
    world.includes('drawn.Geometry = actor.GeometryKey; drawn.Color = teamColor;'),
  'prior drawn death callback/haptics retained',
);
console.log('PASS source22 ' + checks + ' focused host/unchanged guards; no runtime/pixel/hardware acceptance');
