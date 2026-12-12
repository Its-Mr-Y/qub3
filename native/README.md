# QUB3 native Unity preview — development only

**Status: a real Linux Unity development player builds and passes disposable-server Hub sign-in → original voxel rendering → keyboard/gamepad-event flight → docking → native station service transactions → takeoff → same-pilot reconnect. Full game parity is NOT complete. Windows player build support is not installed.** See [current visual/player evidence](evidence/faithful-linux/REPORT.md), [feature checklist](parity/FEATURE-CHECKLIST.md) and [profiling](PROFILING.md). Earlier Windows C# checker results are not Windows game-build evidence.

## Current source versus runnable checkpoint

The active development branch is `dev/native-parity-wave2-20261212` ([draft PR45](https://github.com/Its-Mr-Y/qub3/pull/45)); the continuation bullets below retain their historical acceptance scopes. Current source installs opt-in6 fishing,7 mining,8 social and9 competitive flows, source-derived first-outing guidance, projected actor/gate HUD cues and bounded notice/draw lifecycle corrections. Default stays1.2 and Node remains authoritative. Social/match source and disposable authenticated socket checks are **not** native player or complete arena acceptance. Salvage/races, playable tutorial, input-rebinding composition, ship surfaces and production performance work remain separate candidates until integrated and tested.

The latest preserved **runnable Linux build4** is compiled from `d877750403fb0c7af90c3038d895bd4f1b307206`, before those source8/9/guide/projected/near-draw/cache continuations. It passed actual corrected source-center death frames plus independent Node NPC/countdown/automatic Hub/ACK, combat/local selection/remote motion/strict callback PCM, no-rig denial/reconnect and virtual-pad checks. Fitted fishing reached accepted private Wait but the old distant-renderer-only observer refused; mining reached Haven but **refused with multi-second frames and no ore receipt**. These failures are not waived or marked complete. The separately copied197-file runtime passed actual640×360 pad/reconnect, not physical hardware acceptance. [Current bounded source/player checkpoint](parity/WAVE2-CHECKPOINT.md) records the distinction and local artifact locations.

- Engine: Unity 6 LTS, project pinned to `6000.0.62f1`, built-in renderer, new Input System. There is no repository evidence to replace Unity with another engine. License/console terms require owner review.
- Source baseline: reviewed GitHub main `2b67c77bc6be24b82cf0e39433f7974e25cbb277`, fetched December 11 through the workstation's configured Windows Git credentials. Existing dirty development work and launcher were not changed.
- Previous visual checkpoint: `dev/native-faithful-visuals-20261211`, based on `dev/native-unity-slice-20261211`, [draft PR #28](https://github.com/Its-Mr-Y/qub3/pull/28), stacked on [preview PR #27](https://github.com/Its-Mr-Y/qub3/pull/27) (do not merge; CI could not start due to account billing/spending restriction). Separate worktree `C:/Users/defyd/.codex/worktrees/qub3-native-unity/qub3`. Git worktree metadata was created under WSL; use WSL Git for this worktree.
- Previous docking checkpoint: `dev/native-hub-docking-20261211`, [stacked draft PR #29](https://github.com/Its-Mr-Y/qub3/pull/29) on the visual checkpoint. Protocol 1.1 adds native gear/docking/takeoff without enabling unported station transactions. See [docking evidence](evidence/hub-docking/REPORT.md).
- Current continuation: `dev/native-station-services-20261212`, code `9ac3bf9`, [stacked draft PR30](https://github.com/Its-Mr-Y/qub3/pull/30), based on docking checkpoint `8ebc867` (not merged/deployed). Additive protocol1.2 `hub-services` with exact catalog fingerprint; native Flight deck/Hangar/Workshop/Vault/Exchange/Journey screens and server transactions. [Station evidence](evidence/station-services/REPORT.md) and [source contract](parity/STATION-CONTRACT.md). No full UI/art/feature-parity claim.
- Active cockpit continuation: `dev/native-cockpit-hud-20261212`, stacked on the station checkpoint. Original closed cockpit/console and five native projected readout textures, source-informed flight HUD, native signup/help/password-change, all36 voxel species+9 junk and real Journey collection preview. [Bounded source contract and tests](parity/COCKPIT-COLLECTION-CONTRACT.md); [actual build4 player/profile/package evidence](evidence/cockpit-collection/REPORT.md). Source `d3bde63`, [draft PR31](https://github.com/Its-Mr-Y/qub3/pull/31),300s cockpit soak and extracted195-file Linux package accepted within the report’s scope. Full game/visual parity remains incomplete; separate sector work is not accepted here.
- Typography continuation: `dev/native-typography-20261212`, stacked on27dc728b/PR31. Source `b5e1c5a`, [draft PR32](https://github.com/Its-Mr-Y/qub3/pull/32), tested five-minute native cockpit soak and extracted197-file Linux development package. Five pinned original OFL font faces, native form spacing and measured Journey-preview/controller scrolling; [bounded typography contract](parity/TYPOGRAPHY-CONTRACT.md). Separate sector work is still not accepted in this branch.
- Settings/audio continuation: `dev/native-settings-audio-20261212`, stacked on typography checkpoint `374aea1`. Source `82a9958`, [draft PR33](https://github.com/Its-Mr-Y/qub3/pull/33); [actual Build6 player/profile/package evidence](evidence/settings-audio/REPORT.md). Nine client-only display/camera/audio preferences, measured keyboard/controller Settings navigation, and source-derived native local-engine synthesis with real callback-PCM checks. [Bounded settings/audio contract](parity/SETTINGS-AUDIO-CONTRACT.md). Protocol remains1.2; full game, mixer, physical-device and perceptual audio parity remain incomplete.
- Sector continuation: `dev/native-sector-traversal-20261212`, source `969b967`, [draft PR34](https://github.com/Its-Mr-Y/qub3/pull/34), stacked on settings/audio checkpoint `4d5bb2c`. [Actual build6 routes/profile/package/failure evidence](evidence/sector-traversal/REPORT.md). Opt-in protocol1.3 original-world streaming, clouds, voxel gates, source collision/prediction, native risk consent and sector navigation. Default client stays1.2; enable1.3 with `--native-sectors`. [Protocol](PROTOCOL.md) documents exact authority/readiness/recovery boundaries. Actual combined Linux build6 completes ordinary Hub–Haven–Hub (179.208s, plus a separately labeled Haven-to-Hub disconnect probe) and Hub–Drift–Hub (66.381s, three same-pilot recoveries), with unchanged source inputs and clean runner exits. Black Rim acceptance remains incomplete: strict preservation trials encountered original NPC deaths; source-derived ghost ACK/finite-AI fixes do not remove combat danger. An arrival screenshot alone is not a completed recovery/roundtrip. Weapons, mining actions, fishing, skills, ranked and full visual/input parity remain incomplete.
- Flight-input continuation: `dev/native-flight-input-20261212`, based on sector evidence `54448c6`. Source-executing645-row free-flight cursor/command and23-event wheel fixtures, raw InputSystem sticks (without an extra Unity deadzone), ordered wheel delivery, source steering cursor and corrected non-overlapping HUD card order. [Bounded input contract](parity/FLIGHT-INPUT-CONTRACT.md) and [actual build/player/profile evidence](evidence/flight-input/REPORT.md). Final Build4 passes16 actual input phases including65th-event clamp controls, all seven Hub players and an original Haven roundtrip/recovery probe. The separately labeled300s cockpit soak belongs to Build3 before the final burst composer; no full controls/HUD/feature parity claim.
- Actor-fidelity continuation: `dev/native-actor-fidelity-20261212`, on input evidence `6ffe2a1`; integrates reviewed support source `b246d033` by small patches, preserving the newer input/Host/HUD. Team colors and enemy/ally cloak visibility, fractional authoritative maxima and separate original-browser damage-appearance maxima; [bounded contract](parity/ACTOR-PRESENTATION-CONTRACT.md). Combined Linux build1 and seven Hub player regressions plus the fresh Hub–Haven–Hub traversal and separately labeled reconnect probe passed here (450 Unity inputs frozen/read back unchanged). All14 actor cases/zero skips, actual WorldView dispatch and five semantic negative controls passed in the real Editor. This is bounded actor acceptance, not full visual/game parity; [report](evidence/actor-fidelity/REPORT.md).
- Combat continuation: `dev/native-combat-20261212`, based on actor evidence `f044b63`. Explicit `--native-combat` requests1.4 `combat-fire`; default1.2 and sector1.3 remain fire-free. Mouse/pad intent, browser-derived shot clock, accepted weapon telemetry, bounded pooled received laser/kinetic/rocket/mag visuals and server-countdown death overlay are implemented. Actual Linux build2 passed15 virtual InputSystem phases, ordinary Hub→Drift flight, own server laser/kinetic emissions and same-pilot reconnect, plus all seven Hub regressions (471 frozen Unity inputs unchanged). [Protocol](PROTOCOL.md) and [offline checks](../tests/CombatChecks/README.md). Target/aim assist, skills, weapon SFX, hit/death/all-weapon acceptance and full feature parity remain incomplete; the death model is not a completed real death/respawn test.
- Skill-request continuation: `dev/native-skills-20261212`, based on combat evidence `6489bcd`. Explicit `--native-skills` requests1.5; default1.2/sector1.3/fire1.4 stay unchanged. Three admitted original request bits, held/release/lifecycle safety and accepted server skill cards; [bounded contract](parity/SKILL-REQUEST-CONTRACT.md). Real Linux build3 virtual F/R/C, positive own server timers, ACK and ordinary same-pilot reconnect plus seven Hub regressions passed; [actual evidence](evidence/skill-requests/REPORT.md). This is **not** all ability flight prediction, effects, binding/cockpit styling or full skill/game parity. R means Repair Kit on1.5; use menu Reconnect. That historical package leaves fitted profile/UI unwired.
- Skill-flight continuation: `dev/native-skill-flight-20261212` adds source-ordered skill-aware native prediction/replay, accepted profile-fit ingestion, same-hull equipment timer retention, and cockpit recovered gauges. [Bounded contract](parity/SKILL-FLIGHT-CONTRACT.md), [flight tests](../tests/SkillFlightChecks/README.md) and [fit tests](../tests/FitChecks/README.md). Linux build2 passed all16 disposable hull request/timer/ACK/recovery runs; Dash/Siege/Ram/Harpoon local timers were observed before ACK. Final build3 all16 cases, seven Hub regressions, positive cockpit, normal combat/Haven and independent extracted skill/pad recovery passed; [evidence](evidence/skill-flight/REPORT.md). no full ability/effect/fit-UI parity is implied. Six old tether-owner oracle frames remain explicitly unaccepted; separate remote-flight scoped-owner checks do not supply their missing fixture metadata.
- Remote-flight continuation: `dev/native-remote-flight-20261212` integrates the final reviewed server-time position/velocity sampler, current typed life/visibility facts, identity-scoped actor rendering, and prior-frame tether-owner binding before every forward/replayed command. [Runtime contract](parity/REMOTE-MOTION-CONTRACT.md) and [source-executed actual-Core checks](../tests/RemoteMotionChecks/README.md). Actual Linux build2 passed14,537 remote transform comparisons/174 Drift frames with interpolation+extrapolation, ordinary combat/recovery, seven Hub regressions, Haven roundtrip/recovery probe and before-ACK Breacher Ram (489 Unity inputs unchanged); [bounded evidence](evidence/remote-motion/REPORT.md). The old receipt-time pose is no longer the WorldView remote path. This does not enable target/aim/lock, resolve all latency cases or accept the six old unknown-owner frames; full feature and platform gates remain open.
- Combat-audio continuation: `dev/native-combat-audio-20261212`, based on remote-flight evidence `84ee04d`. Server-admitted fire/beam notifications feed16 pooled native sources, original reviewed sound parameters, existing master/SFX/background policy and scoped preceding-drawn remote beam placement. [Bounded audio contract](parity/COMBAT-AUDIO-CONTRACT.md) and [actual installed-Core tests](../tests/CombatAudioChecks/README.md). Real Linux build1 ordinary Hub→Drift laser/kinetic/ACK/reconnect and isolated combat-source callback PCM passed, alongside the passive remote transform observer. All ten frozen-build preservation players passed; the unchanged independently extracted audio retry passed after a retained first-use PCM-attribution refusal, not robust contention acceptance; [actual package/profile/failure evidence](evidence/combat-audio/REPORT.md). Dry synthesis approximates WebAudio: no applied convolver/compressor, original own optimistic timing or full-game sound parity; callbacks are not speaker/post-gain acceptance.
- HUD-layout continuation: `dev/native-hud-layout-20261212`, based on audio evidence `5570cd4`. Small drawing-only repair separates generic notices from native cargo and sizes the supplemental sector panel to admitted content without hiding gate/arrival rows. [Bounded contract](parity/HUD-LAYOUT-CONTRACT.md) and [actual installed-source checks](../tests/HudLayoutChecks/README.md). Real Linux kinetic frame visibly shrinks the one-gate+arrival panel from210 to101px (bottom edge231), not browser pixel parity. Current cargo/notice routing/visibility, small-screen wrapping/anchors and broader HUD/effects remain incomplete. The separate strict PCM first-use observer refused the current combat run; no audio gate was relaxed or falsely passed.
- Node remains authoritative. No save/account migration, production access, main merge, deployment, Steam upload or console upload.
- Native connections are intentionally **loopback-only** in `Session.cs`; real auth uses the existing account login/logout API. Native server negotiation is disabled unless `QUB3_NATIVE=1`. Neither of these development guards should be removed as part of packaging.

## Run the disposable server

From the repository root with Node 24 and dependencies installed:

```powershell
pnpm install --frozen-lockfile
node native/tools/local-server.cjs
```

It stages source in a new OS temporary directory, clears inherited QUB3/mail/Steam configuration, binds game/admin to loopback ports **18080/18081**, initializes only synthetic data and creates:

- server `http://127.0.0.1:18080`
- user `nativefixture`
- password `fixture-native-password` (public, disposable fixture only)

Wait for `DISPOSABLE NATIVE PREVIEW` before connecting. Optional positional port selects a different game port; admin uses port + 1. Occupied ports fail rather than stopping any other process. Ctrl+C stops the helper's server and removes its own temporary files after process exit. Do not point this helper at production data or copy existing saves into it. A crash can leave its temporary directory; inspect/remove only that specific fixture directory after its processes have stopped.

## Build/run the verified Linux development slice

Unity `6000.0.62f1` is installed as `unity-editor`, with Linux build support and an active license. Import and build have actually run. The real package lock, project settings and asset metadata are checked in. Install the pinned Node dependencies first.

```bash
# Start a NEW disposable server; use another unused port if necessary.
node native/tools/local-server.cjs 18092
# In a second shell, from the repository root:
node native/tools/verify-original-art.cjs
node native/tools/export-original-audio.cjs --verify
node native/tools/verify-native-fonts.cjs
unity-editor -batchmode -nographics -quit -projectPath "$PWD/native/Unity" \
  -executeMethod Qub3.UnityClient.Editor.SoundtrackBuild.Linux -qub3Profile \
  -logFile /tmp/qub3-linux-build.log
native/Unity/Builds/Linux/QUB3-Native --native-server http://127.0.0.1:18092
```

Sign in with the synthetic fixture below; the client will never connect outside loopback. `-nographics` is for the **Editor build**, not for running the graphical player. This is a real native renderer, not an Electron/WebGL host.

For opt-in development automation (virtual keyboard, **not physical-device acceptance**):

```bash
QUB3_NATIVE_CAPTURE_DIR="$PWD/native/artifacts/linux-smoke" \
  native/Unity/Builds/Linux/QUB3-Native --native-server http://127.0.0.1:18092 \
  --native-smoke --profile-native -screen-width 1280 -screen-height 720 -screen-fullscreen 0
```

The smoke fails on errors/exceptions, insufficient actual predicted movement/speed, wrong pilot or reconnect failure. It saves screenshots and synthetic state, then exits. Its virtual device explicitly ignores application focus **only in smoke mode**; normal play retains focus-loss braking. Linux player measurements here use llvmpipe software rendering, not a physical graphics card.

### Opt-in original sector traversal

With a fresh disposable server ready, add `--native-sectors` to the normal player
command. This requests reviewed1.3 capability; default1.2 stays Hub-only. Fly
through the original voxel gates using normal commands. Black Rim displays the
server-authored cargo-loss warning and requires explicit acceptance. Client
loading remains closed until complete world and native initial meshes are ready.
Server saves, ghosts, ship motion and outcomes remain authoritative. Do not use
real saved players or live accounts with this preview.

The development-only `--native-sector-smoke --native-sector-route rim` (or `haven`,
`drift`) drives ordinary Command axes and explicit risk UI actions; it never
teleports or forces a gate spool. Run separately on disposable synthetic data.
Haven normal roundtrip is tested before a separate Haven disconnect probe;
Drift compares immediate accepted pose rather than later source braking;
Rim recovery requires the same still-alive original ship **and spawn**, not an
incorrect stationary-ghost guarantee. No loss/death/expiry acceptance is implied.

### Opt-in native fishing source integration (player acceptance pending)

The separate fishing branch adds `--native-fishing` to request original Node 1.6,
with keyboard **T** / D-pad Right tool mode, primary to cast/hook/reel, H / D-pad Down to tag/mark, and
server-authored catch/Peachskip choices. It composes current World/ship collision,
source rope/voxel creature presentation and UI; normal 1.2 remains unchanged.
[Bounded implementation contract](parity/FISHING-CLIENT-CONTRACT.md) lists
source checks and all remaining Unity Editor/build/player/visual/physical input
gates. **Do not treat a C# compile, disposable backend socket or source oracle
as a successful cast in the Unity player.** Use only isolated disposable accounts
and saves; the lead owns real-player acceptance.

### Opt-in native mining source integration (player acceptance pending)

`--native-mining` requests opt-in native protocol 1.7 on the original Node
backend and also loads the 1.6 fishing runtime. In sectors, T / unchorded
D-pad Right toggles tool mode: a known-empty tool slot (source standard laser)
or supported fitted mining laser may send primary **or secondary** tool intent;
a fitted fishing rig can send only fishing primary. The Node server alone grants ore, salvage/inventory and
voxel edits; native visuals are candidate rays, not outcomes. Server-profile
cargo and XP may be shown only when actually known. Default 1.2, opt-in 1.6
and all earlier capability masks remain distinct. See
[bounded mining contract](parity/MINING-CLIENT-CONTRACT.md). Original salvage
hacking, Unity Editor/build/player visuals, input hardware and full parity are
**not accepted** by these source and disposable-socket tests.
For a fresh original Node 1.7 known-empty-tool Haven ferrite player acceptance,
see [development-only mining smoke instructions](parity/MINING-SMOKE-ACCEPTANCE.md).
The worker supplied the fixture and observer; only the lead can run or approve player/visual results.

### Settings and engine callback acceptance (development only)

Run these flags separately against a disposable server after building. Use a fresh
capture directory and isolated `HOME`/`XDG_CONFIG_HOME` (Linux) so the automated
settings test cannot touch your ordinary preferences. Tests use virtual devices,
not a physical controller, and null-sink PCM is not speaker acceptance.

```bash
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-settings-check \
  native/Unity/Builds/Linux/QUB3-Native --native-server http://127.0.0.1:18092 \
  --native-settings-smoke --profile-native -screen-width 1280 -screen-height 720 -screen-fullscreen 0
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-engine-check \
  native/Unity/Builds/Linux/QUB3-Native --native-server http://127.0.0.1:18092 \
  --native-engine-audio-smoke --profile-native -screen-width 1280 -screen-height 720 -screen-fullscreen 0
```

The settings smoke checks actual native GUI selection visibility, neutral flight
commands, nine allowlisted preference keys, Reset/reload and typed restoration.
The audio smoke distinguishes its initial live-flight hookup from temporary
presentation-only probes for engine fade, mute, boost, mix and independent music
playhead. Neither test changes gameplay authority. Run Node/browser-oracle and
pure C# checks from the [contract](parity/SETTINGS-AUDIO-CONTRACT.md) as well.

### Faithful voxel art

`node native/tools/export-original-art.cjs` deliberately regenerates native binary meshes and independent mesh/color references from the reviewed browser's exact generators. JavaScript executes offline in the export tool only; the player uses native C# geometry/material/shader code. All 16 hull voxel sets, 78 paint definitions, 9 engine colors, 6 Garden skins, capital/whale base models, original panoramas/stars and animated Hub subgraphs are retained. Exporting an asset does **not** mean its gameplay feature is implemented. See remaining visual defects in the report.

`node native/tools/verify-original-art.cjs` rejects source/export drift. Every Unity build runs `VisualChecks.Run`: complete default-hull rendered-triangle positions, 251 source-derived sampled geometry/color cases and a centimeter-scale far-origin check. Reference JSON is under `Editor`, not shipped as game content.

## Build the Unity Windows player (still blocked here)

1. Install Unity Hub and **Unity 6000.0.62f1** with Windows Build Support; activate an appropriate Unity license. This is a local game client, not the Electron launcher. Import `native/Unity`. The Linux Editor-generated package lock/settings are now committed; validate the Windows module independently.
2. Unity resolves Input System `1.11.2`, Newtonsoft JSON `3.2.1` and built-in modules from `Packages/manifest.json`. No browser runtime is used.
3. Use **QUB3 → Build Windows with original soundtrack** (validates imports before the existing native build pipeline). `Assets/QUB3/Editor/Build.cs` creates an empty bootstrap scene, includes the original-art shaders, selects new Input System and builds a windowed Windows x64 Mono player. The bootstrap constructs native geometry/UI/audio at runtime. The Linux build has validated API/package compatibility; Windows execution is still untested.
4. Equivalent batch command (PowerShell; adjust the installed editor location):

```powershell
$Unity = 'C:/Program Files/Unity/Hub/Editor/6000.0.62f1/Editor/Unity.exe'
& $Unity -batchmode -quit -projectPath "$PWD/native/Unity" `
  -executeMethod Qub3.UnityClient.Editor.SoundtrackBuild.Windows -logFile "$PWD/native-unity-build.log"
if ($LASTEXITCODE -ne 0) { throw 'Unity build failed; inspect log' }
& './native/Unity/Builds/Windows/QUB3-Native.exe'
```

Sign in with the fixture account above. Expected acceptance path: native sign-in → Hub station/ship/traffic visible → W/S + mouse/right-stick flight → R forces disconnect → same pilot returns to Hub. Reconnection does **not** promise the same Hub ship ID or position: the existing server removes/re-spawns Hub ships while retaining the account pilot and progression. Verify this visually before calling the slice playable.

For a development profiling player, add `-qub3Profile` to the build command and launch the player with `--profile-native`. See [profiling](PROFILING.md).

### Controls (native keyboard-event path tested; physical peripherals not validated)

| Keyboard                                                                      | Controller                                                                  |
| ----------------------------------------------------------------------------- | --------------------------------------------------------------------------- |
| W/S throttle, original 1.3/s and 250ms neutral hold, reverse minimum -0.45    | left stick Y throttle (up = forward)                                        |
| Mouse steering cursor (arrows are UI/navigation only)                         | right stick pitch/yaw                                                       |
| A/D strafe, Space/Left Ctrl lift                                              | left stick X strafe, A/B lift/descend                                       |
| Q/E roll                                                                      | LB/RB roll                                                                  |
| Left Shift boost, X brake; Z native-only neutral shortcut                     | L3 boost, X brake                                                           |
| Y engine toggle                                                               | View held + D-pad up engine toggle                                          |
| N landing gear (protocol1.1+)                                                 | View held + D-pad down landing gear                                         |
| V chase/first-person camera (original voxel shell + five native projections)  | R3 camera                                                                   |
| Esc flight menu (Resume/Reconnect/Settings), R native-only reconnect shortcut | Start flight menu                                                           |
| F opens/closes docked Hub services (protocol1.2 + catalog match)              | Y opens services, B closes, LB/RB tabs, D-pad/A actions, right stick scroll |

Focus loss and opening the menu send neutral/brake commands; multiplayer simulation is never paused. Pad disconnection clears held throttle. The source implements the original radial .15/exponent1.5 stick mapping, native sign-in form, HUD, dock services, resume/reconnect/sign-out/quit controls and native audio. The default no-target mouse/pad cursor/command lane, both radial stages, throttle and ordered wheel steps have executed-browser oracle coverage and an actual virtual-InputSystem-to-server-ACK checks (14 phases before the burst fix;16 in the final regression helper). Wheel adjusts throttle by one .1 step per delivered event; constant-memory ordered composition avoids the earlier64-event overflow. Target/lock assist, full controller preferences and physical controls remain incomplete. Settings uses arrow/D-pad navigation, left/right adjustment and Enter/A activation; Escape/Start/B returns. Fullscreen, VSync, frame cap, FOV, master/music/engine volume and mute-unfocused are client-only preferences. First launch retains the requested window/cap until those rows are chosen; Reset selects browser defaults, and VSync overrides the frame cap. Controller text entry, all-menu navigation, rebinding and accessibility remain incomplete. Original voxel hulls, base whale/capital art, Hub and sky are now present. Original five-track native streaming/playlist/docked seek playback now passes actual player checks. Source-derived local-engine synthesis is now native; PolyBLEP/RBJ filtering is an approximation, not Web Audio PCM/shared-compressor identity. Full cockpit behavior, livery/decal/exhaust/trail/whale-animation/enhanced-VFX, positional SFX, full shared mixer/settings and physical-device parity remain incomplete.

## Executable checks (available without Unity)

.NET SDK 8 is sufficient for the checker. The Unity core files are compiled directly, not reimplemented for tests:

```powershell
node test-support/run.cjs --suite=native-protocol
node test-support/run.cjs --unit
node tools/check.cjs
# Golden fixture regeneration is deliberate, not part of parity validation:
# node native/tools/generate-parity.cjs

dotnet run --project native/tests/NativeChecks.csproj -- --parity native/fixtures/movement.json
dotnet run --project native/tests/NativeChecks.csproj -- --parity native/fixtures/docking.json
dotnet run --project native/tests/NativeChecks.csproj -- --parity native/fixtures/reverse-limit.json
node native/tools/export-service-catalog.cjs --verify
node native/tools/throttle-oracle.cjs --verify
node native/tools/verify-station-recording.cjs
node native/tools/station-integration.cjs
dotnet run --project native/tests/NativeChecks.csproj -- --input native/fixtures/throttle.tsv
dotnet run --project native/tests/NativeChecks.csproj -- --station
dotnet run --project native/tests/NativeChecks.csproj -- --station-recorded native/fixtures/recorded-station.json
dotnet run --project native/tests/NativeChecks.csproj -- --adversarial
node native/tools/export-landing-gear.cjs --verify
dotnet run --project native/tests/NativeChecks.csproj -- --recorded native/fixtures/recorded-session.json
# with the disposable server already running:
dotnet run --project native/tests/NativeChecks.csproj -- --live http://127.0.0.1:18080

dotnet publish native/tests/NativeChecks.csproj -c Release -r win-x64 --self-contained false -o native/artifacts/NativeChecks-Windows
```

The framework-dependent Windows checker needs the .NET 8 runtime, already installed on this workstation. It validates a real native WebSocket/HTTP implementation, not rendering, audio, input or the Unity runtime. [Validation evidence](VALIDATION.md) keeps that distinction explicit.

## Source map

- `../native-protocol.cjs`, small opt-in additions to `../server.js`: version negotiation, authoritative flight metadata and chunked actual world geometry; browser wire behavior unchanged when not negotiated.
- `Unity/Assets/QUB3/Core`: right-handed double-precision flight, exact Hub solid collision prediction, rewind/replay, real cookie account transport and bounded reconnect.
- `Unity/Assets/QUB3/Runtime`: Unity renderer, keyboard/gamepad input, native IMGUI UI, AudioSource audio and frame capture.
- `Unity/Assets/QUB3/Editor/Build.cs`: Windows/macOS/Linux build entry points; Linux executed successfully, other targets not built.
- `fixtures`: sanitized synthetic local WebSocket recording and movement golden data from the current browser `applyCmd` function (source hashes included). No auth cookie, password, pilot bearer token or real player data is recorded.
- `tests/NativeChecks.csproj`: executable core parity, wire replay and live fixture smoke checks.
- `tools`: disposable server, golden recording and profile reduction tools.
- [Protocol contract](PROTOCOL.md) · [Remaining parity/platform work](ROADMAP.md) · [Measured/unmeasured results](VALIDATION.md).

## Docking continuation

Approach the lit Hub ring, level within 15 degrees, lower gear with **N** / pad **View+D-pad down**, and slow below **12 m/s** at Y <37 m. UI distinguishes securing/predicted park from **DOCKED · SERVER CONFIRMED**. Raise gear with engines on to lift off. Open native Hub services with **F** / pad **Y** after server confirmation. Basic service screens and transactions now run; exact browser layout/art, all item/unlock chains, mechanic animation, physical peripherals and full Hub parity remain incomplete.

The native gear uses original browser-exported geometry/materials (448 hull/skin/damage cases, 79 factory/paint choices) and the browser's extension rate. `node native/tools/export-landing-gear.cjs --verify` reconstructs source data offline and rejects drift. No JavaScript runs in the player.

Development-only local acceptance, using a NEW disposable server on an unused loopback port:

```bash
QUB3_NATIVE_CAPTURE_DIR="$PWD/native/artifacts/docking-smoke" \
  native/Unity/Builds/Linux/QUB3-Native --native-server http://127.0.0.1:18094 \
  --native-docking-smoke --profile-native -screen-width 1280 -screen-height 720 -screen-fullscreen 0
# Add --native-docking-soak for 300 seconds secured on deck before takeoff/reconnect.
```

Approach automation uses normal native flight commands; gear deployment/retraction uses virtual keyboard G. This is not physical keyboard/controller acceptance. Failed rendering exceptions, timeout, missing server docking/takeoff, incorrect pilot or insufficient flight fail the check. The ordinary `--native-smoke` remains the virtual W/boost/brake flight regression.

## Station acceptance fixture (development only)

```bash
# NEW server, unused ports. This flag adds synthetic stock OFFLINE after signup/restart,
# inside this helper's own temporary database. It never loads player saves.
node native/tools/local-server.cjs 18102 --station-fixture
# Second shell; wait for the final DISPOSABLE NATIVE PREVIEW banner:
QUB3_NATIVE_CAPTURE_DIR="$PWD/native/artifacts/station-smoke" \
  native/Unity/Builds/Linux/QUB3-Native --native-server http://127.0.0.1:18102 \
  --native-station-smoke --profile-native -screen-width 1280 -screen-height 720 -screen-fullscreen 0
# New ordinary disposable fixture for default-controller mapping:
# --native-pad-smoke tests virtual InputSystem gamepad events, NOT a physical pad.
```

Station smoke approaches with ordinary commands, deploys virtual gear, checks server unload receipt, visits six screens, activates the native semantic controller-button path for refine/craft/fit/upgrade/hull purchase/equip/paint and Exchange sell/buy escrow/cancellation, lifts off and reconnects. It checks exact authoritative profile preservation and fails on errors, mismatches or timeout. It does not prove that every live item/unlock, every UI focus path, market expiry/races, damaged-ship repair, or physical input is accepted. No automatic transaction retry occurs; delayed/unknown results require reconnect to refresh the authoritative sequence.

Current accepted private Linux package: `PROJECT QUB3/output/native-station-20261212/QUB3-Native-Linux-station-9ac3bf9.tar.gz`; extracted `runnable-linux/QUB3-Native`. [Manifest and extracted-player acceptance](evidence/station-services/build-manifest.json), [package report](evidence/station-services/REPORT.md). Use `RUN-LINUX.md` beside it. CI on PR30 could not start due verified account billing/spending restriction; no passing-CI/merge claim.

### Skill-aware flight and ship roster checks

Use `--native-skills` for1.5 as before. The disposable helper accepts
`node native/tools/local-server.cjs 18092 --skill-hull-fixture interceptor`
(or another exact original SHIPSKILL hull) for one newly-created synthetic pilot.
Never use imported/live saves or combine this with a combat equipment fixture.
Development `--native-skills-smoke` records real virtual input, accepted server
timers, the predictor field/ACK boundary and received default fit slots; add
`--native-skills-cockpit` to that smoke to capture the real canopy and five
projected textures after positive cooldowns through an ordinary V key edge.
These probes do not grant ability/equipment authority or physical-device acceptance.
See the [contract](parity/SKILL-FLIGHT-CONTRACT.md) for all remaining limits.

### Own-spawn identity regression

[OwnSpawnChecks](../tests/OwnSpawnChecks/README.md) compiles all installed Core
sources and checks that accepted own-spawn transitions preserve the registered
actor identity without letting stale spawn events regress it. See the
[bounded lifecycle contract](parity/OWN-SPAWN-CONTRACT.md). This is metadata-only:
it does not enable targeting, change Node authority, resurrect pilots, or prove
actual death/respawn or full feature parity.

[Own-spawn Linux checkpoint](evidence/own-spawn/REPORT.md) records the actual build,
ten original and two extracted gameplay/recovery runs, all-supported-minor Core
checks, runnable archive, software-GPU profiles and the retained independent
extracted PCM refusal. Full native parity, real death/respawn and physical/platform
acceptance remain incomplete; a functional player exit does not pass every gate.

### Opt-in targeting source integration (no new player checkpoint)

Explicit `--native-targeting` requests the existing combat-fire protocol1.4 and
installs original-browser-local automatic selection, per-step two-slot lead/lock
assist and post-step target/lead HUD on the current native Game/Runtime paths.
Default and other non-targeting modes retain `tg:0`; Node still validates targets
and owns hits/damage. [Targeting contract](parity/TARGETING-CONTRACT.md) and
[installed all-Core / original-source checks](../tests/TargetChecks/README.md)
record what was actually verified. No new Unity Editor/player/visual/latency or
hardware acceptance is implied by this source-only continuation.

### Isolated social and matches composition (not release/player acceptance)

`--native-social` requests exact 1.8 with real fishing6+mining7; `--native-matches` requests exact 1.9 with that same full host plus the original Node competitive queue/practice/duel controls. The native menu displays only accepted server scores/results; see [composed wire and admission](PROTOCOL.md#composed-native-mining-17-social-18-and-competitive-match-19--opt-in) and [social contract](parity/SOCIAL-CONTRACT.md). Default 1.2 and older modes remain unchanged. Unity Editor/player, natural timed match outcomes, arena visuals and party grouping are not accepted by source tests.

### Opt-in salvage and source race presentation (no player acceptance)

`--native-salvage` (1.10) includes the actual fishing/mining/social/matches
host and adds the original wreck/seeded puzzle client view with server-only
outcomes; `--native-races` (1.11) inherits all of that and adds read-only
source-authored course rings, scoped race HUD and server board. Native default
1.2 and versions 6–9 remain supported as before. See [wire contract](PROTOCOL.md)
and [salvage client bounds](parity/SALVAGE-CLIENT-CONTRACT.md).
These source/Core/socket tests are not a Unity Editor/player build, natural
racing completion, visual, hardware, reward persistence or full parity claim.
