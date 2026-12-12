# Native flight-input checkpoint — bounded, full game parity incomplete

Development branch `dev/native-flight-input-20261212`, stacked on sector checkpoint
`54448c63abb51796525670eb8adc870f19cab6fb`. Reviewed main refreshed December12
remains `2b67c77bc6be24b82cf0e39433f7974e25cbb277`. Source `ec8293524a82a9e24c89879e30cf60aa7c273573`, required hook PASS and backed up on [draftPR35](https://github.com/Its-Mr-Y/qub3/pull/35). Evidence is a separate follow-up commit; runnable package is listed below.
No main merge, deployment, live account/save change or store upload occurred.

## What changed

Native mouse/controller commands now follow the original browser no-target lane:
raw InputSystem sticks, .15/exponent1.5 radial mapping followed by the SECOND .05
cursor deadzone, default sensitivity1, correct yaw/Y conversion, viewport cursor
ownership, keyboard OR/additive controls, arrows reserved for UI, and original
ordered wheel throttle steps. Host death/world-ready/risk/overlay/focus/account
and sticky engine-off policies are preserved. Node/protocol/browser/physics/
accounts/Core Game and Session are byte-unchanged, verified by source hashes.
Default native protocol remains1.2; original sectors explicitly opt into1.3.

The native HUD now draws the source-radius steering ring/cursor/line and places
skills ABOVE weapons/shield with an8px gap; safe Hub hides the weapon row.
Images are actual native frames, not a browser render, mockup or pixel-aligned
browser parity test. Voxel ships/station/asteroids remain original-source meshes.
Full HUD, target assist, weapon/skill actions and rendering/material parity are
not claimed. Detailed contract: `native/parity/FLIGHT-INPUT-CONTRACT.md`.

## Actual failures found and corrected

1. Unity `ReadValue()` inserts an extra stick deadzone before both source stages.
   Native now uses `ReadUnprocessedValue()`; actual Editor moderate-axis control
   and player device path distinguish the incorrect processed result.
2. First actual player FAILED after10 phases: ten queued wheel events were merged
   BEFORE InputSystem.onEvent, producing throttle.1 instead of1. Adapter now owns
   disableRedundantEventsMerging for its attached lifetime and restores policy on
   teardown. Actual Editor old-behavior negative control and corrected ordered
   10-event/opposite-at-clamp checks passed. High-rate physical-device CPU cost
   remains a profiling requirement, not certified by virtual events.
3. Independent review reproduced loss of the65th event in the original64-slot
   buffer. Replaced it with constant-memory ordered clamped-translation composition:
   at most two throttle writes per frame and no event-list replay. Source parity
   tolerance1e-12, not bitwise arbitrary IEEE-754 sequence identity. Actual Editor
   controls at BOTH bounds and final16-phase real player require the65th opposite
   event survive (.9/-.35). Worker Editor proposal had reversed Unity scroll signs;
   lead corrected those source expectations BEFORE real Editor execution, without
   relaxing the numeric assertions. Portable17 bursts/400,791 events, including
   200,000 in one burst, preserve original hold/NaN/reset behavior. 200,000 Record
   calls allocated0 bytes in the isolated .NET test (not app-wide zero-GC evidence).
4. One supplemental checker script invoked EngineChecks without its required CSV
   argument and failed; corrected final2 script passed account/negative/logout,
   engine/settings and live transport. The failed invocation is retained.
5. Build3 succeeded but Unity's optional Analytics.IBP build-report parser threw
   on a trace duration-to-Int64 conversion after player creation; Editor exited
   successfully. This is not hidden as a clean tool log; genuine build/player
   receipts are separate. Final Build4 success/gates are recorded separately.
6. A redundant final protocol rerun was stopped by an undersized20s shell timeout;
   the first detached retry refused the stale owned lock. Confirmed its exact PID
   had exited, removed only that owned lock, retained the interrupted run, and
   reran detached. No source guard or test threshold changed.

## Real Linux acceptance

Unity6000.0.62f1, Linux Mono Development. Original audio/font/art/cockpit/eight
sector validators and shader gate retained; new raw-stick/wheel Editor checks
actually executed. Genuine C#9/netstandard2.1 reference compilation is separate:
final60 runtime/172 references,60/218 Editor context,19 Editor/254 references PASS.

Build3 (pre-final burst composer): all seven Hub players PASS; normal
Hub→Haven→Hub route FIRST plus separately labeled late Haven disconnect→Hub
probe PASS176.711246292s/17,969.9828389m/same pilot/exact scoped profile/0errors,
runner exit0. Five-minute cockpit request PASS310.454183462s automation,
618.772236129m/137.828133321m/s, original124 meshes and five bound/nonblank
projected textures, same-pilot reconnect/0errors. All446 Unity inputs frozen and
read back byte-unchanged. This300s soak is explicitly Build3, NOT final Build4.

Final Build4 (composer + two65th-event helper phases): final16-phase actual
InputSystem Mouse/Keyboard/Gamepad→NativeApp.LastCommand→positive server ACK PASS;
settings236, pad defaults6, account forms/HTTP400/secret clear, engine callback13

- independent soundtrack, collection36/economy/docking/takeoff/reconnect, and
  short cockpit124+5textures PASS with clean runner exits. Final Haven ordinary roundtrip plus separate late-Haven recovery probe
  PASS175.743412579s/18,000.66291744m/same pilot/exact scoped profile/0errors, runner0.
  All448 Unity inputs frozen before these eight final players and read back unchanged.
  Only AFTER all players,10 empty-YAML-value whitespace-only metadata files were
  normalized; hashes/rule attached. No executable source or list/layer rewrite.

Portable regression receipts include645 pinned executed-browser flight rows,
1000 original throttle cases,23 ordered wheel cases,17 burst cases/400,791 events,
81,600 movement steps/2,720 checkpoints, original102-frame/60-input replay,
270 adversarial checks,28 station +90 recorded station frames,16+8 readouts,
18 LocalAlive cases,146 isolated Node unit cases plus creature/physics/world-route
groups. Actual accounts.js/cookie/disposed-logout and C# HTTP live240 commands/
178.655205869m/8 ships37 bodies/same pilot/0 caller SynchronizationContext posts
passed; no production accounts were used. Node native1.0–1.3 regressions remain.

## Actual native profile, not hardware acceptance

Ubuntu24.04/Linux6.18, i9-13900F,1280×720/VSync1/OpenGLCore,
**llvmpipe LLVM20.1.2 software renderer**. Instrumented Development/Mono captures;
workers/peer compilation overlapped CPU. Not uncontended, controlled A/B,
release-like or an accepted hardware budget. CPU/main durations include waits;
GPU/render-thread timing unavailable, not zero. Raw CSV/gzip and reducer included.

| Capture             | Frames | Frame p50/p95/p99 ms    | CPU p50/p95/p99 ms      | Main p50/p95/p99 ms     | Peak Unity allocated / process working set B |
| ------------------- | -----: | ----------------------- | ----------------------- | ----------------------- | -------------------------------------------- |
| Build3 Haven        |  10113 | 18.0753/24.1921/31.3544 | 18.0752/24.1643/31.3048 | 18.0729/24.1807/31.3029 | 123897931/1059852288                         |
| Final Build4 Haven  |  10733 | 17.2118/22.3773/27.9915 | 17.2111/22.3708/27.9876 | 17.2090/22.3704/27.9855 | 124129478/1003954176                         |
| Build3 cockpit soak |  10967 | 28.0426/36.0183/43.1280 | 28.0441/36.0141/43.0897 | 28.0391/36.0118/43.0880 | 111532441/857268224                          |

Startup-inclusive maximum frame intervals3197.239/3296.463ms; CPU maxima
1301.2536/1270.2405ms. Not a leak-free proof. Build3 virtual pad341 software
sample→LateUpdate observations p50/p95/p99=.4191/1.3921/3.1006ms,max11.4192ms;
NOT physical input-to-photon, simulation acceptance, network or presentation latency.

New opt-in richer sector telemetry actually captured all seven world epochs,
zero dropped records. Haven download1938.635/1990.742ms; network-complete→mesh-ready
2213.091/1627.205ms; explicit transition→mesh-ready4152.334/3618.484ms.
Hub transition→mesh-ready365.981–479.390ms across initial/recovery epochs.
These are internal explicit-hook intervals, NOT external cold first-present,
reconnect wall-time or physical interactivity. Raw source fingerprint was not
supplied; external build/source-freeze receipts identify this tested source.
Historical NativeMetrics `world_ready_s` is STILL full network receipt/meshes
scheduled, not full visual-ready; do not relabel it as loading completion.

## Visual inspection and remaining work

Actual mouse/pad screenshots show cursor at the expected relative positions and
preserved source voxel geometry. Actual Haven screenshot confirms skills above
weapon/shield without overlap. Still-visible defects: far traffic names clutter
Hub, actor team/damage/visibility work not integrated, skill/weapon cards remain
Unavailable, forward reticle/target/heat/locks/radar/cargo/UI and materials,
lighting/bloom/finish/whale motion/VFX remain incomplete. No full screenshot
parity acceptance or pixel-level browser comparison is inferred.

Parallel actor/combat/death/skills/fishing implementations are output-only
candidates until separately reviewed, imported, built and player-tested. Current
Rim preservation roundtrip remains unaccepted after original NPC deaths in the
prior sector checkpoint; these controls do not grant invulnerability, suppress AI,
change damage, or turn a failed roundtrip into a pass. Full mining/fishing,
weapons/skills, multiplayer/ranked/social/tutorial/UI/audio/hardware parity remains.

Windows build module absent; macOS unverified. Xbox, PlayStation and selected
Nintendo target require approval/NDA SDK/Unity module/license/devkit/hardware,
identity/suspend/storage/crossplay policies and certification. Desktop success
is not console compatibility. Development debugger/loopback fixture package is
not a shipping release/security/store artifact. No main merge/deploy/live data
or store submission is authorized.

## Package, backup, journal and CI

Runnable `output/native-flight-input-20261212/runnable-linux/QUB3-Native`. Archive `QUB3-Native-Linux-input-ec82935.tar.gz`, **149166496B**, SHA256 `9d4243307d4399187896fe6a5fd743b2fc3b90d9c74b98fe2b5ed889ee92531b`;197 runtime files, only `*_s.debug` omitted and both OFL licenses included. Original/copied/independently extracted hashes are checked; actual independently extracted player passed16 InputSystem phases+ACK and all6 virtual-pad controls/same-pilot reconnect with clean exits0; actual C#HTTP240-command reconnect also passed. All448 source inputs still match the frozen build, accounting ONLY for10 approved metadata-whitespace normalizations. Full runbook is `RUN-LINUX.md` beside the archive.

Actual CI35 runs48958444231 and48958444182: all10 jobs have0 steps, every check annotation says recent payment/spending limit prevented startup. These checks are BLOCKED/not green; local results are not CI success. Nothing is merged or deployed. Shared journal receipt is included after deposit/readback below.

Shared journal `2026-12-12-native-flight-input-01` SAVED/read back2026-12-12T09:38:51.197Z, SHA256 `89995fae2574ca0998801f3dcbbc590d6411696d57cbc982cc1ff3a857913b97`. Evidence commit follows the already backed-up source; no deployment occurred.
