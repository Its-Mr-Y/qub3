# Native Hub services, controls and original soundtrack — actual Linux checkpoint

Development branch `dev/native-station-services-20261212`, based on docking `8ebc867`. Latest reviewed `origin/main` refreshed December12 and remains **2b67c77bc6be24b82cf0e39433f7974e25cbb277**. Main/live service, accounts, player saves and stores are unchanged. **This is not full QUB3 feature/UI/art parity, a Windows build, console compatibility or permission to publish assets.**

## Implemented

- Additive native protocol **1.2**, explicit `hub-services` allowlist and shared.js catalog SHA-256. Server requires a living, actually parked Hub ship for every native service. Old1.0/1.1 and legacy browser remain compatible; weapons/skills/travel/social still blocked. Node/store/trading remain sole authority.
- Offline source-derived display catalog: **166 items,56 crafting recipes**, exact prices/refining/projects/skills/finishes/trails. New Flight deck, Hangar, Workshop, Vault, Exchange and Journey native IMGUI screens. Ownership, inventory, XP, loadout, cargo receipt and book are authoritative display copies. Full browser layout, icons/illustrations, detailed perks, all filters/pinning/accessibility and every item/unlock chain are NOT accepted merely by having catalog entries.
- Native refine/craft/equipment/mount/bait/fish/finish/wreck-route/loadout/shop/upgrades/project/license/livery request paths, Exchange book/post/fill/cancel. Sequenced trade uses server `tradeSeq+1`, only one outstanding request, no optimistic economic results or automatic retry. Connection reset refreshes identity/sequence rather than replaying a debit. Full-profile updates retain authoritative cg capacity/stat extensions.
- Original flight throttle **1.3/s**, **[-.45,1]**, **250ms neutral hold** and conditional Stop, plus exact default radial controller mapping. Unity-positive-up sticks are negated at the browser-axis adapter. Native input resets on focus/menu/station/spawn/connection/device transitions. Native flight defaults are Y engines,N gear, View+D-pad chords; virtual G remains only a development docking alias.
- Reviewed support commits **cf96d4a** (all five original tracks, real streaming AudioSource/playlist/docked seek/mute/retry) and **b3f33f3** (source whale emission0x122033, unique mesh/sky ownership) integrated without replacing existing station work. Required music-panel overlay guard added and rebuilt. Original media bytes preserved; rights/public distribution remain unconfirmed. Procedural engine/SFX, full mixer/settings and physical audio remain incomplete.

## Actual combined-player acceptance

Pinned licensed Unity **6000.0.62f1**, Linux x64 Mono development build with `SoundtrackBuild.Linux -qub3Profile`, OpenGLCore,1280×720,VSync1, software **llvmpipe LLVM20.1.2**. Silent audio uses a lead-owned isolated Xvfb:96 and Pulse null sink; no physical speaker/controller claim. All source was frozen during build/player tests; [source hashes](tested-source-manifest.json). Build script's shader-error gate, original visual/gear checks and original-audio import gate passed.

- [Station button/path receipt](final-station-native-station-smoke.json): **26 assertions**, normal flight approach, server unload receipt, six native screens, actual semantic controller-button path for refine/craft/tool fit/engine upgrade/hull purchase/hull equip/paint, sell and buy listing escrow + cancellation, then exact inventory/credits/equipment/loadout/skills/tradeSeq preservation after same-pilot reconnect. Fixture was explicitly seeded **offline** inside the helper-owned temporary database; no production save/test hook/admin API. Seeded Engineering20/resources/10,000cr are test preconditions, not gameplay grants.
- [Flight/dock receipt](final-station-native-docking-smoke.json): **387.534m**,29.061s automation, generations exactly1→2, server-confirmed dock and normal takeoff, **zero rendering errors**; no300s soak claimed for this new build. [Runner exit0](final-station-runner.json).
- [Actual music with real Game state](final-station-native-audio-live-check.json): real flight→server-confirmed looping Docked/Next disabled→takeoff restores interrupted flight track and seek. **No synthetic context override**. Music continues while its controls are hidden behind station overlay.
- [All-five-clips audio check](final-audio-native-audio-smoke.json): real nonzero output-filter samples and advancing playheads,6.954s,16 checks, zero Unity errors. Includes dock/Next/seek, focus/hidden/zero-volume pause/resume, normal playlist, actual WAV end, injected load failure + same-track gesture retry and teardown. This is real decoded AudioSource output to a silent sink, NOT physical speakers. [Runner exit0](final-audio-runner.json).
- [Virtual InputSystem gamepad](final-pad-native-smoke.json): **576.090m**,peak137.848m/s, positive-up throttle, positive-up pitch,A/B lift/descend,L3 boost,X brake all observed in native Command path; same-pilot reconnect,zero rendering errors. **Not physical-device acceptance.**
- [Actual Editor resource check](render-lifetime-result.json): four real rebuild/clear cycles return meshes **30→32→30**, shared ship template survives, view-owned sky/materials restored/released, actual whale material emission0x122033. This is bounded Editor lifecycle evidence, NOT a ten-reconnect runtime leak soak or all whale visual/phase parity.

[Workshop screenshot](station-workshop.png) now has no flight HUD/nameplate/music overlay bleeding through. [Flight deck](station-flight-deck.png), [Exchange after cancellation](station-action-17.png), [takeoff](native-takeoff.png). Visual inspection confirms legible native panels and voxel renderer without pink/error materials in these frames; generic IMGUI styling and missing original illustrations/layout/VFX remain. Snapshots are not pixel-aligned browser parity tests.

## Source/protocol regression coverage

