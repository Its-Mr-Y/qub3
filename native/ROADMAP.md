# Native feature parity and platform gates

## Milestone 0 — unblock the playable Windows slice (NOT COMPLETE)

- [x] Separate branch from fetched reviewed main; preserve browser/server/account/store data formats.
- [x] Opt-in native v1, existing real account sign-in/logout, authoritative world/flight metadata, bounded reconnect, legacy regression tests.
- [x] Native C# core tested on Linux and Windows, recorded protocol replay and current-browser movement/collision parity.
- [x] Unity source: renderer, ship/actual nearby geometry, keyboard/gamepad controls, native UI/audio, build entry points and capture instrumentation.
- [x] Licensed pinned Linux Unity Editor installed and running.
- [ ] Install Windows build module; review publishing license/console eligibility with owner.
- [x] Import project, resolve/commit real package lock/settings and compile Runtime/Editor code; build and run Linux player.
- [ ] Build/run a windowed Windows player and manually sign in, see ship/station/traffic/hulks, fly with keyboard and physical controller, disconnect/reconnect to the same pilot. Validate focus loss, unplug/replug, HTTP error/ban/logout/expired cookie, two concurrent clients and crash/restart. Verify scene/mesh/audio resource cleanup.
- [ ] Add Unity EditMode/PlayMode tests for native input bindings, handedness, camera/mesh winding, world construction, audio lifecycle and UI events; automated player smoke. Current tests do not cover Unity graphics or hardware.
- [ ] Capture cold/warm loading, frame/CPU/GPU/memory and genuine input latency. No performance acceptance until real data exists.

## Docking continuation — partial Hub milestone

Protocol 1.1 now supports server-validated gear/docking/takeoff; 1.0 and legacy stay compatible. See [docking evidence](evidence/hub-docking/REPORT.md). Original gear geometry/materials, movement replay, real-auth normal-input docking/takeoff and a 300-second Linux docked soak have passed. Station1.2 now has native screens and tested automatic unload/transactions/reconnect; full browser UI/art fidelity, every recipe/fit/unlock, damaged-to-repaired transition and mechanic animation are still **not** complete. See [station evidence](evidence/station-services/REPORT.md).

## Accepted bounded checkpoints (not full parity)

Current actor source `8de5b47` ([report](evidence/actor-fidelity/REPORT.md), draft PR36) preserves the prior input/settings/cockpit/station checkpoints. Actual Linux build, original-source actor all14/zero skips, seven Hub player regressions and fresh Haven roundtrip/recovery passed; frame/profile receipts identify software rendering and hardware limits. These passes do not check off all features below. Windows module and physical platform gates remain open.

Current combat source `18bc287` ([report](evidence/combat/REPORT.md), draft PR37) adds explicit1.4 native fire intent, received pooled weapon visuals, accepted weapon telemetry and server-countdown overlay. Actual Linux15-phase mouse/trigger input→ACK→ordinary Drift flight→own server laser/kinetic emission→same-pilot reconnect and all seven Hub regressions passed, with471 frozen Unity inputs unchanged. This is not hit/damage/death/all-weapon/target/skills/SFX or full combat acceptance.

Skill-request continuation on combat evidence `6489bcd` adds only explicit1.5 request bits and accepted cooldown cards; [bounded contract](parity/SKILL-REQUEST-CONTRACT.md). Default1.2/1.3/1.4 stay unchanged. Actual virtual-keyboard input, positive server timers, pre-reconnect ACK and same-pilot recovery are separate from missing skill-aware flight replay, active-device binding styling/cockpit gauges, VFX/SFX and all16-hull acceptance. These remaining gates are **not checked off**.

Skill-flight continuation adds original-order prediction/replay and cockpit recovered gauges, plus read-only accepted profile.fit. All16 hull request/timer/ACK/recovery runs passed in real Linux build2, with before-ACK local flight timers for Dash/Siege/Ram/Harpoon. The [contract](parity/SKILL-FLIGHT-CONTRACT.md) explicitly leaves six unknown-owner tether frames, active-device/custom binding styling, fit UI, effects, targeting and all ability outcome acceptance open. Final build3 all16, seven Hub, positive cockpit, combat/Haven and extracted skill/pad recovery passed; [evidence](evidence/skill-flight/REPORT.md). no full-parity checkbox is closed.

