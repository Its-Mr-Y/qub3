# Native Linux Hub docking continuation — December 12, 2026 UTC

**Partial native port, not full live-game parity.** Development code **a97896d15f92f088281cf5501fb7b6e045127f76**, branch `dev/native-hub-docking-20261211`, [stacked draft PR #29](https://github.com/Its-Mr-Y/qub3/pull/29), based on visual draft #28 / initial native #27. Reviewed main was refetched and remains **2b67c77bc6be24b82cf0e39433f7974e25cbb277**. No main merge, production service/data change, deployment or store upload.

## What now runs

A real Unity **6000.0.62f1 Linux x64 Mono development player** signs in through the unchanged Node account API, enters Hub, renders the original voxel ship/station/sky/traffic, flies, lowers original landing gear, lands under the existing server rules, waits for server confirmation, lifts off and reconnects to the same pilot. Rendering, controls, UI and placeholder engine audio run in native C#/Unity, not Electron/WebGL. Node owns flight validation, docking/repair/cargo, stats/accounts/progression and persistence.

- Protocol **1.1** advertises `hub-docking`; **1.0** remains gear-up; existing browser shapes/coercion remain unchanged. Gear/park reconcile with accepted server state; predicted contact alone cannot authorize UI. Unported station transaction operations are still blocked.
- Landing gear preserves original browser geometry/material data for **448 hull/skin/damage shapes** and **79 factory/paint choices**, with source extension rate. Keyboard **G**, pad east/B; native controls now reach the real unchanged reverse throttle **-0.45**. Physical peripherals are not accepted yet.
- Source-faithful docking prediction includes speed/alignment/deck bounds, leveling/settling, special deck contact, engines-off release and takeoff impulse. No HP, cargo, credits or rewards are produced in C#.
- Directional shadow casting/receiving restores the ship's deck shadow. The first shadow version showed deck acne; bias correction removed the visible pattern in the inspected frame. Native shadow edges remain harder than the browser reference, and full graphics parity is not claimed.
- A real slower-render acceptance exposed socket continuation starvation on Unity's synchronization context. `Session.Run` now dispatches transport independently, with generation-tagged frames. Unpumped-context and actual slow-player tests pass. Unexpected reconnects now fail acceptance rather than being hidden by recovery.
- Reviewed peer findings were independently reproduced/adapted: orphan/post-end world chunks, negative ack mutation, malformed event fail-open, unsafe native sequence/version/flag/boost coercion, and native spawn counter reset. Initial stale patches that reversed the lead generation changes were **not** applied.

## Executed checks

| Check | Actual result |
|---|---|
| Required pre-commit hook / repository check | PASS; [receipt](check.txt); generated browser assets unchanged |
| Isolated Node unit groups | PASS **146 unit tests** plus creature-art, physics and world-routes; [results](unit-results.json) |
| Isolated real-auth native protocol | PASS normal-input docking/settle/takeoff, 1.0/1.1 mask, same pilot/progression, stale/spoof rejection, legacy and logout; TESTHOOK off; [receipt](protocol.txt), [results](protocol-results.json) |
| Actual-browser prediction replay | PASS **81,600 steps / 2,720 checkpoints**: original 8,400 flight + 72,600 docking + new 600 maximum-reverse; [docking](docking-parity.txt), [flight](flight-regression.txt), [reverse](reverse-limit.txt). Dock/max-reverse position error 0; original flight tolerance/errors remain recorded |
| Original recorded 1.0 session | PASS **102 server frames / 60 inputs / ack 60**, unchanged fixture; [receipt](recorded-v1.0.txt) |
| C# defensive/property tests | PASS **266 assertions**; [receipt](adversarial.txt); includes source-derived respawn state, not real death/respawn gameplay acceptance |
| Native source-extracted input/spawn tests | PASS **12 tests**; reducer separate synthetic test also passes; [receipt](source-contracts.txt) |
| Source/asset provenance | PASS source hashes, real original-art binary references, 448 gear re-exports, 251 geometry/color cases; no fixture replacement to conceal failures |
| C# no-pump synchronization context | PASS real local sign-in/flight/reconnect, zero transport posts to the unpumped context; [receipt](thread-context-transport.txt), not rendering evidence |
| Real Unity build | PASS original hull/reference/448 gear transforms, zero shader compiler errors; [build receipt](build-check.txt) |
| Final real graphical Linux docking soak | PASS **300 seconds secured**, then authoritative takeoff and same-pilot reconnect; **392.669 m** approach, **314.727 s** automated scenario, exactly generation **1 → 2**, **zero rendering errors**, maximum settled height deviation **0.04043 m**; [receipt](native-docking-smoke.json) |

Every game test uses synthetic local accounts and disposable data. No live account/store was copied. Failing pre-fix controls are retained: [negative ack](ack-negative-control.txt), [native input](input-negative-control.txt), [low-fps pre-transport-fix player](negative-low-fps-acceptance.json). An earlier test paused commands while waiting for settling and failed; normal fixed inputs must continue, as in both current clients. One combined .NET shell check timed out after completing parity/adversarial checks; recorded replay was rerun directly and passed. A Unity YAML empty-layer parse failure was corrected with explicit empty strings; a shadow compile failure was fixed and builds now explicitly reject shader compiler errors even if Unity reports player-build success. These failed attempts are not counted as passed acceptance.

## Actual final native profile

[Raw CSV, gzip](profile.csv.gz), [summary](profile-summary.json). **10,307 frames**, 1280×720 window, VSync 1, OpenGLCore, Linux/WSL X11, i9-13900F, **llvmpipe LLVM 20.1.2 software renderer**, Mono development/profile build. Includes approach, 300-second dock and reconnect/load work. Development debugger/profiler support is enabled; this is not a shipping release.

| Measurement | Observed final shadow-enabled result |
|---|---|
| Frame interval p50 / p95 / p99 | **29.846 / 37.953 / 43.975 ms**; max **2644.600 ms** including startup/load |
| FrameTiming CPU p50 / p95 / p99 | **29.846 / 37.945 / 43.889 ms**, 10,303 samples |
| Main Thread recorder p50 / p95 / p99 | **29.843 / 37.943 / 43.886 ms**, 10,306 samples; includes waits, not isolated useful CPU work |
| GPU / render-thread time | **Unavailable (NA)**; software raster work is not hardware GPU time |
| Unity allocated / process working-set peak | **104,391,169 / 725,524,480 B** (~99.6 / 691.9 MiB); not VRAM |
| Player-relative sign-in / world-ready | **3.014 / 4.377 s**; reconnect world-ready **317.373 s**; not calibrated cold process-start-to-first-present distributions |
| Input latency | **Physical input-to-photon not measured**. Dock approach uses normal commands, gear uses virtual G; this soak's software input-sample metric is NA. Separate extracted-package W/boost/brake capture is documented below |

**No hardware performance budget is accepted as met.** Shadows increased llvmpipe rendering cost materially: [pre-shadow 300-second capture](pre-shadow-soak-summary.json), 23,880 frames, had p50/p95/p99 **12.515 / 18.349 / 22.379 ms**. That earlier build also predates later safety/transport fixes; this is not an isolated A/B benchmark. Final frame times are measured, not inferred from core-checker speed. Real GPU/release-like builds, repeated reconnect/leak tests, crowded/combat/fishing scenes, external cold/warm load distributions, physical input/audio and 50/100/200 ms jitter/loss acceptance remain outstanding.

## Visual comparison

- [Final native dock](native-docked.png), [takeoff](native-takeoff.png), [authoritative/predicted capture state](docked-state.json).
- [Valid controlled browser dock](browser-controlled-docked.png), [capture state](browser-controlled-state.json), [local debug capture procedure](browser-capture-reference.cjs). Only a separately staged disposable browser build exposed debug hooks; repository generated browser files were not changed. Browser reception was disabled and presentation pose pinned for this renderer reference. **It is not browser server-docking evidence, a live screenshot or pixel-aligned parity.** The initial premature blank capture was rejected; the retained image followed loading and 91 confirmed render calls with no page exceptions/context loss.
- Both source basic mode and native show the very dark lower tower and flat blue deck. Those are not independently evidence of a Unity-only material bug. The real missing native contact shadow was corrected. Camera/pose/time and internal browser render resolution differ (browser adaptive low resolution versus native full window); no pixel metric is claimed.
- Still incomplete: full browser HUD/radar/reticle/cargo/boost/skills/routes/tutorial/screens, cockpit shell, mechanic animation, enhanced finish/reflection/bloom/VFX/trails/liveries/whale articulation/emissive fidelity, original soundtrack/SFX, label/bracket/visibility policy and native service interactions.

## Package, compatibility and remaining work

Runnable Linux build handoff: `C:/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/native-docking-20261212/`, archive `QUB3-Native-Linux-docking-a97896d.tar.gz`, extracted `runnable-linux/QUB3-Native`, SHA-256 and runtime-file build manifest included. Source commit a97896d; standalone debug symbols omitted, runtime files retained. Loopback only; use the disposable helper and README instructions. Extracted-package flight acceptance is added in the follow-up below.

**Windows build support is absent** from this installed Linux Editor. No Windows game build is claimed. macOS build module/hardware is unverified. **Xbox, PlayStation and Nintendo** separately require owner/platform approval, exact targets, NDA SDK and Unity module/license, identity/session/commerce policies, devkits, hardware profiling/testing and certification. Desktop builds do not establish console compatibility.

[Full feature checklist](../../parity/FEATURE-CHECKLIST.md) remains incomplete: station/economy/cargo/repair flows, other sectors/traversal, combat/skills/death/respawn, fishing/collection, tutorial/progression/races/social/ranked, complete UI/audio/VFX, hardware and publishing. Peer fishing/station/music models and rendering/lifecycle proposals are review inputs, not silently integrated or counted as playable features. No live data migration or production enablement is authorized.

Hosted CI on #29 **failed before any step ran**, due to the verified repository billing/spending restriction: [annotation and empty steps](ci-blocked.txt). Local passing tests do not make hosted CI green. Do not merge, deploy or bypass that gate.

## Extracted archive acceptance — completed

The **actual extracted tar archive** passed ordinary native virtual-keyboard W/boost/brake flight and same-pilot reconnect: **608.558 m**, peak **137.850 m/s**, zero rendering errors; [acceptance](package-acceptance.json). It uses the same a97896d code/runtime files as the soak. [Separate short profile](package-profile-summary.json), [CSV gzip](package-profile.csv.gz), 381 frames: software input sample → LateUpdate p50 **0.339 ms**, p95 **0.474 ms** (282 samples). This is **not physical input-to-photon latency**. The short flight's frame interval p50/p95/p99 **23.724 / 30.167 / 131.476 ms** includes load/reconnect and is a different scene/time distribution from the 300-second dock soak.
