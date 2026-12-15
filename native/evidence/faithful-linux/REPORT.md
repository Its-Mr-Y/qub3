# Faithful native art + actual Linux player addendum

December 11 local / December 12 UTC, 2026. Development branch `dev/native-faithful-visuals-20261211`, based on preview commits `5146a1c`, `9316356`. Reviewed `origin/main` remains `2b67c77bc6be24b82cf0e39433f7974e25cbb277`; refreshed through configured Windows Git. **Local native development only; not full feature parity or a Windows/console release.**

## What changed and actually runs

Licensed Unity **6000.0.62f1** batch import, editor validation and **Linux x64 Mono development player** build succeeded. Runtime is native C#/Unity Input System/AudioSource/UI/custom shaders with real HTTP/ClientWebSocket networking to the existing authoritative Node server; no WebView, browser, Electron or JavaScript game runtime is shipped in the player. Real package lock/settings/metas are retained.

The real player connected to its own freshly staged disposable loopback server, signed in with a synthetic pilot, entered Hub, drew the original voxel fighter/Commons station/traffic/sky, flew through the native virtual-keyboard event path, aborted/reconnected and returned to the **same pilot**. [Acceptance](native-smoke.json): **PASS**, **609.158m** movement, peak **137.850m/s**, **zero logged rendering errors/exceptions**, 11.100s smoke sequence. This is not physical keyboard/controller acceptance. No live data or endpoint was used. Reconnect preserves pilot/progression, not necessarily the same Hub ship ID/position.

Original art is exported offline from exact reviewed browser generators. Native code preserves raw hull voxels/exposed-face generation, damage cut order, paint patterns/jitter, engine/weapon colors, Garden meshes/scaling, base capital/whale geometry and material metadata. Hub static/moving groups are material-batched separately; spindle/rings/lifts use the source animation rates and authoritative snapshot time. Sky shader uses the original unmanaged panorama and rotating additive star layer. Basic source lighting/fog, metalness/roughness approximation and radius-based chase/boost FOV replace the earlier generic rendering. Double-precision smoothing now survives render-origin rebasing.

## Original screenshot diagnosis and comparison

The initial broken screenshot was **rejected**: an out-of-range read of the optional third field in two-field base paint entries threw in the render path every frame. Camera update never ran, leaving the camera inside the station; Unity's development error overlay obscured the frame. The initial smoke had incorrectly ignored rendering errors. Both the paint lookup and acceptance criteria were fixed.

The subsequent source/browser and native screenshots show substantially matching voxel ship proportions, Hub spindle/ring/window layout, material palette, light direction and panorama. See [browser](browser-hub.png), [native](native-hub.png) and saved [browser](browser-frame.json)/[native](native-frame-state.json) camera state. These are different live snapshot times/spawns, **not pixel-aligned image-difference acceptance**. The native UI remains visibly simpler. Missing cockpit geometry, engine sprite/exhaust/trails, livery/gear, whale articulation, mechanic animation and enhanced graphics are not hidden by the geometry test results. Labels are de-overlapped but complete browser target/occlusion behavior is still missing.

## Checks executed after the changes

- `unity-editor ... Build.Linux -qub3Profile`: **PASS**, actual compiled player at `native/Unity/Builds/Linux/QUB3-Native`.
- `VisualChecks.Run` before the final build: **PASS** ([JSON](original-art-parity.json)). All **16 default hulls' full rendered-triangle positions** compared; **251** additional source-derived sampled geometry/color cases cover 16×4 hull/damage, every Garden skin on every hull, all 78 paints, 9 engines and 4 weapons. Maximum sampled position delta **9.83e-7m**, color channel delta **5.96e-8**. Also centimeter-scale render precision at coordinate **1e9**. This is geometry/sample equality, not complete material/image/gameplay parity.
- `verify-original-art.cjs`: **PASS** current generator source hashes, all binary hashes, panorama/star byte identity and coverage counts.
- `tools/check.cjs`: **PASS**, pinned formatting and byte-identical generated browser build.
- Isolated `--unit`: **PASS 145 tests**, plus build-creature-art/creature-art/physics/world-routes groups; source unchanged.
- Isolated `--suite=native-protocol`: **PASS**, real auth/negotiation/world/input/authority/reconnect/browser-compatibility paths; source unchanged.
- C# current-browser movement parity: **PASS 8,400 steps / 280 checkpoints**, max position error **7.46e-13m**; recorded protocol **PASS 102 frames / 60 inputs / ack60** ([receipt](core-parity.txt)).
- Packaging/deployment-safety and hook regression: **PASS 35/35**, local synthetic tests only, **not a deployment** ([receipt](packaging-and-hook.txt)).
- Profile reduction synthetic unit check: **PASS**; actual player CSV also reduced, with unsupported measurements preserved as NA.
- Browser reference: actual reviewed client against the disposable fixture, headless SwiftShader, **zero page errors**. No physical pointer lock was requested. Debug build existed only in the disposable server's temporary source, not the repository's generated production files.

