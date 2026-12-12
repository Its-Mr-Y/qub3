# Native remote-flight checkpoint — December 12, 2026

**Partial development preview, not full QUB3 parity.** Source
`2d9a30a6078f39136ef781eba8f39607e7e59382`, development branch
`dev/native-remote-flight-20261212`, [draft PR40](https://github.com/Its-Mr-Y/qub3/pull/40)
stacked on skill-flight draft39. Required source commit hook passed. Reviewed
main was refreshed read-only and remains `2b67c77bc6be24b82cf0e39433f7974e25cbb277`.
No main merge, deployment, live account/save change or store upload occurred.

## Implemented

- Final reviewed source-time remote P/Q/V interpolation/extrapolation and actual
  Three r187 quaternion arithmetic. Original16-sample native bound retained.
- Unrounded existing server-clock getter; rounded shot history unchanged.
  Unknown latest time/V/typed flags cannot expose stale known motion.
- Current connected/playing/ready generation/world/MID/spawn/actor identity and
  latest alive/Hidden gates. WorldView remote geometry and labels now consume
  these sampled poses instead of the receipt-time legacy pose.
- After-Pump/before-Step owner-frame capture; copied prior-frame remote owner
  positions rebound before **every** forward and pending replay command. No
  origin fallback, authority move, protocol extension or new estimator.
- Real Editor fixtures admit recorded-shaped info/snapshots through Core while
  retaining geometry, life, visibility, resource-lifetime and layer assertions.
- Passive, development-only same-Draw-time transform observer, independent of
  the existing combat smoke's flight, fire, ACK, reconnect and quit ownership.

[Runtime ordering and conservative unknown-data differences](../../parity/REMOTE-MOTION-CONTRACT.md).
Snapshot rows still have no per-row MID/spawn provenance; local scope tracking
must not be sold as protection against every stale same-socket snapshot.

## Actual native acceptance

Real Unity6000.0.62f1 Linux Mono **Development build2**, not Editor screenshots or
browser rendering. All489 Unity source/package/settings inputs were frozen and
read back unchanged across the ten serial player runs. Only afterward, ten known
Editor-generated trailing-whitespace differences were normalized to exact HEAD
metadata bytes; no asset logic changed. Receipts:
[source readback](source-readback2.json), [normalization](metadata-normalization.json).

| Check                                 | Actual result                                                                                                                                                                                               |
| ------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Ordinary combat / same-pilot recovery | Hub→Drift using normal host inputs;52.162965442s /3928.332311064m;15 mouse/trigger phases, server-confirmed own laser/kinetic, ACK and reconnect PASS                                                       |
| Remote actor transforms               | 14,537 comparisons across174 distinct Drift frames;IDs2–6; maximum position0m / quaternion-direction0° error;zero failures                                                                                  |
| Observed sampler paths / hiding       | Interpolation and extrapolation observed;11 latest-Hidden checks. Early clamp, latest dead and latest unknown were **not observed** in this player scenario                                                 |
| Seven Hub regressions                 | Free-flight16 phases, settings236 assertions, controller-event movement/reconnect, account HTTP/UI, engine13 real callback probes, collection36 species+9 junk, cockpit124 meshes/five render textures PASS |
| Haven                                 | Ordinary two-leg roundtrip/two recoveries plus separately labeled Haven recovery probe PASS;175.679985665s /17951.480775930m; no rendering errors                                                           |
| Skill preservation                    | Fresh Breacher fixture: real virtual F/R/C, positive received timers and before-ACK local Ram, pre-reconnect ACK98 ≥ last skill sequence72, normal same-pilot recovery PASS6.240701955s                     |

[Actual passive remote receipt](remote-render.json) retains sampled server time,
velocity, scope, branch and transform errors, not just a boolean. Numeric tolerances
remain0.20m/0.20°. It counts **remote actors**, not NPC classification inferred
from `npc:null`: the original server uses that value for ordinary AI too.

The actual captured [Drift frame](drift-kinetic.png) was inspected: original voxel
hull/asteroids/panorama, no obvious missing-material pink. HUD/label clutter,
material/lighting/effect details and interface fidelity remain unfinished. This
is not a pixel-aligned browser comparison, occlusion proof or complete visuals.

## Source and Editor checks

- Source-executed immutable browser `interp`/owner lookup/`applyCmd` with actual
  shared rules and Three:15 recorded interpolation cases and five eligible-owner
  movement/replay outcomes.291 actual installed-Core assertions, C#9/netstandard2.1
  and net8.0; no copied Core implementation. Additional48 integration and76 owner
  checks passed. Six old skill-flight frames lacking eligible scoped owner
  snapshots remain explicitly blocked, not retroactively accepted.
- Existing81,600 movement/docking/reverse steps,2,720 checkpoints,270 adversarial,
  recorded protocol/current station, HUD/cockpit/input/wheel, skills33, fit40,
  skill-flight442+6blocked, Combat220, alive18 and actor187/16source cases passed.
  Real-auth1.0–1.5 plus browser/legacy, unit and source checks passed locally.
- Actual Editor: all14 actor mesh cases/zero skips, five semantic negatives,
  real WorldView current-death/cloak checks,16 scene cycles, far origin, original
  cockpit124/five textures/layers28+29, and raw-quaternion/wrong-direction
  observer comparison negatives passed. [Preflight lines](editor-preflights.log.txt).
- Genuine managed-reference serial compile:76 Runtime/172 references,76
  Editor-context/218,22 Editor tools/254; all passed, inputs unchanged.
  [Compile receipt](genuine-compile-summary.json). This is separate from the real build.

## Failures retained and corrected

The first actual combat player itself passed51.601719859s, but its new observer
failed: Quaternion.Angle assumes unit inputs while wire q4 rounding need not be
unit, and `npc:null` was wrongly treated as no ordinary remote AI. Zero position
error but maximum1.308635592° false rotation error/1,442 failures were retained.
Only observer expectations/classification changed; **no gameplay or tolerance
relaxation**. Actual Editor now proves the old raw-magnitude comparison fails and
an actual2° wrong direction still fails; rebuilt player passes.

A concurrent-Editor managed compile had all three compiles pass but correctly
failed its unchanged-reference fingerprint: Editor rewrote two `.rsp` files.
Serial compilation after Editor exit passed unchanged. Expected five native
Combat source pins were reviewed/revised after integration; all original JS,
server/protocol and unaffected native pins remained unchanged. No movement
oracle was refreshed to hide a mismatch. [Attempt notes](IMPLEMENTATION-NOTES.md).

## Measured real player performance — software graphics only

Linux6.18/Ubuntu24.04, i9-13900F, llvmpipe LLVM20.1.2 software renderer,
OpenGLCore,1280×720 window, source VSync1, Mono development/profile build.
Shared CPU and captures include startup/loading/reconnect/observer overhead;
**not** hardware-GPU, shipping-budget or controlled A/B evidence.

| Measurement                    | Combat build2             | Controller build2         |
| ------------------------------ | ------------------------- | ------------------------- |
| Frames                         | 3,509                     | 697                       |
| Frame p50/p95/p99 ms           | 16.5281 /27.8333 /38.0721 | 15.4813 /25.4594 /82.0409 |
| FrameTiming CPU p50/p95/p99 ms | 16.5243 /27.7333 /37.8969 | 15.4354 /25.4183 /40.2314 |
| Main Thread p50/p95/p99 ms     | 16.5258 /27.8147 /37.8955 | See raw summary           |
| Peak Unity allocated B         | 131,041,211               | 106,941,462               |
| Peak process working set B     | 1,055,973,376             | 775,270,400               |
| GPU / render-thread time       | Unavailable / unavailable | Unavailable / unavailable |

Combat maximum initial frame interval3113.552ms. Player-relative login3.817706s;
CSV `world_ready_s`4.451071/45.378853/53.191915s marks network completion plus
mesh scheduling, **not first-present or fully interactive readiness**. Cold/warm
external launch distributions remain unmeasured. Controller361 software
sample→LateUpdate observations p50/p95/p99=0.7077/1.6378/4.9191ms(max9.1704);
combat147 such observations5.7226/14.1268/21.8963ms include smoke/overlay scheduling.
Neither is physical input-to-photon latency. CPU/main-thread values include waits.
[Combat raw CSV gzip](combat2-profile.csv.gz), [summary](combat2-profile-summary.json),
[controller raw](pad2-profile.csv.gz), [summary](pad2-profile-summary.json).

## Remaining acceptance and platforms

Target/aim/lock, actual received tether force with latency, hidden/dead/unknown
variants not observed here, long jitter/loss/crowding/reconnect-leak matrices,
all weapons/hit/damage/death/skills outcomes, native mining/fishing/ranked/social,
full HUD/UI/VFX/SFX/material parity and physical hardware remain incomplete.
See [full checklist](../../parity/FEATURE-CHECKLIST.md), not a completion percentage.

Windows Unity build support is absent; Windows native game not built. macOS
module/hardware unverified. Xbox/PlayStation/Nintendo approval, NDA SDKs, Unity
modules/licenses, devkits, identity/suspend/platform work and certification are
unavailable/unverified; Switch and Switch2 remain separate decisions. This
Linux desktop build is not console compatibility. Existing Node authority and
live accounts/progression/player data remain unchanged.

## Runnable package, independent extraction and CI

[Local build/run instructions](RUN-LINUX.md) identify the197-file local archive,
both font licenses and SHA-256. The archive was independently extracted; every
runtime hash matched the copied and original build. Fresh extracted-player
combat/remote-render and controller/reconnect runs both passed, with all489
normalized Unity inputs unchanged; [bounded extracted receipt](extracted-acceptance-summary.json).
No source edit was used to repair or accept the extracted binary.

Source commit CI runs48972590892 and48972590886 contain ten failed jobs with
**zero executed steps**, with actual account-payments/spending-limit annotations:
[CI receipt](CI-STATUS.json). This is not green CI or test failure attribution.
Local checks above are separate. Evidence-only subsequent push CI is not certified
by these source-run receipts. No merge/deploy is authorized.

Shared QUB3 journal entry `2026-12-12-native-remote-flight-01` was saved and read
back2026-12-12T12:16:05.410Z, SHA-256
`6cefbedf623a770269dd6b2ee04bd8ebc552c64f7fb417cd6640c2c85f3b6b49`;
[receipt](JOURNAL-RECEIPT.json). It records source, artifact, tests, failures,
measurements, missing work and platform blockers, not deployment authorization.
