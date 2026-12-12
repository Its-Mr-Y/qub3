# Native received combat-audio checkpoint — December12,2026

**Partial development preview, not full QUB3 parity.** Source
`6fb955f19a6f130b28e809969d9b16a834b99245`, branch
`dev/native-combat-audio-20261212`, [draft41](https://github.com/Its-Mr-Y/qub3/pull/41)
stacked on remote-flight draft40. Required source hook passed. Reviewed main was
refreshed read-only and remains`2b67c77bc6be24b82cf0e39433f7974e25cbb277`.
No merge/deploy/live accounts/saves/store upload occurred.

## Implemented and bounded

- Accepted fire/beam notification **after** real Core validation, one sound per
  stored salvo/new/replaced beam; rejected and capacity-dropped events silent.
  -16 pooled native AudioSources, original reviewed laser/kinetic/rocket/mag
  parameters,35ms key debounce/700m camera attenuation, existing master/SFX/focus
  policy, lifecycle stop/reset/unsubscribe, main-thread configuration rebuild.
- Remote bolt wire muzzle; remote beam **previous actual drawn Transform**, with
  generation/world/MID/local+remote spawn/actor/typed latest life/visibility and
  finite known motion guards. No receipt-time Pose or origin fallback.
- Actual installed-Core source/event/capacity/lifecycle tests, genuine Editor
  preceding-Transform counterexamples, development-only isolated source PCM tap
  and independent two-receipt acceptance gate. No input, protocol, clock, targeting
  ID, authoritative hit/outcome or persistence change.

[Detailed sound contract](../../parity/COMBAT-AUDIO-CONTRACT.md),
[installed-Core checks](../../../tests/CombatAudioChecks/README.md).
**Dry approximation**, not WebAudio-identical sound: source send parameters are
recorded, but convolution/compressor are not applied; native noise/filter/
oscillators approximate the source. Own sound currently waits for server-confirmed
fire, unlike the optimistic browser. Full sound and feature checklists stay open.

## Real final Linux build1 acceptance

Unity6000.0.62f1 Linux Mono **Development** player; not browser, Electron or
Editor-only testing. All497 Unity Assets/Packages/ProjectSettings inputs were
frozen/read back unchanged across **ten** serial players. Only afterward,10 known
metadata/settings trailing-space rewrites were restored to exact HEAD and2 new
metadata files were whitespace-normalized; no semantic asset edits.
[Readback](source-readback1.json), [normalization](metadata-normalization.json).

| Gate                        | Actual result                                                                                                                                                                                                           |
| --------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Ordinary combat             | Hub→Drift50.683332392s /3861.213378146m;15 virtual mouse/trigger phases, own server laser+kinetic, ACK, normal same-pilot reconnect PASS                                                                                |
| Separate combat PCM receipt | Own laser6 pristine starts/89 real callback blocks/91,136 frames/35,285 nonzero/mean abs.0009454616; own kinetic1 pristine start/1 block/1,024frames/1,020nonzero/mean abs.0461046211; zero nonfinite frames,48kHz PASS |
| Remote preservation         | 15,073 comparisons /174 distinct Driftframes /max0m+0° error /zero failures; interpolation+extrapolation observed. Latest Hidden/dead/unknown and early-clamp **not observed** in this scenario                         |
| Seven Hub players           | Free-flight16 phases; settings236 checks; pad movement/reconnect; native account HTTP/UI; engine13 real callback probes; collection36species+9junk; original cockpit124meshes/five native render textures PASS          |
| Haven                       | 174.789297574s /17,911.359964862m, ordinary two-leg roundtrip/two recoveries plus separately labeled Haven recovery probe; zero rendering errors PASS                                                                   |
| Breacher skills             | 6.199437616s; real virtual F/R/C, three positive own server cooldowns, before-ACK local Ram, pre-reconnect ACK90>=last skillseq68, same-pilot recovery PASS                                                             |

Receipts: [combat](native-combat-smoke.json),
[independent isolated PCM](native-combat-audio-acceptance.json),
[remote transform](remote-render.json), [Haven](native-sector-smoke.json),
[skill preservation](native-skills-smoke.json).
Combat smoke alone drove normal flight, input/fire, ACK, reconnect and exit;
passive audio/remote observers neither drove gameplay nor changed its exit status.
Process exit0 **and** both fresh combat/PCM receipts were required.

Callback PCM is from combat-only AudioSource children, not generated DSP buffers,
Play() counts, engine/music/master mix. Only pristine first-use sources count.
The tap does not mutate samples or use Unity APIs/locks/JSON/allocations on the
audio thread. Placement relative to source.volume/BUS/listener/device gain is
**unknown**: nonzero callbacks do not prove audible post-gain volume, mute, speaker
output, browser PCM or timestamp-precise device latency. No such claim is made.

## Real-build profiles — software renderer, not hardware acceptance

Linux6.18/Ubuntu24.04, i9-13900F,1280×720 OpenGLCore/VSync1, Mono Development,
**llvmpipe LLVM20.1.2 software GPU** and private Xvfb/Pulse nullsink. Shared CPU
and differing scenes make this **not a controlled before/after benchmark**.

| Metric p50 /p95 /p99           | Combat(3,566frames)                             | Pad(701frames)                               |
| ------------------------------ | ----------------------------------------------- | -------------------------------------------- |
| Frame ms                       | 15.7652 /26.7549 /37.6278                       | 15.2923 /24.8583 /34.8804                    |
| CPU frame ms                   | 15.7571 /26.5189 /36.8733                       | 15.2584 /24.8577 /34.8812                    |
| Main thread ms                 | 15.7628 /26.6735 /37.3010                       | 15.2816 /24.7354 /31.8365                    |
| Peak Unity allocated bytes     | 130,284,217                                     | 106,964,594                                  |
| Peak process working set bytes | 1,060,884,480                                   | 783,466,496                                  |
| SOFTWARE sample→LateUpdate ms  | 5.8944 /15.5722 /24.7662(147samples,max75.2519) | .6502 /1.4562 /2.7784(369samples,max10.8222) |

GPU/render-thread timing is **unavailable**, not zero. Software input sampling
is **not physical event→photon latency**; the combat run includes overlay/smoke
scheduling. Max startup frame3,024.921ms retained, not hidden as a warm-frame result.
Combat login completion3.725272s; CSV `world_ready_s`4.324415/44.213206/51.772953
marks network-complete plus mesh scheduling, **not first-present/interactive load**.
Hardware GPU/CPU attribution, frame-present loading distributions, physical input/
audio latency and representative crowded/combat/fishing soak remain outstanding.
[Raw combat profile](combat1-profile.csv.gz), [summary](combat1-profile-summary.json),
[raw pad](pad1-profile.csv.gz), [summary](pad1-profile-summary.json).

## Offline/source/Editor checks and preserved failure

- Actual installed Core sound/event mapping, own/remote/salvo/replaced beams,
  twelve rejected events, both capacities, full-pool replacement, reset/stale
  generation and real Session.Incoming→Game.Pump offline checks PASS.
- Executed original JS:10 component definitions,72 independent dry sine samples,
  four rates,20 finite dry buffers; default source/hash verification PASS. This
  is parameter/dry-math evidence, **not WebAudio rendered-PCM parity**.
- Genuine Unity C#9 references:80 player sources/172 references,80 Editor-context
  sources/218 references,22 Editor tools/254 references PASS; inputs unchanged.
- All standard real Editor preflights PASS:14 actor models/zero skips/five semantic
  negatives,16 WorldView cycles/far-origin, layers28+29, fonts/input/combat shader/
  resources, original cockpit124meshes/five render textures. New actual drawn
  position checks reject before-Draw/own/new-receipt-motion/nonfinite/unknown-V/
  unknown-flags/respawn/id-reuse misuse; latest hidden/dead audio checks PASS.
- Full current-Core movement/docking/reverse81,600steps/2,720checkpoints;
  270 adversarial, recorded wire/ACK, station/HUD/cockpit/input-wheel;
  skills33/fit40/skill-flight442 matched+six explicit blocked old owner frames;
  remote291 and portable combat/actor/life regressions PASS. Real local-auth
  protocol1.0..1.5+legacy and unit151/151 plus all five staged groups PASS.
  -41 reviewed exact source pins PASS; only changed native Game/CombatPresentation/
  WorldView/new DSP entries refreshed after review, original JS/server/protocol
  unchanged. Source checks/required commit hook PASS.
- **Initial player-candidate check FAILED closed**: final audio-current worker
  improved main-thread configuration dispatch and finite prior-draw guards after
  the PCM worker captured its future preimage. Exact diffs reviewed; no worker
  output/old preimage blindly re-pinned. Final four-file intent installed, unchanged
  Host PCM intent and six PCM voice hunks rebased surgically; real installed-source
  compile/build/player passed afterward. [Integration notes](INTEGRATION-NOTES.md).
- Minor inspection-only `summarize-profile --help` failed because that tool expects
  a CSV, not a help flag. No source/data change; profiles rerun with actual CSVs.
- Unity emitted missing optional headless-entitlement diagnostics, but licensed
  Editor build completed/exited0 with preflights and actual graphical players
  passing. This is not evidence of Windows/console modules or licenses.

## Visual inspection and incomplete work

The [actual kinetic frame](native-combat-own-f-kinetic.png) was visually inspected:
original blue/white voxel ship, source-colored voxel rocks, Drift panorama/gate
and native HUD; no obvious pink/missing-shader output in this frame. Large empty
sector panel, label/banner overlap, sparse/unpolished effects and overall HUD
composition remain incomplete. Read-only skill cards are expected in this1.4
combat scenario, not1.5 skill acceptance. This is not a same-snapshot/pixel-aligned
browser comparison or full visual parity acceptance.

Rocket/mag actual socket audio, predicted own-shot timing/overheat, remote audio
contention/soak, convolution/compressor/full mix, all hit/impact/death/turret/skill/
lock/UI/mining/fishing/rope/whale sounds, target/aim integration, full mining/
fishing/social/ranked/tutorial/remaining UI and physical-device/hardware acceptance
remain open. [Full checklist](../../parity/FEATURE-CHECKLIST.md),
[platform roadmap](../../ROADMAP.md). Windows build support remains **not installed**;
macOS unbuilt; Xbox/PlayStation/Nintendo approval, NDA SDK/modules/licenses/devkits,
hardware testing and certification unavailable/unverified. Desktop output is not
console compatibility. No anti-cheat, lobby/cloud-hosting or proprietary SDK
integration is claimed.

## Runnable package and independent extraction: both outcomes retained

[Local run/build instructions](RUN-LINUX.md). Archive
`QUB3-Native-Linux-combat-audio-6fb955f.tar.gz`,149,234,669bytes,
SHA256`afca5e501509ee54dac3512f72378833c22a5777a71b41720c3f91531973addb`.
All197 original/copied/independently-extracted runtime hashes match; both OFL
font licenses included, only two `_s.debug` files omitted. Local development
preview only, not release/store/public redistribution approval.

**First extracted run:** process0, ordinary combat51.877107094s, same-pilot
recovery and16,014 remote comparisons/176frames/zero transform errors PASS.
The **audio gate FAILED**, with zero pristine kinetic recordings and reason
`lost Drift scope before PCM acceptance`. This receipt does not distinguish
source reuse, key debounce or another admission/timing cause; no claim that the
kinetic sound actually played/audibly failed is justified. The strict first-use
observer intentionally cannot accept reused/evicted-source attribution.
[Failed PCM receipt](extracted-combat-native-combat-audio-acceptance.json),
[first combat](extracted-combat-native-combat-smoke.json).

**One fresh unchanged retry:** same extracted executable, new disposable server
and capture/preferences. Both ordinary combat/ACK/same-pilot recovery and isolated
laser+kinetic real callback gates PASS. No source, pool size, first-use rule,
threshold, fixture privileges, playback or silence/mute guards were changed.
[Retry PCM](extracted-retry-combat-native-combat-audio-acceptance.json),
[retry combat](extracted-retry-combat-native-combat-smoke.json).
This is **one pass and one refusal**, not robust contention/reliability acceptance.
The failed attempt remains counted, not replaced by the retry. Further diagnostic
observability and busy-scene/long-run audio acceptance remain open.

## Remote CI blocker

Source draft41 runs48974887977/48974887960 produced10 failed jobs with **zero
executed steps**. Actual annotations report failed account payments/spending
limit. [CI receipt](CI-STATUS.json). CI did not pass and did not execute the new
portable tests; only the named real local checks are accepted. Evidence-push CI
must be checked separately, not inferred green from local tests.

Retry ordinary combat51.581559891s/3,990.653141057m and15,287 remote comparisons/
172frames/max0m+0°/zeroerrors; fresh extracted controller recovery also PASS.
All497 normalized Unity inputs stayed unchanged across both extracted combat
attempts and the extracted pad run; [final readback](source-readback-extracted.json).
All owned fixture processes were stopped by their helpers; no live service used.

## Shared journal

Entry`2026-12-12-native-combat-audio-01` was saved and read back at
2026-12-12T15:19:40.793Z, MarkdownSHA256
`febbfa7d0296c721b9c83f61928a7514cd7e34f3759fa6286e2b5653ee44c001`.
[Receipt](JOURNAL-RECEIPT.json). This records substantive local work, failures,
remaining parity and platform blockers; a journal deposit is not deployment
permission. Future peer modules remain output-only until separately integrated.

Evidence bookkeeping correction: the initial on-disk manifest also listed seven
ignored raw `.log` copies which Git correctly did not stage. Those copies are
preserved in the local output directory, not committed. The corrected manifest
is checked against **Git-tracked files**, not just on-disk files; logs remain
excluded per repository policy. No gameplay, receipt values or artifact changed.
