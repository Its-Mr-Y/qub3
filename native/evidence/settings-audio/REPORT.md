# Actual native Linux settings/audio checkpoint — full parity NOT complete

**Source82a9958bdc811f70144a10e5d1ffd6dabc6e0912**, `dev/native-settings-audio-20261212`, [stacked draft PR33](https://github.com/Its-Mr-Y/qub3/pull/33) on typography PR32/374aea1. Required precommit hook PASS. Main refreshed before packaging remains `2b67c77bc6be24b82cf0e39433f7974e25cbb277`. No main merge, deployment, live-service/player-data/account changes or store upload. Separate sector1.3 and next controller proposals are **not integrated/accepted** here. Server/browser/account/persistence/flight-physics sources and protocol1.2 are unchanged.

## Implemented and actually run

- Nine allowlisted **client-only** display/camera/audio preferences; typed finite/clamped reload; native keyboard/D-pad navigation, actual measured scroll selection, Reset/Back, persisted hotkey camera, immediate focus-mute policy and neutral open/close frames. No credentials/identity/progression in preferences. First launch retains actual CLI window/cap until explicitly selected; Reset chooses browser defaults; VSync overrides the cap. Source palette/dark overlay/panel/focus outline now replace unreadable transparent default boxes; no native backdrop blur or pixel/layout identity claim.
- Native local-engine voice based on original two-saw/lowpass/gain graph, real predicted m/s/boost and read-only authoritative local-alive flag; own child/carrier/clip separate from music. WebAudio default lowpass Q=1dB preserved in RBJ transfer parameters. Atomic immutable DSP+parameters publication; normal callback has no managed allocation, locks or Unity calls; main-thread snapshots do allocate. Looping carrier remains active beyond its1s clip. Transport gaps target silence without oscillator/filter resets. Device rebuild/disable may reset; an in-flight old callback can finish during teardown.
- This is **approximate PolyBLEP/RBJ audio**, not bit-exact/perceptually accepted WebAudio wavetable/shared-compressor parity. LocalAlive is server-bit/event presentation, not full speculative death/spawn-grace behavior. Remote engines, positional effects, combat/UI/rope/whale SFX, full mixer and device/hardware acceptance remain incomplete. [Exact bounded contract](../../parity/SETTINGS-AUDIO-CONTRACT.md).
- Actual Unity6000.0.62f1 Linux Mono Development **build6 PASS**, original art/font/cockpit/required-shader error gates PASS. No post-test executable rebuild. Earlier failed helpers and visual rejection are retained, not counted as first-time success.

### Seven final real-player scenarios, serial per owned display

| Scenario | Actual result |
|---|---|
| Native Settings | **236 checks PASS**, nine keys, actual Repaint selection visibility/scroll, keyboard+pad press/release flight-neutral stress, Reset/reload/typed restoration. Persistence is Save+same-process reload, not restart durability. |
| Local-engine callback PCM | **13 checks PASS**, actual48kHz nonzero finite callbacks and live-flight hookup; looping>2.3s; presentation-only on/off tail, boost, immediate mute/unmute, master0/engine0/restored mix; separate same-title music playhead advances. Null sink, **not physical speakers**. |
| Account forms | Native signin/signup/help, actual accounts HTTP400 invalid username, secrets cleared, no account created: **PASS**. Accepted same-cookie/disposed-session sign-out retained and separately tested. |
| Station/collection | **36 checks PASS**, actual original known voxel vs silhouette, visible scroll viewport, rotation/cache/lease teardown, authoritative economy actions, dock/takeoff/**same-pilot reconnect**.411.4429m/34.4930s/0render errors; not a300s dock-height soak. |
| Cockpit flight→idle→reconnect | **PASS**,300s soak requested,312.1555s automation/677.1061m/171.7506m/s peak/0render errors.124 original cockpit meshes and5 bound/nonblank native RTs. Limited Hub scenario, not combat/fishing/all-world or ten-reconnect leak acceptance. |
| Default virtual gamepad | **6 checks PASS**,668.1721m/171.8682m/s peak/same-pilot reconnect/0render errors. Not physical peripherals or full browser cursor/assist parity. |
| Original soundtrack | All5 actual original media tracks, actual AudioSource/PCM/playhead/cleanup checks: **PASS**. Native local-engine integration does not overwrite soundtrack callbacks. |

All **373** Unity source/assets/settings/package inputs froze unchanged through these seven final players. Afterwards **one** ProjectSettings file had only empty-value YAML trailing whitespace normalized; no executable/import semantic change. See readback and normalization receipts. A first cleanup traversal timed out scanning excluded Library; bounded input-root retry completed and reconstructed complete before/after hashes from the frozen manifest. No unrelated process or data was changed.

![Native source-colored Settings with Back visible](final-settings/native-settings-back.png)
![Native Settings Reset](final-settings/native-settings-reset.png)
![Current known original voxel collection](final-collection/station-collection-known.png)
![Current server-unlogged silhouette](final-collection/station-collection-silhouette.png)
![Actual native cockpit](final-cockpit-soak/native-cockpit.png)

Real1280×720 native frames, different snapshot times, **not pixel-aligned browser comparisons**. Native UI spacing/layout, complete readouts and visual effects are still incomplete.

## Actual native performance capture

Raw `cockpit-soak.csv.gz`, full reducer JSON and real player receipts included: **7894 frames**,1280×720,VSync1,OpenGLCore,Ubuntu24.04/Linux6.18,i9-13900F, **llvmpipeLLVM20.1.2 software GPU**. Other actors' native player/build activity overlapped; no uncontended/controlled A/B, hardware budget, GPU or console inference. Do not attribute differences against earlier checkpoints to DSP/settings alone.

| Measurement | p50 | p95 | p99 | maximum / availability |
|---|---:|---:|---:|---|
| Frame ms |33.1147|70.7758|81.6832|2872.593 startup-inclusive|
| CPU-frame ms,7890samples |33.1144|70.7494|81.6553|2380.5758|
| Main-thread ms,7893samples (includes waiting) |33.1129|70.7468|81.6529|2380.5729|
| GPU / render-thread ms |N/A|N/A|N/A|Unavailable; not fabricated|
| Software sample→LateUpdate ms,179samples |.6919|44.3649|237.9957|253.7803; **not input-to-photon**|

Unity allocated peak **107506231B**; process working-set peak **765308928B**. Instrumentation-relative login3.9506s/first-world4.7678s/reconnected-world315.0255s. These are timing-origin stage events, not external cold-start/first-present or reconnect duration. Physical input/display/audio latency, device-change/suspend, hardware GPU time, release-like builds and crowds/combat/fishing scenes remain unmeasured. Engine exit allocator labels are not application-owned zero-leak proof. No performance budget is accepted as met.

## Protocol / source / movement regression

`node tools/check.cjs` and required precommit; isolated146unit+creature/physics/world-route suites; focused native-protocol1.0/1.1/1.2: **PASS**. Original81600movement steps/2720checkpoints (flight max7.46e-13m, docking/reverse0),102 recorded server frames/60inputs/ack60,266adversarial,28station,90recorded station-server frames, executed-browser readouts16+8unknown and actual C# live240commands/178.655m/8ships/37bodies/same-pilot forced reconnect/0caller-SynchronizationContext posts: **PASS**. Actual accounts.js disposed-session logout revokes same cookie: **PASS**. No auth workaround or authority migration.

New executed-browser engine oracle7cases;3independent Q transfer-response fixtures, smoothing/mute/nonfinite/allocation/PCM mono/stereo at8/44.1/48/96/192kHz; actual browser settings defaults/ranges/negative controls and all-nine-key model;12actual-Core alive-bit/event/reset tests: **PASS**. Explicit `dotnet build -t:Rebuild` plus directDLL avoids shared multi-project incremental apphost reuse (a misleading early Settings print from an Engine invocation was caught and rerun, not accepted as engine proof). Source compilation used actual Unity C#9/NETStandard2.1 assemblies, then real Unity build/player checks; no game/account authority stubs substitute for these.

Next isolated executed-browser controller→playerCtl study found **remaining** command mismatches: native first radial deadzone lacks browser's second.05 cursor remap, and native arrows/axis combination do not implement source mouse/cursor lifecycle/target assist.1000pure input rows propose a correction but are not integrated or accepted here. Current virtual-pad checks prove current native behavior, not complete end-to-end input equivalence.

## Internal runnable package

Owner output: `C:/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/native-settings-audio-20261212/`.

- `QUB3-Native-Linux-settings-audio-82a9958.tar.gz`, **106768240B**, SHA256 **452fbd48c0f91875420b2d1dd3343aa1c9a1e9bd8795702c5fc79e88073540b3**.
-197runtime files, only `*_s.debug` sidecars omitted; both original font licenses included. All original-build/copied/extracted hashes independently match.
- `runnable-linux/QUB3-Native`, `RUN-LINUX.md`, full manifest/raw profiles/receipts. Development debugging enabled; internal owner-development package, **not repository release/store artifact**. Game-wide redistribution/security/rights review remains separate.
- Extracted actual player virtual-pad regression **PASS**,670.9443m/171.8743m/s peak/all6checks/same-pilot reconnect/0render errors; runner exit0. Extraction alone was not counted as executable acceptance.

Failed attempts: initial test helpers mishandled inherited-unsaved CLI cap, fullscreen virtual focus and row arithmetic; fixed strict tests without authority changes. Build5's236semantic pass was visually rejected for transparent unreadable panel; build6 dark source palette fixes it. First build6 station run reused already-consumed fixture and failed strict receipt assertion; preserved, then fresh offline-seeded synthetic fixture rerun PASS. [Failure details](FAILED-ATTEMPTS.md); no production data imported/restored.

## Remaining work / platform and CI blockers

Source CI runs **48948369130/48948369074** failed with **zero job steps**. All saved annotations confirm GitHub account payments/spending-limit restriction, not code-test execution. Local tests are not green hosted CI; no bypass/merge authorized.

Full game parity remains **NOT COMPLETE**: sectors are under separate strict native traversal/recovery acceptance; combat/weapons/skills/damage/death/respawn; mining/salvage/fishing/rope; matches/ranked/parties/social/races; tutorial/routes; complete source input/settings/controller/text entry/accessibility/UI; remote/positional audio and enhanced VFX remain tracked in [feature checklist](../../parity/FEATURE-CHECKLIST.md). Source assets alone do not implement a feature.

Windows build module absent; macOS module/hardware unverified. Xbox/PlayStation/Nintendo platform approval, NDA SDK access, target Unity modules/licenses, devkits, identity/crossplay/storage/suspend integration, hardware tests and certification are explicitly **not accepted**. Linux desktop evidence proves none of these. No live service/data/store actions were performed. Shared journal **2026-12-12-native-settings-audio-01** saved/readback verified2026-12-12T07:47:45.014Z, SHA256d3974a07e09e7ec782068741de6e65fc30a0aa414a5cad52a55a1aa4be412c84; receipt included. All own players/Editor/fixtures204785+186121/tempE50BnV+EGJTDL/display186122/Pulse29 stopped/cleaned; unrelated18080/support services preserved.
