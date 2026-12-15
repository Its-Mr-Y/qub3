# Own-spawn lifecycle checkpoint — December12,2026

**Full QUB3 native parity is NOT COMPLETE.** Development-only source `2ae2ab0a22f991977680dabb5349cc9a37279e13`,
additional all-supported-minor tests `aeb3a76ca05632db5820505d6777a7a29756f57b`, [draft43](https://github.com/Its-Mr-Y/qub3/pull/43)
stacked on HUD draft42. Both commits passed required hooks and exact development
branch backup. No main merge, deployment, store submission, live API/account/save
or player-data action. Reviewed main freshly fetched remains
`2b67c77bc6be24b82cf0e39433f7974e25cbb277`.

## Implemented and bounded

Reviewed support855b954 integrated with the exact Game postimage
`bf8a4e187723f64aa72379408358f80a3db1c05e18d9c1e354bcf5162ad0c7c0`.
Accepted newer own self-state previously advanced Predictor.Spawn without the
registered actor's ScopeSpawn; rejected stale own spawn events could regress
scope in an early prepass. Bind only after existing admission, with typed original
actor/World registration and generation/epoch/MID/reference/known-spawn guards.
Missing/contradictory identities remain unknown; same-spawn ACKs do not hot-repair
arbitrary corruption. No actor creation, life grant, ACK/input/replay/clock/tether,
weapon/skill/remote policy, wire, capability, target or Node authority changes.
Only the reviewed Game combat-source pin changes. [Contract](../../parity/OWN-SPAWN-CONTRACT.md).

Initial actual all27Core suite:9,224 checks/50 controlled cases/888 ordinary steps
and serialized tg0 inputs on minors4/5. Lead expanded it to **all currently supported
minors2/3/4/5:18,451 checks/100cases/1,776 steps+serialized inputs PASS**. Default
Hub retains absent MID/target fields; pre-combat minor3 gains no target field;
legacy1.2 string actor-id parsing is retained without granting typed provenance,
while3–5 keep strict rejection. All-Core C#9 netstandard2.1 library build0warnings/
0errors. Eight pinned executed-original browser counterexamples preserve original
higher-m/stale-sp/negative-ACK differences, not a browser-policy rewrite.
[Tests](../../../tests/OwnSpawnChecks/README.md).

Both original and expanded lead output-only control runs compile the old baseline
and six deliberately wrong implementations; all seven then fail expected runtime
assertions, with final positive restored. These copy current all27Core into isolated
output scratch; never replace shipping Game. Offline scaffolding is not a real
server, downloaded-world or Unity lifecycle proof. Actual high-spawn-m transitions,
real death/automatic respawn and hot migration are NOT claimed from these tests.

## Actual Linux build and gameplay

Licensed Unity6000.0.62f1 Linux Mono Development build1. Genuine Unity C#9 references
compile81Runtime/172refs,81Editor-context/218refs,22Editor tools/254refs PASS;
real Editor/import/build and existing original art/font/cockpit/input/actor/sky/
resource/lifecycle checks PASS. All499 Unity Assets/Packages/ProjectSettings inputs
unchanged over ten serial players; only afterward ten known metadata/settings
trailing-space rewrites restored to exact HEAD. No substantive import change.
The later test-only commit does not change the compiled Runtime or any Unity input.

| Gate                                  | Result                                                                                                                                                         |
| ------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Ordinary combat                       | Hub→Drift53.344996602s/3,901.645235213m,15virtual mouse/trigger phases, own server laser+kinetic, ACK and same-pilot reconnect PASS                            |
| Remote rendering                      | 13,022 comparisons/174Drift frames/max0m+0°/0errors, interpolation+extrapolation PASS                                                                          |
| Seven Hub runs                        | Free-flight16phases/settings236/pad movement+reconnect/native accounts HTTP/engine real callback probes/collection36species+9junk/cockpit124meshes+fiveRT PASS |
| Haven                                 | 175.206900135s/17,939.265849983m,2normal legs/2recoveries plus separate Haven→Hub recovery probe,0rendering errors PASS                                        |
| Breacher                              | 6.122011266s,F/R/C requests/3positive own timers, Ram positive before ACK, pre-reconnect ACK90>=skillseq68, same-pilot reconnect PASS                          |
| Original independent PCM gate         | PASS: pristine laser6sources/110callback blocks/112,640frames/37,428nonzero; kinetic1source/3blocks/3,072frames/3,068nonzero;48kHz/zero nonfinite              |
| Independently extracted combat+remote | 52.006482010s/3,960.083802942m,ACK/reconnect;14,148 comparisons/173frames/max0m+0°/0errors,101latest-Hidden checks, interpolation+extrapolation PASS           |
| Extracted controller/reconnect        | PASS/process0; all499 normalized Unity inputs unchanged afterward                                                                                              |
| **Extracted strict PCM gate**         | **REFUSED/status1**: lost Drift scope before acceptance;6own beam+6bolt receipts but no own starts/pristine sources recorded by this observer                  |

The separate audio refusal is retained, not overridden by combat exit0 or the
original audio pass. Exact cause cannot be discriminated from the receipt; neither
silent playback nor safe attribution/reuse/debounce/selection timing is proven.
No meter/pool/threshold/playback/fixture guard was changed or relaxed. No retry is
used to call this gate resolved. Historical audio refusals remain unresolved.
Source callbacks are not post-gain/mute/mixer/speaker or WebAudio-bit-identical proof.

Full current Core regression PASS:81,600movement/docking/reverse steps/2,720
checkpoints;270adversarial checks; recorded102server frames/60inputs/ACK60;
station recording90frames/1receipt/11books/4clients; input645/wheel400,791/throttle;
skills33/fit40/skill-flight442 with six prior unknown-owner frames STILL blocked;
remote291/combat/actor/alive/both audio/HUD suites. Real-auth native1.0–1.5 and
legacy coexistence,151unit tests within the five-group unit runner PASS. Source check,
staged check and actual commit hooks PASS. Not full loss/jitter/latency/feature coverage.

## Actual frame inspected

[Actual kinetic PNG](native-combat-own-f-kinetic.png),1280×720: original stepped
voxel ship and holed asteroid geometry retained; compact Drift panel bounds its
arrival+one gate row. Lower gear/sector banner still crosses the ship and nearby
hostile labels remain crowded. Read-only cards are expected in this1.4 capture.
Not a same-snapshot browser/pixel/layout/full-visual proof. Earlier640window overlap,
tiny HUD and1920oversize virtual-display limits remain open, not retested/fixed here.

## Runnable local artifact

`output/native-own-spawn-20261212/QUB3-Native-Linux-own-spawn-2ae2ab0.tar.gz`,
149,233,080bytes/SHA256`e5267e200258939825e3631364542876c4d1aea790999eeabea157ba0cb233bd`. All197original/copied/independently-extracted
runtime hashes match; two OFL font licenses included; only two `_s.debug` symbols
omitted. Runnable `output/native-own-spawn-20261212/runnable-linux/QUB3-Native`.
[Run/rebuild](RUN-LINUX.md),[manifest](BUILD-MANIFEST.json),[package](PACKAGE-RECEIPT.json).
Local debuggable preview, not signed release/installer/public distribution approval.

## Actual profiling — SOFTWARE GPU, not target hardware

Shared i9-13900F/WSL2 Linux6.18 Ubuntu24.04/llvmpipeLLVM20.1.2/OpenGLCore,
1280×720/VSync1/Mono Development/privateXvfb+Pulse nullsink. Local regression and
scratch compiler work shared this machine: not a controlled before/after benchmark.

| p50/p95/p99                    | Combat3,168frames                             | Pad631frames                             |
| ------------------------------ | --------------------------------------------- | ---------------------------------------- |
| Frame ms                       | 17.8380/32.4594/44.2562                       | 16.5646/26.2666/97.5880                  |
| CPU frame ms                   | 17.8276/31.9629/44.2344                       | 16.4634/26.2306/43.7851                  |
| Main thread ms                 | 17.8358/32.0130/44.2330                       | 16.5560/26.2286/43.7832                  |
| Peak Unity allocated bytes     | 130,851,109                                   | 106,913,483                              |
| Peak process working-set bytes | 1,074,274,304                                 | 776,241,152                              |
| Software sample→LateUpdate ms  | 6.1196/16.7255/20.9595;150samples,max114.7896 | .7043/1.5538/4.1128;340samples,max6.5548 |

GPU/render-thread timing unavailable, NOT zero. Startup maxframes3,280.443ms/
3,590.275ms retained. Combat login4.038552s; world_ready4.658346/45.886010/
54.292274s marks network completion+mesh scheduling, NOT first-present/interactive
loading. Pad login4.220966s/world_ready4.835091/14.040203s likewise. Software
sampling is not physical input→photon latency. Hardware budgets, release GPU/CPU
attribution, loading distributions, physical peripherals/audio and long soaks open.

## CI and remaining gates

Source2ae2ab0 CI runs48995541028/48995541175:actual10jobs FAILED with ZERO steps;
annotations explicitly report account payment/spending limits. NOT green, not code
execution, not bypassed. These receipts cover source2ae2ab0 only; subsequent test/
evidence push CI is not inferred from them. [CI receipt](CI-STATUS.json).

[Full feature checklist](../../parity/FEATURE-CHECKLIST.md) remains NOT COMPLETE:
real death/automatic respawn, target/lead/lock, mining/fishing, full source HUD/
notice/arrival/death writers, social/ranked/tutorial/races, all ability outcomes,
weapons/VFX/SFX/mix, recovery/latency/soak, physical rendering/input/audio acceptance.
Prepared death-smoke follow-up is OUTPUT-ONLY/uninstalled/unaccepted; no death,
respawn or NPC attribution claim. Windows build support absent; macOS module/
hardware unverified; Linux production matrix unaccepted. Xbox/PlayStation/Nintendo
approval/SDK/modules/licenses/devkits/hardware/certification remain separate
blockers, including an explicit Switch vsSwitch2 decision. No console claim.