Remote-flight continuation integrates source-faithful unrounded server-time interpolation/extrapolation, current typed visibility/life facts and scoped actor identity, plus copied prior-frame owner positions for every tether prediction/replay command. [Runtime contract](parity/REMOTE-MOTION-CONTRACT.md) and [actual-Core/source oracle](../tests/RemoteMotionChecks/README.md). Real Unity Editor keeps all14 actor meshes/zero skips, five semantic negatives and sixteen WorldView cycles, with additional raw-quaternion/wrong-direction comparison controls. Actual Linux build2 passed14,537 remote transform comparisons/174 Drift frames, combat/recovery, all seven Hub regressions, Haven roundtrip/recovery probe and before-ACK Breacher Ram, with489 Unity inputs unchanged; [bounded report](evidence/remote-motion/REPORT.md). Unseen lifecycle/jitter variants, actual received tether forces, full visual/targeting and physical hardware acceptance remain separate gates; no full-parity checkbox is closed.

## Full game parity — remain on authoritative Node server

1. **Account/service hardening:** account creation/recovery/name flows in native UI; approved production endpoint/HTTPS/WSS and trust policy, durable session handling through each platform's secure credential storage (never plaintext cookies/passwords), force sign-out and ban coverage, account/pilot linking/recovery, protocol migration and rollout/rollback compatibility. No existing player migration should occur before recovery tests and separate authorization.
2. **Flight/render/asset parity:** all hull geometry, paints/cosmetics/gear, cockpit/chase/freecam, ship fit/skills, docking/repairs, station spindles, whale, lighting/sky panoramas/effects, collision/scene streaming/LOD and quality tiers. Original voxel hulls/paints/engines/skins, animated Hub, base capital/whale and panoramas/stars are exported and checked; gear/docking/takeoff now have source/real-player checks; full cockpit/livery/trails/enhanced materials/VFX remain missing. Resolve asset attribution/redistribution and audio license provenance before publishing.
3. **Sectors and traversal:** Haven/Drift/Black Rim/gas clouds, mines, hulks, salvage, gates/warps, region streaming, ship losses/ghost/reconnect rules. Explicit native1.3 now streams original sectors and has actual Haven/Drift traversal/reconnection checks; current actor build has a fresh Haven pass. Black Rim full preservation remains unaccepted: a real NPC-death route failure is retained, not hidden with invulnerability or weakened death guards. Gas clouds/mines/hulks have bounded source/geometry checks, not full mining/fishing gameplay acceptance.
4. **Combat:** weapons, aim/lead, skill state, lock/rewind display and replicated effects, missiles/turrets/bots, cloak visibility, damage/death/respawn, teams, tutorial/practice/ranked/duels/parties. Server remains sole hit/damage/reward authority; prediction is presentation only. Add hostile/forged/reordered/flood/latency tests.
5. **Persistence/economy/station:** cargo/fit/mining/refining/crafting/Exchange/order book/bait/cosmetics/achievements/quests, transactions and offline-save behavior. Keep `store.js` and authoritative ledgers; test reconnection at each transaction boundary and byte-for-byte no-loss recovery with synthetic data, never a copy of live pilots.
6. **Fishing:** authoritative phases/rope/wrapping/strain, creature art/collection, bait, tension/audio/UI. Reuse current protocol recordings and server outcomes; client must not decide bites/catches/loot.
7. **UI/input/audio:** full account/menu/HUD/station/workshop/fishing/chat/tutorial/settings flows, gamepad text entry and all-menu navigation, rebinding/deadzones/inversion/sensitivity, hotplug, accessibility/readability/localization, pause/focus/session policy and native music/SFX mix with licenses. Original-source procedural engine PCM and all five original soundtrack tracks are integrated with real callback checks; weapon/fishing/UI SFX and full original audio mix remain incomplete.
8. **Release gate:** full regression + browser coexistence, native player integration/performance/soak/security tests, code signing/installer/auto-update/crash diagnostics, save/session recovery and migration rehearsal on disposable data, staged compatibility rollout under separate authorization. Keep browser service available until native parity/recovery passes.

