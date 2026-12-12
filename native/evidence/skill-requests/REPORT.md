# Native skill-request checkpoint — full QUB3 parity remains incomplete

December12,2026. Source `206a89ff877d3eb156b1cc59aa73f37f39ab4765`,
`dev/native-skills-20261212`, [draft PR38](https://github.com/Its-Mr-Y/qub3/pull/38)
stacked on combat PR37. Required staged hook passed. Original reviewed main
remains `2b67c77bc6be24b82cf0e39433f7974e25cbb277` (latest external live record
build04bc81370a); this is not merged/deployed. No live authentication, player
save/data migration, Steam or console upload was performed/authorized.

## Implemented scope

Only explicit `--native-skills` or development skill smoke requests native1.5.
Default1.2, sector1.3 and fire1.4 stay unchanged. Three original skill request
bits4/8/16 enter existing Node input and original skill methods. Exact masks
704/960/963/991 preserve lower versions; tool32 remains blocked. No server/shared
simulation, account/store/persistence or original browser change in this phase.

Native coalesced edges drain **only inside an admitted Game.Step**, not before an
early return, on Flush or repeatedly during catch-up/held input. Focus/UI/route/
life/device and connection/world/match/actor/spawn scope clears prevent stale
requests. Docked F/Y services and View chords retain ownership. Original slots
F/Y, R/Up, C/Left; R is Repair Kit only on1.5. Menu Reconnect remains available.
READY is advisory, not a gate against the original active Recall second press.

Three cards consume accepted own `m.sk` and last owned row of complete `s.tu`,
not remote skill flags, highest turret duration, guessed cooldowns or local
health changes. Original names, ceiling seconds and black-alpha0.4 vertical
remaining fraction are represented. All16 hull mappings/18 definitions exist;
that is **not** all16-hull runtime acceptance. Missing optional metadata stays
unknown/last accepted rather than guessed readiness. Detached fitted model is
not yet profile-ingested or wired to UI. [Contract](../../parity/SKILL-REQUEST-CONTRACT.md).

## Actual Linux player acceptance

Unity6000.0.62f1 licensed Linux Mono **Development build3**,1280×720 OpenGLCore,
isolated X11:96 / owned PulseAudio null sink. All prior real Editor preflights
passed, including original16 hull geometry,124 cockpit meshes/1417triangles,
input wheel policy, combat shader/resource cycles, all14 actor cases/zero skips,
five actor semantic negative controls and16 actual WorldView lifecycle cycles.
Editor fixtures/preflights are not graphical full-feature acceptance.

Fresh disposable normal Hub pilot; **no hull substitution, teleport, skill/effect
injection, health/damage/AI change or disabled authority**. Actual InputSystem
virtual keyboard F, R, C, held for multiple frames then released:

- Actual authoritative hull **fighter**, hull skill **overcharge**.
- Exactly one admitted pending-command request per slot; last skill sequence72.
- First received positive timers: Flares17.95s/active2.95s at ACK16;
  Repair29.9666666667s/active3.9666666667s at ACK44;
  Overcharge27.9833333333s/active5.9833333333s at ACK72.
- **Pre-reconnect ACK100 >= sequence72**. R did not reconnect.
- Normal host reconnect to same pilot, new connection generation; accepted
  hull/capabilities/metadata restored. Neutral0.8s interval observed no pending
  skill-edge replay. Final `lastAck50` belongs to the **new** sequence, not the
  old skill ACK. Report records both explicitly.
- Skill smoke6.415322753s, isolated runner13.985626403s, exit0/no Unity errors.
  This observes admitted prediction entries and accepted server timers/ACK,
  **not exhaustive raw-wire capture or physical-key input**.

Seven separate fresh Hub regressions in this same build also passed:
flight-input16 phases (including65th-wheel-event guards), settings236 checks,
virtual gamepad flight/reconnect, native account HTTP UI, engine13 real callback
PCM checks,36species/9junk collection, cockpit124mesh/five projected-readout
textures. All479 Assets/Packages/ProjectSettings inputs were frozen/read back
**unchanged through all eight players**. Only afterward, ten known Unity-generated
empty-YAML-value trailing whitespace differences were normalized back to exact
source. Receipt and hashes preserve this distinction.

Actual screenshot `native-skills-cards.png` was inspected: original voxel
fighter and Hub/spindles/rings, panorama/stars, accepted three cooldown cards,
no obvious missing-shader pink. Remaining tiny card typography, label clutter, paired rather than active-device
binding text and absent effects remain. Original flight card glyphs are the
binding text, not progression SVG pictograms; independent source review rejects
inventing icons or applying generic84px card CSS over the later92px .ab.sk rule. This is **not** a
pixel-aligned browser comparison, equal snapshot time, physical GPU or complete
visual acceptance. The screenshot does not prove repairs or weapon effects.

## Local regression evidence

-27 actual current-Core assertions: three Step early returns, real admitted
consumption/catch-up/Flush/serialization/lifecycle/unknown-fit/Recall advisory.
Reflection supplies synthetic admission state: not a socket or Unity test.
-220 existing actual-Core combat assertions and37 reviewed source pins,
immutable browser clock/weapon/death oracles. Pin updates reflect deliberate
new Core/adapter source, **not rewritten browser goldens**.
-Original81,600 movement/docking/reverse steps and2,720 checkpoints;270
adversarial,18 actual-Core alive checks; recorded session/station/HUD/readouts,
source645 flight inputs,23 ordered wheel cases and17burst/400,791-event checks.
-Original actor oracle16, actual-Core187 actor checks, four actor source tests,
seven separate real ghost regressions passed.
-Genuine current Unity-reference C#9/netstandard2.1 compile:72 Runtime/172refs,
72 Editor-context Runtime/218refs,21 Editor tools/254refs; inputs unchanged.
This compile receipt predates only smoke evidence-field additions; real build3
separately compiled and ran those final fields.
-Real authenticated isolated native1.0–1.5 plus unchanged legacy: all three
positive server cooldowns from normal nine-column flags28 requests, original
auth/dock/ACK/ghost/progression/revocation compatibility. Five standard unit
groups passed; unit group **151/151**. Source checkout unchanged by runner.
-Source check and required commit hook passed. Native-core CI now includes
SkillChecks, but actual PR38 runs48965957370/48965957377 both failed **before
any step** (2+8jobs). Captured annotations identify account payments/spending
limit. This is not green CI or a test execution failure.

## Real native build profiling — bounded, not hardware acceptance

Actual i9-13900F/Ubuntu24.04/Linux6.18, **llvmpipe LLVM20.1.2 software rendering**,
OpenGLCore,1280×720,VSync1, Development Mono/shared CPU. Samples include startup,
loading, test scheduling and reconnect; they are not steady-state combat budgets
or an A/B comparison. GPU/render-thread counters unavailable. Raw profiles and
summary receipts are retained. Earlier combat/sector longer captures retain
separate scene coverage; this short skills capture does not replace them.

| Actual capture                    | Frames | Frame p50/p95/p99 ms      | CPU p50/p95/p99 ms        | Peak Unity allocated / process working set |
| --------------------------------- | -----: | ------------------------- | ------------------------- | ------------------------------------------ |
| Skill requests + reconnect        |    411 | 4.9964 /31.5241 /195.2513 | 4.9875 /31.4795 /122.2593 | 106,528,382 /764,051,456 bytes             |
| Fresh virtual gamepad + reconnect |    667 | 15.4113 /25.4693 /90.3688 | 15.4059 /25.4296 /48.5675 | 106,918,423 /781,062,144 bytes             |

Skill main-thread p50/p95/p99=4.9947/31.4780/122.2562ms; max initial
frame3330.734ms. Login marker4.028980861s. Network-complete/meshes-scheduled
markers4.652659628s and8.927730705s after recovery are **not visual-ready,
cold/warm first-present or input-ready loading measurements** (`world_ready_s`
is an old misleading marker name). GPU time unavailable, no inferred hardware
FPS. Skill input-latency column unavailable. Pad353 software samples→LateUpdate
p50/p95/p99=0.6823/1.8453/4.8662ms,max10.0088ms; **not physical event-to-photon**.
Real Windows/GPU/controller/speaker/latency/crowded/full-feature benchmarks are
still required. No performance acceptance from llvmpipe or pure compile tests.

## Runnable artifact and independent extraction

Local runnable `output/native-skills-20261212/runnable-linux/QUB3-Native`;
archive **QUB3-Native-Linux-skills-206a89f.tar.gz**,149,212,455bytes,
SHA256 **cfc82b070465c2de9bd6801539d2ea649e5cb743c6420b0c7de48049d4e7b9eb**.
197runtime files; only two `*_s.debug` symbol files omitted, both OFL license
texts included. Manifest compares every original/copy/extracted runtime hash.
See [local run instructions](RUN-LINUX.md). Independent extraction matched all197 runtime hashes, then **fresh actual
extracted skill player PASS6.362103520s** (pre-reconnect ACK98 >=
last request73), and fresh virtual-pad/reconnect PASS10.614274872s /
573.328509m. All479 inputs still matched apart from the ten previously
approved whitespace normalizations. Both owned fixtures stopped/cleaned after
acceptance. Hash verification and actual launches are separate receipts.

## Retained failures and remaining work

-First actual skill player FAILED before requests: worker assumed an invented
interceptor/Dash fixture. Normal fixture uses original fighter/Overcharge.
Preserved failed JSON/runner/analysis/all479source readback; corrected only
assertion to the authoritative own hull and original hull→skill mapping.
Build2 then passed; build3 added unambiguous first-positive-card/pre-reconnect
ACK receipt fields. No fixture hull or gameplay/test guard was changed.
-Earlier unit run failed an unrelated monitor expiry boundary2399vs2400; raw
151tests/150pass/1fail retained. No monitor code/test edits; unchanged rerun
passed all151 and all five groups, then real-auth native integration.
-Stale prior max-minor expectation failed initially and was updated deliberately
for1.5; old version masks and golden source semantics remain explicitly checked.
-First extracted-player attempt stopped BEFORE launch because the inherited
private runner allowlist omitted the new native-skills output directory.
Retained failure; added only that exact directory while preserving executable
name/display/audio isolation and reran fresh synthetic fixtures.
-One foreground status/diff command timed out before starting any commit; source
was subsequently committed asynchronously with the required hook.

**Incomplete:** skill-aware flight replay (Dash/Ram/Siege/tether etc), trusted
same-tick tether owner data, active-device binding styling/cockpit recovered gauges, fitted
profile/UI, all16 abilities' real effects/targeting/deployables/Recall, skill and
weapon/fishing/UI SFX/mix, full combat hits/death/allweapons/lag-compensation,
mining/fishing/social/ranked and other feature-checklist gates. Output-only
worker candidates are not installed or actual-player acceptance. Node remains
sole gameplay/persistence authority.

Windows module is absent; no Windows game build. macOS build/hardware not
available/verified. Xbox/PlayStation/Nintendo each require explicit target,
platform approval, NDA SDK/Unity module/license, hardware, identity/session work
and certification; Switch/Switch2 are separate decisions. No console claim.
No release/deploy/store upload is authorized; all development stays unmerged.

## Shared agent journal

Substantive skill checkpoint2026-12-12-native-skill-requests-01 saved and read back
by the shared serialized Trilium helper; queued source SHA256
8d07d1f1c25c378fc4b0881ea2d08ed0446cffdf43b4e3c7ea915d04759e839b.
First flush correctly deferred to another writer; no lock was removed.