- Real-auth disposable station integration: native1.0/1.1 denial,1.2 allowlist, undocked denial, automatic unload/ledger, invalid/stale quantities/sequence, sell/buy escrow/cancel, **two-account fill and minProceeds rejection/tax**, upgrade/refine validation and same-pilot save recovery. Legacy browser hello gets unchanged shape and identical authoritative profile/credits/inventory/skills/loadout/progression.
- **156 recorded bidirectional synthetic service frames**,90 server frames,1 receipt,11 books/four1.2 clients; exact source hashes and no credential fields verified; C# recorded replay passes. **28** standalone detached-state/sequence/reset/timeout/catalog/invalid-quantity cases pass.
- **1,000** samples from actually executing original JS throttle function match C# throttle/neutral hold; mapping/reset assertions pass. No changed golden baseline to hide a discrepancy.
- Original flight/docking/reverse parity remains **81,600 steps/2,720 checkpoints**; original102-frame/60-input wire recording still passes; **266** adversarial replay/generation/world/spawn assertions; art16hulls/78paints/9engines/6skins,251 appearance cases and448 original gear cases/79materials verified.
- Repository formatting/generated-client check, unit groups, existing native-protocol suite, source-derived13 checks and focused market/mount/save regressions are tracked in validation receipts. Full default browser39-group suite, latency/jitter/loss matrix and hardware/peripheral acceptance have NOT been run for this checkpoint. GitHub CI billing/spending blocker is not a passing check.

## Actual measurements, not a budget pass

[Raw CSV gzip](profile.csv.gz), [summary](profile-summary.json): **1,083 frames** from the final station/audio/capture/reconnect player. i9-13900F, Linux/WSL, llvmpipe,1280×720,VSync1, development Mono, active profiling and screenshots. Short scenario including load/readback stalls; background test/build activity may affect CPU scheduling. No A/B claim or physical GPU acceptance.

| Metric                                          | Actual                                                                                |
| ----------------------------------------------- | ------------------------------------------------------------------------------------- |
| Frame p50/p95/p99                               | **25.125/32.235/88.196ms**; worst2777.829ms startup                                   |
| FrameTiming CPU p50/p95/p99                     | **25.128/32.234/87.310ms**,1079samples                                                |
| Main thread p50/p95/p99                         | **25.121/32.170/87.308ms**,1082samples; includes waits, not busy CPU                  |
| GPU/render-thread time                          | **Unavailable**, not fabricated zero                                                  |
| Unity allocated peak / process working set peak | **99,436,703 /707,121,152bytes**                                                      |
| Player-relative login / first world-ready       | **3.241/4.213s**; reconnect world-ready31.828s; not external cold-start/first-present |
| Software sample→LateUpdate p50/p95/p99          | **.442/1.498/3.741ms**,577samples; NOT input-to-photon                                |
| Physical input latency                          | **Not measured**; real device/display/high-speed capture required                     |

## Failures and remaining work

First station player deliberately stopped after a test query-filter bug: buy escrow posted while viewing sell rows, then the test waited for a hidden buy row. Those transactions were real but the attempt did not complete reconnect and is **not a pass**. Fixed the smoke to switch the actual query side. First screen also exposed HUD labels drawing above service panels; overlay ownership fixed and screenshots/player retested. Original audio support compile/license/backend and build-race failures are retained in its scoped report/output, not relabeled successes. Source tests initially expected old latest minor1 and inline UI throttle clamp; updated fixed1.2 expectations and tested model wiring, preserving authoritative reverse behavior; rerun passes.

Remaining: full original UI/art/HUD/cockpit/livery/whale/VFX/SFX fidelity; damaged→repaired transition; every equipment/recipe/unlock/bait/market expiry/concurrency/transaction-loss boundary; mouse/rebind/settings/physical pad/full text-entry/accessibility; all non-Hub sectors/mining/salvage/fishing/combat/tutorial/matches/social/races; hardware/release/soak/performance/security/recovery matrix. [Full checklist](../../parity/FEATURE-CHECKLIST.md) remains explicitly **NOT COMPLETE**.

Windows build module absent; macOS build/module/hardware unverified. Xbox/PlayStation/Nintendo approval, target choice, NDA SDK/module/license, devkit tests, identity/session integration and certification remain explicit blockers. A Linux player is not console compatibility. No merge/main deployment/live data/store upload is authorized or performed.

## Source backup, runnable package and journal

Code **9ac3bf9ea9b8f40c06e4a13d020502f6c9a4bb1a** is backed up on development branch, [stacked draft PR30](https://github.com/Its-Mr-Y/qub3/pull/30), not merged/deployed. [CI diagnostics](ci-blocked.txt) independently confirm empty job steps and billing/spending annotations for both workflows; CI is NOT passing.

Runnable owner-development output: `PROJECT QUB3/output/native-station-20261212/runnable-linux/QUB3-Native`. Archive **QUB3-Native-Linux-station-9ac3bf9.tar.gz**, **106,286,374bytes**, SHA-256 **b3014389e86ec68001723711000b18ae584f9256bcaa0c2b40ab9cfcb65ef863**. [Build manifest](build-manifest.json) records195 runtime files; extraction independently verified every hash. [Extracted package check](extracted-package-result.json) passed actual virtual-gamepad576.544m flight/reconnect with zero rendering errors. Only Unity executable debug-symbol sidecars omitted; runtime preserved. This is a private development artifact with debugging/profiling, not a shipping/store release. `RUN-LINUX.md` beside the archive gives exact local-server/build/launch/controls instructions. No Windows binary is claimed.

Substantive work deposited/read-back verified in shared QUB3 agent journal: **2026-12-12-native-station-services-01**, [receipt](journal-receipt.json). No live game service/player data was accessed or altered to write the journal. Follow-on sector integration task is prepared in `native/NEXT-SECTORS-TASK.md` from source9ac3bf9, explicitly not a claim that those features are implemented.