## Desktop builds

| Target                    | Current evidence                                                                                                                          | Required gates                                                                                                                                                                                                       |
| ------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Windows x64               | Native .NET core checker built/run; Unity game source only                                                                                | Windows module, real Windows player build/run, D3D11/12 GPU/peripheral testing, installer/signing/update and real performance capture                                                                                |
| macOS Intel/Apple Silicon | No native Unity build or hardware run                                                                                                     | Mac Editor/module, Metal, ARM64/Intel builds as supported, keychain, controller/input/audio/window/fullscreen tests, signing + notarization + entitlements on an actual Mac                                          |
| Linux x64                 | Real Unity Mono development player built/run; disposable Hub flight/reconnect with original art; OpenGLCore **software llvmpipe** capture | Release-like build, Vulkan/physical GPU, actual X11/Wayland/PipeWire/PulseAudio/peripherals, distro/dependency/packaging matrix and representative hardware/crowded/combat/fishing and repeated-reconnect soak tests |

`Build.Windows`, `Build.Mac`, `Build.Linux` are build entry points; Linux is now built/tested, Windows/macOS are not. IL2CPP/AOT/stripping and transport/JSON compatibility need separate verification; the initial desktop script uses Mono. Console backend/build settings will differ.

## Console access/certification — explicit blockers

No platform access, SDK, devkit, native build, performance evidence or certification is available/claimed for any console.

| Gate                                                                      | Xbox                                                | PlayStation                                 | Nintendo                                                     |
| ------------------------------------------------------------------------- | --------------------------------------------------- | ------------------------------------------- | ------------------------------------------------------------ |
| Developer/publisher approval                                              | Not verified; apply through Xbox onboarding/ID@Xbox | Not verified; PlayStation Partners approval | Not verified; Nintendo Developer Portal approval             |
| Exact target                                                              | Owner must select hardware/generation               | Owner must select PS target                 | **Switch and Switch 2 are separate access/target decisions** |
| NDA SDK + matching Unity platform module/license                          | Unavailable/unverified                              | Unavailable/unverified                      | Unavailable/unverified                                       |
| Devkit/test hardware                                                      | Unavailable                                         | Unavailable                                 | Unavailable                                                  |
| Platform identity, account linking, network sessions/crossplay privileges | Not implemented                                     | Not implemented                             | Not implemented                                              |
| Suspend/resume, user changes, disconnects, saves, safety/privacy/commerce | Not tested                                          | Not tested                                  | Not tested                                                   |
| Certification + store package/signing                                     | Not started                                         | Not started                                 | Not started                                                  |

Read official partner/Unity console documentation after access; do not guess proprietary APIs or compliance details. Platform-neutral `Session`/input/UI abstractions are a starting point only, not a platform networking implementation. Required work includes platform transports and identity adapters, native account linking that preserves the server pilot, privilege/age/privacy rules, platform text entry and controller glyphs, suspend/resume and user switching, approved persistence/session behavior, crash/telemetry rules, performance/memory/thermal budgets on devkits, test-lab passes, store metadata/ratings and formal certification. Unity desktop Mono and `ClientWebSocket` are not a promise of console support.

All merges, service deployment, public distribution and Steam/console store uploads require separate authorization. Draft branch review is not release approval.

## Received weapon-audio continuation

Remote-flight evidence `84ee04d` is preserved. Development branch
`dev/native-combat-audio-20261212` adds receive-only validated combat sound,
bounded16-source playback and existing settings/focus policy. Actual Linux own
laser/kinetic source callbacks passed after ordinary Hub→Drift flight and same-pilot
reconnect; [contract](parity/COMBAT-AUDIO-CONTRACT.md). This does not complete
optimistic own-shot timing, full effects/mix, spatial contention, WebAudio filter/
convolution/compressor or physical-speaker acceptance. Target/mining/fishing
review outputs remain proposals until installed and independently accepted.
Platform approval/SDK/devkits/certification, Windows build module and physical-GPU
profiling gates are unchanged and open.
