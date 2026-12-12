# Native compact-HUD checkpoint — December12,2026

**Partial native presentation repair, not full QUB3/HUD parity.** Source
`a8e2d61181d77ee534baae24b2171bdbe2efa18e`, development branch
`dev/native-hud-layout-20261212`, [draft42](https://github.com/Its-Mr-Y/qub3/pull/42)
stacked on audio draft41/evidence5570cd4. Source required hook passed; exact SHA
backed up. Reviewed main remains`2b67c77bc6be24b82cf0e39433f7974e25cbb277`.
No merge/main/deployment/live accounts/saves/store actions.

## Implemented

Only small drawing changes in NativeHUD/SectorNavigation plus new HudLayoutIntent:

- Current cargo y14..66 and generic notice y45..72 overlapped; notice is now74,
  leaving8 **logical** units. Hub/no-cargo keeps45. No visibility/text/route change.
- Supplemental navigation retains its raw-screen host anchor/360width/210maximum
  and every previously admitted arrival/gate. Actual box33+24arrival+44gate rows:
  one gate77, one+arrival101, four gates still fit210, arrival alone fits57.
- The reviewed initial35-base candidate was rejected by independent compiled
  boundary counterexamples; installed final helper uses33, not35.
- No Core, Host, input, wire, clock, authority, mesh/layer/font/audio changes.

[Bounded contract](../../parity/HUD-LAYOUT-CONTRACT.md),
[installed-source tests](../../../tests/HudLayoutChecks/README.md).
This is **native supplemental layout**, not an original CSS guide or complete
notice/cargo/safe/cockpit policy port. Full original center/bignote routing is
separate. Other labels/banner overlaps and small-screen readability remain open.

## Actual build and preservation

Unity6000.0.62f1 Linux Mono **Development build1**, real graphical players, not
Editor screenshots/browser/Electron. All499 Unity Assets/Packages/ProjectSettings
inputs frozen/read back unchanged over **twelve** serial players; only afterward
10 known metadata/settings trailing-space rewrites restored to exact HEAD.
[Readback](source-readback-viewports.json), [normalization](metadata-normalization.json).

| Gate                        | Actual result                                                                                                                                                                    |
| --------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Ordinary combat             | Hub→Drift50.381071256s,15virtual mouse/trigger phases, own server laser+kinetic, ACK and same-pilot recovery PASS                                                                |
| Remote motion               | 14,601 comparisons/176distinct Driftframes/max0m+0°/zeroerrors; interpolation+extrapolation PASS                                                                                 |
| Seven Hub players           | Free-flight16phases/settings236/pad movement-reconnect/accountsHTTP/engine13realcallbackprobes/collection36species+9junk/cockpit124meshes+fiveRT PASS                            |
| Haven                       | 176.185315014s /18,064.971183796m; ordinary two-leg roundtrip/two recoveries plus separate Haven probe, no rendering errors PASS                                                 |
| Breacher                    | 5.838244345s, F/R/C/three positive own timers, before-ACK local Ram, ACK88>=skillseq67, same-pilot reconnect PASS                                                                |
| Extra native render sizes   | 640×360 and1920×1080sector-enabled virtual controller movement/reconnect/process0 PASS; **not complete UI acceptance**, see defects below                                        |
| Independent strict PCM gate | **REFUSED** this original combat run, status1. Functional combat success is NOT an audio-gate pass. Failure retained; no audio code/pool/threshold/fixture/playback guard change |

[Combat](native-combat-smoke.json), [remote](remote-render.json),
[Haven](native-sector-smoke.json), [skills](native-skills-smoke.json),
[failed PCM](native-combat-audio-acceptance.json), [viewports](VIEWPORT-RECEIPT.json).
All12 gameplay/UI/recovery runs passed; the independent PCM refusal remains a
separate failed acceptance gate, not silently counted as a complete audio pass.
Cause (reuse vs debounce/selection/timing) cannot be discriminated from this receipt.

## Actual frame inspection

[Real kinetic frame](native-combat-own-f-kinetic.png): original voxel ship/rocks,
Drift panorama, arrival+one gate retained in the now compact top-right panel.
Source intended x890/y130/w360/h101; strongest bottom-region PNG row transition is
at231(mean absoluteRGB29.1294), versus the old210px box. CRC-checked actual PNG
[inspection receipt](actual-panel-inspection.json); visually inspected, no generated
comparison image. This is **not** a pixel-aligned browser test/full UI geometry
proof. Generic cargo/notice separation is tested as actual installed helper math;
a positive timed-notice native screenshot is **not** claimed.

[640frame](640x360-native-hub.png): raw supplemental panel crosses the ship/reticle
and traffic-label area, and scaled main HUD text is very small. These are real
remaining readability/overlap defects despite passing controller/reconnect.
[1920frame](1920x1080-native-hub.png): panel stays top-right but font/scale consistency,
labels/banner and complete source parity are not accepted. The1920 native window
rendered beyond the private1280×720 Xvfb desktop; this is not a physical1920 display
or peripheral check. Neither image is a same-snapshot browser comparison.

## Independent runnable package

Archive`QUB3-Native-Linux-hud-layout-a8e2d61.tar.gz`,149,233,882bytes,
SHA256`8451e2a6b4aa3aebf012c60503d076293a8bd1fe212db9646f0514d1bcbacf02`.
All197 original/copied/extracted runtime hashes match; two OFL licenses included,
only two `_s.debug` symbols omitted. Local debuggable preview, not signed/released/
public-distribution/store approval. [Package](PACKAGE-RECEIPT.json),
[readback](package-readback.json), [run/rebuild](RUN-LINUX.md).

Actual independently EXTRACTED combat51.414513691s/3,913.416269597m, normal ACK/
same-pilot recovery,14,248remote comparisons/173frames/max0m+0°/zeroerrors PASS;
85latest-Hidden checks observed, dead/unknown/earlyclamp not observed. This extracted
run ALSO passed the separate pristine laser+kinetic real callback gate, without
source/guard changes. [Extracted PCM](extracted-combat-native-combat-audio-acceptance.json),
[combat](extracted-combat-native-combat-smoke.json),
[remote](extracted-combat-remote-render.json). Fresh extracted pad recovery PASS;
all499 normalized Unity inputs unchanged afterward:
[source readback](source-readback-extracted.json).
One original refusal plus one extracted pass is **not robust contention/reliability
acceptance**. Callbacks are not post-gain/mute/speaker/bit-identical WebAudio proof;
all audio limitations from[the audio contract](../../parity/COMBAT-AUDIO-CONTRACT.md)
remain. Failed original receipt is retained, not overwritten by the extracted pass.

## Actual profiles — software GPU only

Linux6.18 Ubuntu24.04/i9-13900F/llvmpipeLLVM20.1.2 **software GPU**, OpenGLCore,
VSync1/Mono Development/privateXvfb+Pulse nullsink. Not controlled before/after
benchmark, hardware budget or physical peripheral/display/audio evidence.

| p50/p95/p99                    | Combat1280×720(3,488frames)                   | Pad1280×720(658frames)                    |
| ------------------------------ | --------------------------------------------- | ----------------------------------------- |
| Frame ms                       | 16.1152/26.9446/35.9409                       | 15.6441/25.0961/82.2576                   |
| CPU frame ms                   | 16.1125/26.6804/35.8001                       | 15.6129/24.9592/41.8747                   |
| Main thread ms                 | 16.1139/26.9183/35.9213                       | 15.6429/24.9821/41.8727                   |
| Peak Unity allocated bytes     | 130,445,412                                   | 106,952,539                               |
| Peak process working-set bytes | 1,070,596,096                                 | 797,327,360                               |
| SOFTWARE sample→LateUpdate ms  | 5.8872/15.8010/23.3102(146samples,max55.6886) | .6803/1.4737/3.7138(364samples,max8.2910) |

GPU/render-thread timing unavailable, **not zero**. Software sampling is **not
physical input→photon latency**. Startup maxframes3,069.821ms(combat)/3,116.503ms(pad)
retained. Combat login3.677279s; CSV`world_ready_s`4.258224/43.918110/51.500196s is
network completion+mesh scheduling, **not first-present/interactive loading**.
Loading distributions/hardwareGPU/CPU attribution/physical input+audio latency/
crowded combat+fishing+long soak remain open.
[Raw combat](remote-combat-profile.csv.gz), [summary](remote-combat-profile-summary.json),
[raw pad](pad-profile.csv.gz), [summary](pad-profile-summary.json).

Extra software-render profiles:640×3601,016frames frame8.9195/16.7209/20.5608ms;
1920×1080487frames23.1625/34.9428/163.8814ms. See summaries; oversize virtual-window
and different runs/scenes preclude hardware/DPI/full-layout/performance conclusions.

## Source/Editor checks, failures and remaining gates

- Actual installed Core+non-Unity SectorNavigation+HudLayoutIntent188,298 checks,
  24,750 transplanted original native Draw-admission cases/11viewport scales PASS.
  No copied mock navigation/helper or full replaced source. Not actual Unity GUI/
  browser CSS/font execution. CI wiring added for this portable suite.
- Genuine C#9 references:81player sources/172refs,81Editorcontext/218refs,
  22tools/254refs PASS/allinputsunchanged. Actual Editor standard preflights retain
  14models/0skips/five negatives/16WorldView cycles/far-origin/fonts/input/combat
  resources/layers28+29/original cockpit124/fiveRT plus prior-drawn audio guards.
- Full currentCore movement/dock/reverse81,600steps/2,720checkpoints,270adversarial,
  recordedwire/ACK/station/HUD/cockpit/input-wheel, skills33/fit40/skill-flight442
  plus six explicitly blocked old owner cases, remote291/combat/actor/life/audio
  validators/source synthesis PASS. Real auth1.0..1.5+legacy; unit151/151+fivegroups
  PASS.41existing combat source pins unchanged. Required source hook PASS.
- Preserved independent strict PCM refusal, as detailed above. No playback/meter/
  threshold alteration to force a pass. It is an open robustness/diagnostic gate.
- Artifact inspection initially failed because PIL/Pillow is unavailable; no
  packages installed. Used stdlib CRC-checked PNG decoder outside game code instead.
- A broad evidence audit initially treated external BUILD-MANIFEST runtime-file
  inventories as repository files: false positives. Corrected EVIDENCE-MANIFEST-only
  tracked-file/hash audit passed; no old evidence/artifact modified. The previous
  audio manifest's seven ignored log copies were already corrected in5570cd4 and
  retained only locally, never force-staged. New evidence excludes raw logs.
- One10s inspection tool timeout interrupted its queued source-backup wrapper;
  exact-SHA idempotent retry independently verified remote/PR42 success. No assumed
  success from a background PID or partial status. No gameplay/source change.

Full original note routing/clock/death/arrival writers, CSScenter30% versus distinct
bignote50%, cargo/safe(Haven)/Hub/cockpit visibility, tiny-screen anchors/fontwrap,
Host header/error and other labels/banner/reticle/lead/lock/radar/effects remain
open. Target/mining/fishing/social/ranked/tutorial and broader game/full visual
parity incomplete. [Checklist](../../parity/FEATURE-CHECKLIST.md),
[roadmap/platform gates](../../ROADMAP.md). Windows module absent; macOS unbuilt;
Xbox/PlayStation/Nintendo platform approval/NDA SDK/modules/licenses/devkits/
hardware/certification unavailable/unverified. Desktop code is not console
compatibility. No proprietary anti-cheat/lobby/cloud-hosting integration claimed.

## CI

Source draft42 runs48992554092/48992554250 produced10 failed jobs with **zero executed steps**. Actual annotations report failed account payments/spending limit. [CI receipt](CI-STATUS.json). These are not green tests; only named local checks ran. Evidence-push CI remains a separate unqueried gate.

## Shared journal

Entry`2026-12-12-native-hud-layout-01` SAVED/readback2026-12-12T15:44:32.602Z,
MarkdownSHA256`7d10b6d1a041380b008469a85bbdefa3d67b0a700fe882883cec6f292a378fbe`.
[Receipt](JOURNAL-RECEIPT.json). Includes real defects/failures and the previous
tracked-audio-manifest correction; not deployment permission. Peer own-spawn
source855b954 is ready in its isolated development branch but not yet integrated
or player-accepted here. Other proposed modules remain uninstalled.
