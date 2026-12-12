# Native combat checkpoint — full QUB3 parity remains incomplete

Source **18bc28740cd882668e3634221e406bf7b9160c10**, development branch
`dev/native-combat-20261212`, [draft PR37](https://github.com/Its-Mr-Y/qub3/pull/37),
stacked on actor evidence `f044b63` / PR36. Reviewed `origin/main` freshly fetched
again remains **2b67c77bc6be24b82cf0e39433f7974e25cbb277**. Required staged hook and
local source check passed. No merge/main change, deployment, game service/player
data change, release/store upload or console build occurred.

## Implemented

- Explicit1.4 `combat-fire` plus `sector-travel`; defaults remain1.2/sector1.3.
  Only validated minor4 admits original primary/secondary bits1|2; skill/tool
  bits remain blocked. Legacy browser and older native masks stay unchanged.
  Native4 target intent is a nonnegative safe integer; invalid input cannot
  overwrite it. Current no-target lane explicitly sends0; no invented lock.
- Mouse0/Mouse2 and RT/LT strictly>.35 feed normal admitted commands. Same-frame
  overlay/focus/readiness/death guards stay in place. Command9-column non-fire
  encoding remains; fire adds original clock and separate per-slot aim vectors.
- Source-derived monotonic-offset clock reproduces browser fast-up/.02-down
  smoothing and rounded serverNow-130 shot time. Node retains original rewind
  limits, input budgets, gun cooldown/heat/aim/hit/damage and persistence rules.
  No Rigidbody or Unity networking authority replaces Node/shared physics.
- Received `f`/`bz` pool512 projectiles/128 beams with original weapon/mount
  styles and bounded visual homing. One shared mesh/five instanced materials;
  no per-shot GameObjects. Original common-center beam endpoint preserved.
  Own server-confirmed shots render too; speculative own anticipation missing.
- Accepted `m.w` telemetry supplies heat/hot/cooldown/sides; atomic validation
  preserves valid source crossings without locally ticking weapon authority.
  Server snapshot countdown/death feed/overlay never invents respawn requests.
  Pool/readout/death resets preserve generation/world/MID/spawn/dead guards.
- Eleven account/store/shared/browser/input files compare byte-identical to
  parent. Narrow Node changes only negotiate/mask/validate target intent;
  authoritative combat algorithms and existing player formats unchanged.
  Existing modern versioned .NET WebSocket stack is not legacy Unity networking;
  FishNet/Photon/NGO, console transports and third-party anti-cheat not installed.

## Actual Linux acceptance

Pinned Unity6000.0.62f1 Linux Mono **Development build2** succeeded. Real Editor
CombatAdditive shader/import/build gate and16 constructor/double-dispose cycles
passed (one mesh/five materials released), as did the existing font/voxel/art/
actor/cockpit/sector/input gates. Genuine C#9/netstandard2.1 compile passed
**68 Runtime/172 references,68 Editor-context Runtime/218,21 Editor tools/254**.
Compilation/resource disposal is not a GPU visual-fidelity test.

New disposable localhost fixture seeds **only synthetic owned laser/kinetic
loadout offline before boot**. Actual normal authentication, HP, AI, protection,
physics, fire/hit/cooldown outcomes remain on. No teleport/testkill/invulnerability.

Actual graphical player **PASS51.210838151s,3,858.259684779m**:
15 virtual InputSystem phases (mouse releases, trigger .34/.36 boundaries,
menu-open/held/close frame) → real host fire command/server ACK → ordinary
Hub→Drift gate/new MID → actual received own server laser `bz` and kinetic `f`
→ ACK → normal same-pilot reconnect, new generation, old combat pools cleared.
Zero recorded Unity errors; external runner exit0. **No damage/death tested.**
The trace assertion is accepted parsed server events/counters, not raw packet
capture or proof of a hit. A server input ACK alone is not a shot/hit.

Seven further actual Hub players passed: input16 phases/ACK, settings236,
virtual-pad/reconnect, native account forms/real HTTP validation/secret clear,
engine13 callback PCM/independent music, collection36/economy/dock/takeoff,
cockpit124 meshes/five render textures. These are not new physical-device,
five-minute-soak, all-recipes or Haven/Rim-route acceptance tests.

All **471 Unity inputs** froze before the eight players and read back unchanged.
Only after all stopped, ten existing metadata/settings files had trailing empty
YAML whitespace normalized, with exact before/after receipts. Real GraphicsSettings
change deliberately retains the new shader. Independent197-runtime-file archive
extraction matched every original/copied/extracted hash and both OFL licenses.
Extracted player again passed actual combat (52.211072712s/3,897.763290159m) and
separate fresh-Hub pad/reconnect; source readback allows only those ten recorded
whitespace changes. [Runnable instructions](RUN-LINUX.md).

Two actual Drift frames were inspected: original voxel ship/asteroids/source
panorama render without obvious pink/missing geometry. Skill placeholders,
distant labels and missing target HUD remain visible defects. Different live
snapshot times, not pixel-aligned references; no completed laser brightness,
beam geometry, material/bloom or projectile perceptual acceptance is inferred.

## Local regression evidence

- Existing immutable movement/docking/reverse fixtures: **81,600 steps/2,720
  checkpoints**, recorded server session and station wire replay;270 adversarial,
  18 actual local-alive, station/HUD/cockpit/input/ordered-wheel checks passed.
  Input645 source rows, wheel17 bursts/400,791 events and16 actor/187 Core
  actor checks retain their original source fixtures.
- New portable project compiles actual Core: **220 assertions** (83 combat,
  35 death,29 fire,13 clock,20 received-frame/reset,40 weapon telemetry/intent).
  Immutable source-executed weapon/clock/death and32 mount-slot geometry checks;
  34 pins verify before/after, no automatic golden regeneration. Not socket,
  whole-browser, real death or Unity draw tests.
- Five source-executed real Node input/target/mask/metadata tests passed, plus
  actual authenticated protocol1.0–1.4/default/sector/legacy coexistence suite
  and all five standard unit/creature/physics/world-route groups. Native1.4 ACK
  is explicitly distinguished from actual gameplay emissions above.
- CI is **not green**. Runs48963567166/48963567174 report10 failed jobs,
  **zero executed steps**, with actual first-job annotation: account payments
  failed or spending limit must increase. New portable checks are wired, not
  claimed executed in CI. Owner account/billing action is a blocker.

Private raw auth/server/player logs stay outside Git. Curated JSON/performance
and screenshots exclude credentials; external evidence hashes link raw output.

## Real build profiling — not hardware performance acceptance

Actual1280×720 OpenGLCore, VSync1, Linux6.18/Ubuntu24.04/i9-13900F,
**llvmpipeLLVM20.1.2 software GPU**, Mono Development. Concurrent agents/shared
CPU/capture instrumentation add contention/overhead. No controlled A/B or budget
pass. CPU/main values include waits/scheduling, not isolated useful CPU work.
GPU and render-thread time are unavailable, not zero.

| Capture                         | Frames | Frame p50/p95/p99 ms      | CPU p50/p95/p99 ms        | Main p50/p95/p99 ms       | Peak Unity allocated / process working set |
| ------------------------------- | -----: | ------------------------- | ------------------------- | ------------------------- | ------------------------------------------ |
| Hub→Drift, firing, reconnect    |   3827 | 15.3822 /25.5042 /36.3711 | 15.3783 /25.3298 /36.1149 | 15.3768 /25.4615 /36.1394 | 130,812,001 /1,073,307,648 bytes           |
| Fresh Hub virtual pad/reconnect |    703 | 15.1569 /26.6219 /40.9108 | 15.0668 /26.6220 /40.9113 | 15.0905 /26.5470 /36.5328 | 106,925,842 /772,612,096 bytes             |

Maximum startup frame3,314.629ms across these captures. First soft input sample→
LateUpdate metrics for combat include smoke scheduling/overlay gating:148 samples,
p50/p95/p99 **5.9358/14.2361/17.5011ms**, max94.6776. Pad352 samples
**.6481/1.7018/4.9499ms**, max10.1941. These are **not physical input latency,
input-to-photon, server roundtrip or present timing**.

Three rich world epochs, zero dropped records: initial Hub transition→meshes
466.9474ms. Drift arrival download3431.9048ms + mesh2955.0634ms = transition→
meshes6387.5284ms; recovered Drift download3202.1841ms + mesh2229.5808ms =
5432.1132ms. Internal completion hooks, not external cold launch/first present/
interactive latency. CSV historical `world_ready_s` means network complete and
mesh scheduling, not all geometry ready. Caller fingerprint is null; external
source freeze/build/package hashes provide provenance instead. Raw compressed
profiles and reductions are included; no leak-free/app-zero-GC claim.

## Failures retained and work remaining

Build1 failed an old synthetic actor-alive fixture still using14 rather than the
original22 snapshot columns after countdown parsing; only fixture shape fixed,
not a relaxed death guard. Earlier core regression hit the same stale fixture;
corrected18 gates and full rerun passed. First unit run failed one stale MAXminor3
assert; intentional4 capability tests and all groups passed afterward. Interrupted
shell validation was rerun detached; one stale zero-byte own-worktree Git lock was
removed only after confirming no Linux/Windows Git writer. Generated bin/obj were
caught in the unpublished first commit, removed from index without deleting work,
ignored and re-hooked before the final backed-up18bc287 source. No tests/fixtures
or failures were disguised as successful runs.

Still incomplete: target selection/lead/lock and remote velocity/server-time
sampling, skills, all-weapon/hit/death/automatic respawn real gameplay tests,
projected weapon instruments, turret/impact/debris/enhanced VFX, weapon/fishing/UI
SFX, mining/fishing, full menus/social/tutorial/practice/ranked/parties/economy
edge cases, shipping security/session/update packaging and exhaustive parity.
[Full checklist](../../parity/FEATURE-CHECKLIST.md) remains open. Reviewed future
worker output is not integrated/runtime acceptance.

Windows module is absent, so no playable Windows Unity build can be produced
here. macOS/Linux release-like/hardware matrices remain open. Xbox/PlayStation/
Nintendo each explicitly need approval, exact hardware target, NDA SDK/module/
license, devkit identity/session/suspend tests and certification. No desktop build
proves console compatibility. No merge/deploy/store/live-data action authorized.
