# Native skill-flight / cockpit / received-fit checkpoint — partial

**Not full QUB3 parity, a Windows build, a production release or console support.**
Source `e63754774dd845f4cca52651f69a7a45fa089c81` on
`dev/native-skill-flight-20261212`; draft [PR39](https://github.com/Its-Mr-Y/qub3/pull/39)
stacked on request PR38. Reviewed main refreshed during this continuation remains
`2b67c77bc6be24b82cf0e39433f7974e25cbb277`. No main merge, service deployment,
live account/player data access or store upload. Original server/shared/store,
protocol adapter and browser bytes remain unchanged from the accepted1.5 base.

## Implemented

- Actual original skill-before-flight, collision-before-tick ordering and
  accepted own `m.sk` restore before pending replay. Deep-cloned cooldown arrays,
  strict consumed numeric state, optional legacy tail retention and new-life
  reset. Dash/Siege/Ram/active Harpoon alter native flight, not Node authority.
- Same-hull equipment receipts retain known received timers rather than
  incorrectly replacing ACTIVE with UNKNOWN. Pending edges still clear; spawn
  still resets. Cross-hull display awaits fresh accepted telemetry.
- Cockpit abilities names, bindings, status/ceiling seconds and horizontal
  **recovered** bars, distinct from flight cards' vertical **remaining** bars.
  Actual original124 canopy meshes and five render textures are retained.
  Active-device/custom binding typography and full HUD pixels remain incomplete.
- Server-profile-only fit ingestion, read-only consumer surface, unknown vs
  explicit empty, reset/fail-closed behavior and50 fingerprint-verified catalog
  labels. No rig/tool/equipment authority or fitted UI is inferred.
- Development-only fresh synthetic hull fixture and actual-player predictor/ACK
  and default-fit receipts. No health, protection, positions, AI, cooldowns or
  ability outcomes are altered by the offline hull selection.

The [contract](../../parity/SKILL-FLIGHT-CONTRACT.md) defines exact boundaries.

## Actual Linux player evidence

Unity6000.0.62f1, Linux x64 Mono **Development** build3, OpenGLCore1280x720,
private X11 display/null audio sink; llvmpipeLLVM20.1.2 **software rendering** on
an i9-13900F/Linux6.18 Ubuntu24.04. No physical GPU/controller/speaker acceptance.

Both real build1 and build2 completed. Final build3's original-source Editor
preflights include14 actor meshes/zero skips/five negative variants,16 WorldView
lifetime cycles,124 cockpit meshes/layers, inputs/sectors and combat resources.

**All16 final build3 hull runs passed**: real virtual F/R/C, exactly one admitted
request per held/released slot, three positive authoritative timers, final-command
ACK, ordinary same-pilot recovery and no observed pending skill-edge replay.
Each case used its own new disposable authoritative server/pilot; original
simulation/AI/HP remained intact. This does not prove every skill's outcomes,
hits, deployments, healing, teleport, visuals or audio.

| Native flight observation | Request seq | ACK at first sampled mask | Local field before ACK | Pre-reconnect ACK |
| ------------------------- | ----------: | ------------------------: | ---------------------- | ----------------: |
| Interceptor               |          69 |                        66 | Dash >0                |                92 |
| Lancer                    |          71 |                        66 | Siege >0               |                94 |
| Breacher                  |          68 |                        64 | Ram >0                 |                92 |
| Harpoon                   |          70 |                        66 | Active >0              |                94 |

These are **separate** predictor observations and received server timer checks,
not hit authority. All16 welcomed profiles exposed five explicit empty fit slots;
that is real default-fit ingress, not real fitted-equipment/UI acceptance.
All483 Assets/Packages/ProjectSettings inputs matched before/after the matrix,
with zero added inputs. Build2 independently passed the same16 request cases.

Final build3 seven Hub regressions passed: free-flight16 InputSystem phases,
settings236 checks, virtual pad/same-pilot recovery575.5299m, native account HTTP
forms, engine audio13 callback phases, collection36 species+9 junk and cockpit124
meshes/five textures. An additional **positive-cooldown cockpit** run used a real
V edge after skill requests, captured actual bound textures and canopy, then
normal same-pilot recovery. Its accepted hull was Interceptor (prior synthetic
station tests equipped it); this was not an assumed fighter fixture. Actual
screens show non-placeholder received seconds and recovered gauges. Original
voxel geometry/panorama remains visible; label clutter, placeholders in other
panels and enhanced rendering/effects remain open, not a pixel-aligned browser
parity comparison.

Normal build3 Hub→Drift combat also passed:15 input phases, server-confirmed own
laser/kinetic emissions, input ACK and same-pilot reconnect;3879.0915m. This is
not new hit/damage/death/all-weapon or physical-trigger acceptance. Final Haven
roundtrip/recovery passed176.9762s/18000.5165m, two ordinary legs/two recoveries
plus the separately labeled Haven→Hub recovery probe, same pilot and zero errors.
All483 Unity inputs remained unchanged across the final ten-player sequence.
The197-file runtime package (two font-license texts, only two debug symbols
omitted) independently extracted with every runtime hash matching the original
build. Actual extracted Breacher skill requests/local pre-ACK Ram/server timers/
ACK94≥seq69/same-pilot recovery passed6.3099s; fresh extracted virtual pad flight/
recovery passed10.4451s/566.7137m. All483 inputs still matched after these tests,
then only ten Editor-written trailing-whitespace metadata/settings differences
were normalized exactly to source-commit bytes.

Runnable: `output/native-skill-flight-20261212/runnable-linux/QUB3-Native`.
Archive `QUB3-Native-Linux-skill-flight-e637547.tar.gz`,149208199 bytes, SHA256
`2a1ac60bd40ce41be2b5fd42b01a4bd5cd75dee87412f40d683e03f9ad63a99c`.
[Run instructions](RUN-LINUX.md); local development distribution only.

## Current-source tests

- Original movement/docking/reverse:81,600 steps/2,720 checkpoints;270 adversarial,
  original recorded session102 server frames/60 inputs/ACK60, station/HUD/readouts,
  cursor645/source rows, wheel400,791 ordered events and alive18 checks passed.
- Skill-flight:442 matched original-JS frames of448; **six unresolved-owner tether
  frames explicitly blocked**, seven wrong-order/mask controls and two pending
  replays. Unknown owner is never the world origin. Scoped remote owner binding
  remains separate work, with no invented wire field.
- Fit40 actual-Core ingress checks; request/presentation33; combat220 and39 reviewed
  source pins; actor187/16 source cases; five offline helper safety tests passed.
  Independent additional93 source/Core assertions reproduced then verified the
  same-hull receipt correction; no Editor/socket authority claim from pure tests.
- Final genuine Unity-reference compile:74 Runtime sources/172 player references,
  74 Runtime/218 Editor-context references and21 Editor-tool/254 references;
  inputs unchanged. This is independent compilation, not a second runtime test.
- Actual isolated real-auth Node1.0–1.5 plus browser coexistence and three positive
  server skill cooldowns passed. Unit151 tests/five runner groups and source
  checks/required commit hook passed locally. Windows CI did not execute.
- Original historical station recording retained untouched. Fresh current-adapter
  original Node station capture156 frames passed real docking/Exchange/reconnect/
  browser-profile checks; current Core replay90 server frames/one unload receipt/
  11 books/four service clients passed. No credentials are in the committed trace.

## Real build profiling — not a hardware budget

Short runs include login, loading, simulation, reconnect and smoke scheduling;
there is no A/B improvement or steady-state FPS claim. Frame/CPU values are actual
Unity capture distributions; software rasterization shares the CPU.

| Build3 run                 | Frames | Frame p50/p95/p99 ms      | CPU p50/p95/p99 ms        | Peak Unity bytes | Peak process bytes |
| -------------------------- | -----: | ------------------------- | ------------------------- | ---------------: | -----------------: |
| Interceptor skill requests |    471 | 4.1008 /25.3708 /107.5768 | 4.0836 /25.3663 /103.6115 |        106082364 |          765992960 |
| Virtual pad Hub            |    719 | 15.0942 /24.7121 /39.2722 | 15.0560 /24.6012 /30.6522 |        106968670 |          780070912 |
| Normal Drift combat        |   3745 | 15.6729 /25.7870 /36.0120 | 15.6659 /25.7401 /35.8420 |        130448998 |         1051308032 |

GPU and render-thread timing are **unavailable**, not zero or inferred. Main-thread
p50/p95/p99: skill4.0839/25.3644/103.6102ms; pad15.0702/24.6775/30.6497ms;
combat15.6655/25.7785/35.8406ms. Initial maximum frame3423.676ms in the skill run
is loading/scheduling, not steady flight performance. Pad370 software
sample→LateUpdate observations p50/p95/p99=0.6260/1.5399/3.2439ms(max9.7289).
Combat151 such samples=5.6156/16.1484/22.9583ms(max84.7563), including overlays and
script scheduling. **Neither is physical event-to-photon latency.** Skill latency
has no captured sample metric.

Interceptor login completed4.1654s after startup. CSV `world_ready_s` values
4.7696/8.8369s are historically **misnamed**: network world completion plus mesh
scheduling, not first presented/visually-ready/interactive frames. Rich phase
logs, where available, separately report mesh completion; do not relabel these
CSV values as cold visual load time. Physical GPU/release-like/crowded/fishing/
repeat-reconnect profiling, loading and input-to-photon measurements remain open.

## Failed attempts, CI and blockers

All failures are retained in the external output; none were hidden by refreshing
original movement goldens or weakening runtime guards:

- New test-tool duplicate `oracle.cjs` names triggered the existing flat staging
  collision guard before unit2. Renamed each new tool distinctly; unit3/auth3
  passed. The collision guard stays unchanged.
- New flight runner without an argument failed; added the documented default
  fixture path. Initial same-hull regression drafts omitted required synthetic
  wire fields and failed before behavior assertions; completed the real schema,
  run9 passed33. These were test setup defects, not waived parser requirements.
- Old station exact-source hash guard detected earlier adapter changes. Kept its
  original fixture intact and recorded a separate current-authority trace.
- A patch backup Game.cs.orig and its generated meta were imported in build1;
  both moved out of Assets before build2/3, never committed. Editor trailing-YAML
  whitespace is normalized only after player freeze verification, not hidden as
  an unreviewed code change.
- Source CI runs48969472166 and48969472320:10 jobs failed with **zero executed
  steps**. Actual annotations identify account payments/spending-limit restriction.
  Not green CI; no remote test success is inferred. Evidence-push CI is separate.

Windows Build Support is absent. macOS module/hardware unverified. Xbox,
PlayStation and Nintendo each need platform approval, selected target, NDA SDK,
matching Unity module/license, devkits/hardware tests and certification; Switch
and Switch2 are separate decisions. No console build or compatibility claim.

Remaining gameplay includes scoped remote motion/target/aim/lock, full skills and
combat effects/outcomes, mining/fishing, death/respawn acceptance, match/ranked/
party/chat/race flows, full station/fit/account/settings/art/audio fidelity and
security/platform/release acceptance. See the still-open
[full checklist](../../parity/FEATURE-CHECKLIST.md). Desktop Mono and custom
versioned WebSocket transport are not Photon/FishNet/EAC or console certification.

## Shared journal and evidence custody

Shared QUB3 journal `2026-12-12-native-skill-flight-01` was SAVED and read back
2026-12-12T11:44:08.012Z, content SHA256
`7064adb745e55e2af14102badb002887edb4958a947c417766d800d5828b0379`.
The deposit changes only the authorized shared journal, not game services.
Raw auth/server/player logs and isolated HOME/Pulse cookies remain private in
the local output, never committed. Curated hashes are generated after formatting;
[manifest](EVIDENCE-MANIFEST.json) covers these evidence bytes, not a claim of
third-party/hardware acceptance. Source and evidence are separate development
commits; no main merge or deployment is authorized.
