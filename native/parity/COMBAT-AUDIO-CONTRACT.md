# Native received weapon audio — bounded contract

This is **partial audio implementation**, not faithful full-game sound acceptance.
Node remains authoritative for firing, cooldowns, hits, damage, skills, progression
and saves. No wire field, protocol version, targeting ID or gameplay permission
was added. Default1.2 Hub/services and optional1.3 remain unchanged; the existing
combat/skills opt-in attaches the audio component.

## Receive and lifetime

`CombatPresentation.Accept` increments `AcceptedSoundEvents` only when it stores
at least one valid bolt in a received salvo, stores a beam, or replaces an existing
same-slot beam. Invalid rows and full-pool drops are silent. The synchronous
`Game.CombatSoundAccepted` notification occurs **after** this existing validator
on the main-thread Pump; consumers must not retain/mutate its event array.
One admitted multi-pellet salvo is one sound, not one sound per pellet.

NativeApp rechecks current connected generation, playing/ready world, negotiated
combat support, actor existence and own life. Own accepted shots are nonpositional.
Remote bolts use their validated wire muzzle, not the ship's receipt-time pose.
Remote beams use a preceding **actual WorldView-drawn Transform**, guarded by game,
generation, world epoch, MID, local/remote spawn, actor identity, latest known
alive/Hidden/typed flags, time and finite motion. No prior known draw means silence;
no origin or legacy Pose fallback. New incoming motion can invalidate that draw,
but does not move its audible position. Floating origin is shared with the preceding
camera/Draw. Removed actor bookkeeping is released.

World loading, match acceptance, reconnect, death, sign-out, failure and teardown
stop voices; the receive subscription detaches on sign-out/failure/teardown.
After-Pump tether-owner capture, per-command replay, server render clock and
rounded shot timestamp serialization retain their existing order and semantics.

## Source sound parameters versus waveform fidelity

Original reviewed `public/_partB.js` SFX/voice/noise/env/sfx/wsfx provide laser,
kinetic, rocket, mag and unhooked overheat parameters. The default oracle executes
the original source, checks its SHA and verifies the committed fixture; it never
regenerates fixtures unless explicitly requested with `--write`.

- Ten source-derived component records, frequency/duration/volume/filter/Q/send.
  -72 independently calculated dry sine samples across four sample rates.
  -20 finite dry renders, including all five definitions at those rates.
  -16 pooled native AudioSources, oldest-slot eviction;35ms per-key debounce,
  camera-linear700m attenuation and <=.02 culling. Pool cursor stays bounded.
- Clips synthesized/precomputed on the main thread per audio configuration;
  configuration notifications only flag a main-thread rebuild. Receive playback
  does not synthesize PCM. No JSON/Unity API/locks/allocations in the PCM meter.
- Existing master(.8 fallback), SFX(1 fallback) and background-focus BUS controls;
  music and engine retain their independent sources and policy.

**Not bit-identical:** deterministic noise and bounded native filters/oscillators
are dry approximations. Source reverb-send parameters are recorded but convolution
reverb/compression are **not applied**. Browser owns optimistic own-shot timing;
native currently waits for a server-confirmed event. Bounded pooling differs from
browser short-lived WebAudio nodes. Device/mixer timing, speaker output and the
complete mix are unaccepted. Do not label matching source parameters as WebAudio
PCM parity. Overheat is defined/tested but not hooked to gameplay.

## Reproducible installed-source checks

From the repository root (Node24, pinned dependencies, .NET8):

```sh
node tests/CombatAudioChecks/tools/combat-audio-source-oracle.cjs
dotnet run --project tests/CombatAudioChecks/CombatAudioEventChecks.csproj
dotnet run --project tests/CombatAudioChecks/CombatAudioSoundChecks.csproj
```

Tests compile actual installed Core, no source overlay. Actual Session.Incoming
and Game.Pump checks use explicit **offline** connection/ready/playing scaffolding;
they are not socket/auth/player acceptance. They cover own/remote salvo/beam
replacement,12 rejection cases, both capacity drops, replacement at capacity,
reset and stale generation. Real Editor actor-dispatch checks additionally exercise
actual preceding Transform position, before-draw/own/receipt-motion/nonfinite/
unknown-V/unknown-flags/respawn/id-reuse/hiding/death guards. The normal full build
runs these with existing geometry, resource, input, layer and cockpit assertions.

## Actual callback acceptance, not Play() evidence

The development-only `CombatVoicePcmTap` is attached to **each combat-only source
child**, never the music/engine/master mix. `OnAudioFilterRead` reads real Unity
callback data without changing it and publishes atomic counts. Explicit own receive
identity arms it immediately before `AudioSource.Play`; a start count alone cannot
pass. Only pristine first-use sources count, avoiding reused/evicted clip tagging.
This is conservative attribution, not timestamp-precise device/speaker proof.