## Measured performance, not guessed

[Raw player CSV](profile.csv), [summary](profile-summary.json), [method/limitations](../../PROFILING.md). **788 frames**, actual Linux player, OpenGLCore **llvmpipe software renderer**, i9-13900F, 1280×720 window, VSync 1, development Mono. Frame interval p50/p95/p99 **13.017/17.035/33.477ms**. CPU frame **13.010/17.028/23.658ms**; Main Thread recorder **13.014/17.026/23.656ms** (includes waits). Peak Unity/process memory **103,539,039/662,876,160 bytes**. Worst load-inclusive frame **2621.139ms**. GPU/render-thread times **NA**. Player-relative login/world-ready **2.966/4.661s**, not external cold-process launch. Software sample-to-LateUpdate p50/p95 **0.586/0.989ms**, **not input-to-photon**. Real physical latency is unmeasured. Short capture, not performance acceptance, hardware GPU validation, leak check or a five-minute soak.

## Failed attempts retained as evidence

1. First build forced all Standard shader variants and was cancelled; only the owned build process was stopped. Native-specific shaders avoid that unnecessary variant set.
2. First native render smoke returned success despite repeated paint/render exceptions. Rejected and fixed; smoke now fails any Error/Assert/Exception.
3. Editor checks initially called DontDestroyOnLoad in edit mode and compared raw vertex buffers instead of reflected draw-triangle order. Both corrected; original source was not weakened/replaced.
4. A later zero-error player run failed flight speed while the batch Editor took application focus and Unity disabled the virtual test keyboard. This was **not accepted**. Development smoke now explicitly keeps its virtual device active; the fresh disposable fixture run above passes. Normal focus-loss braking is unchanged.
5. Two tool invocations initially used the wrong relative tool directory / CSharpier subcommand; corrected before final formatting/build/tests.
6. Editor entitlement warnings were noisy, but licensed batch builds completed successfully. They are not Windows module support. GitHub CI on the earlier draft PR could not start due account billing/spending restriction; no passing CI is inferred.

## Remaining gates

[Full feature checklist](../../parity/FEATURE-CHECKLIST.md) is explicitly incomplete. Native actions are still Hub-flight-only; all combat/fishing/economy/station/social/ranked/tutorial/settings/full-HUD/audio flows must be implemented and tested, not merely supplied with assets. Physical input/audio, release-like hardware profiling, loss/jitter/soak/security/full-browser regression remain outstanding. Windows build module is absent; macOS module/hardware are unverified. Xbox/PlayStation/Nintendo SDK access, approval, hardware, identity/platform policy and certification are explicit independent blockers in [roadmap](../../ROADMAP.md). Do not infer console compatibility from this Linux build.

## Backup / packaged-player retest

Code `03c103e4f3a603ec9dd8c6e2380b78327696c0dc` is backed up on the development branch in [draft PR28](https://github.com/Its-Mr-Y/qub3/pull/28), stacked on #27. The Linux game is packaged locally as `output/native-faithful-20261211/QUB3-Native-Linux-x86_64-development.tar.gz` (~38MiB; debug symbol files omitted). The extracted archive was launched independently and **passed again**, **611.220m**, peak **137.854m/s**, same pilot, zero rendering errors ([package receipt/hash](package-acceptance.json)). It contains no server data. Full file hashes and runnable instructions are in that local handoff.

PR28 hosted checks also failed **before any steps ran**, due the verified GitHub account billing/spending restriction ([receipt](ci-blocked.txt)). Local tests are not a substitute for passing hosted checks. No merge is authorized.

No merge to main, deployment, live-service/player-data change or store upload occurred.