Run only with a fresh disposable combat fixture, isolated preferences/display/audio
and a **fresh capture directory**:

```sh
node native/tools/local-server.cjs 18092 --combat-fixture
# Separately, record START_UNIX_EPOCH_SECONDS before launch:
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-combat-audio-new \
  native/Unity/Builds/Linux/QUB3-Native --native-server http://127.0.0.1:18092 \
  --native-combat-smoke --native-combat-audio-acceptance --profile-native \
  -screen-width 1280 -screen-height 720 -screen-fullscreen 0
python3 native/tools/verify-combat-audio-receipts.py \
  /tmp/qub3-combat-audio-new START_UNIX_EPOCH_SECONDS
```

Require process exit0 **and** both fresh receipts. Existing combat smoke alone
owns ordinary Hub→Drift flight, virtual fire/input, received own laser/kinetic,
ACK, reconnect and Quit. The passive observer cannot drive/mute/play/reconnect/quit
or change its exit status. Missing/failed PCM receipt means failure even at exit0.
Each accepted own sound requires at least one real callback block,64 frames,
16 nonzero frames, mean absolute >1e-7 and zero nonfinite frames on pristine sources.
The observer writes with CreateNew before the smoke finishes.

Development receipts now also include **non-gating diagnostics**, sampled on the
main thread: per-kind own attempts, successful Play starts and per-kind early
returns (clip not ready, BUS mute, debounce, distance) as Drift-entry deltas;
configuration/reconnect resets; and separately labeled reused-source tag
readings. A zero attempt with positive own received events shows an upstream
return, but does **not** identify which NativeApp ingress guard returned.
Aggregate early-return counts can include remote events. Reused readings cannot
be used as attributed callback PCM; pristine gating and all thresholds remain
unchanged. Existing positive and extracted refusal receipts predate these fields:
no newly instrumented player has run, so neither refusal cause nor fix is proven.

Callback placement relative to source.volume, BUS, mixer/listener/device gain is
**not established**. Zero-volume sources can still have nonzero pre-gain callbacks.
No audible-mute/post-gain/speaker/browser-PCM assertion is made. A null sink without
real callback blocks fails. Real results and failures belong in the checkpoint
report, not inferred from offline compile or generated DSP buffers.

## Received impact/death increment (source-only, not player accepted)

`CombatImpactSound` publishes a separate **typed** `Game.CombatImpactAccepted`
only after ready/playing/current 1.4+ receive. Original `public/_partB.js`
`onEvent('b')` plays `pop` at the server's finite wire impact position;
`onEvent('k')` calls `killLocal`, which plays `boom` for an already-known live
non-swallowed victim, and also nonpositional `kill` only for a known own killer.
This native increment requires an exact victim actor/generation/world/MID,
known nonnegative spawn and latest typed alive, non-Hidden flags, full finite
position and velocity, typed slot, and rejects duplicate deaths until a typed
later spawn or new actor registration. Removal releases that actor's dedupe row,
keeping bookkeeping limited to the live actor set. It suppresses remote death without that
provenance; it withholds own death boom because the existing post-Pump death
lifecycle intentionally stops voices, and withholds swallowed whale boom. A
server snapshot received before `k` can clear alive; native then withholds sound
rather than infer a previous life. `b` is an authoritative position-only event;
it has no actor scope to invent. Other effects (`gx`, rockets/hit collisions,
player damage snapshot, turrets, abilities) remain uninstalled.

Existing 0–4 sound IDs/first-use callback gate remain unchanged; source `pop`,
`boom`, `kill` are appended as IDs 5–7, generated on the main thread into the
existing 16-voice pool. The four original random boom stutter offsets use a
fixed midpoint in native dry synthesis; original runtime RNG is untouched. The
source-executed original event/sound oracle and installed-Core negatives are in
[impact checks](../../tests/CombatImpactChecks/README.md). No real Unity callback,
post-gain, speaker, full WebAudio filter/reverb/compressor or visual/death-player
acceptance is inferred. The previously refused PCM gate remains refused.

## Still open

Own predicted shot timing, overheat hooks; rocket/mag actual socket/audio acceptance;
remote spatial audio/contention/soak; convolution/compressor/full mix; all turret,
impact/explosion/death/damage/hit/kill, skill/lock/missile/UI, mining/fishing/rope,
whale/ambience sounds. Physical speakers, multiple audio devices/backends, physical
GPU/input timing, Windows module and console access/certification remain separate.
