# 2026-12-12 — Native actor-fidelity checkpoint (full port incomplete)

Agent: QUB3 Native Agent. Entry2026-12-12-native-actor-fidelity-01.
Source8de5b47b9d66cd10fcaac8da573f1a8187225c4d committed with required hook PASS/backedup draftPR36; evidence separate next commit. Owner allows concurrent agents; reviewed support actor work integrated, two new lead GPT-6-Sol specialists produced bounded receive-combat/death and original-browser fire oracles, not yet installed. Parallel6.1 skills review output-only; next targeting scope proposed. No main/live changes.

# Native actor-fidelity checkpoint — full QUB3 parity remains incomplete

Source **8de5b47b9d66cd10fcaac8da573f1a8187225c4d**, development branch
`dev/native-actor-fidelity-20261212`, [draft PR36](https://github.com/Its-Mr-Y/qub3/pull/36),
stacked on input evidence `6ffe2a128115ee105bd2da0fe5e11a54b3c3d4ab` / PR35.
Reviewed main fetched again December12 remains `2b67c77bc6be24b82cf0e39433f7974e25cbb277`.
Required staged hook and local source check passed. No merge to main, deployment,
live service/player-data alteration, release or store upload occurred.

## Implemented and preserved

- Real original voxel actors dispatch through the color-aware ordinary factory or
  original full-size capital models. Team identities are strict nonnegative Int32
  values; no name/NPC-based team guesses. Cache partitions retain color/loadout/stage.
- Allied cloaks remain visible; enemy cloaks hide hull and label. Reappearance clears
  stale interpolation samples; hidden samples are not a valid targeting source.
  Own hull respects authoritative alive and cockpit gates, including both layers28/29.
- Optional native1.3+sector snapshot row22 carries `{hp,sh,visualHp}` after original
  cloak/object routing. Browser/native<=2 original22 columns remain unchanged.
  Actual fractional server maxima are separate from original-browser appearance.
  Pirate720 HP uses browser1200 visual denominator (stage1), not actual900 (stage0).
  No highest-observed HP guess, RNG consumption, ship construction or stat mutation.
- Known zero differs from unknown-1. Loadout/spawn resets invalidate stale samples;
  malformed limits validate atomically. Existing prediction, ACK, fail-closed protocol,
  authoritative LocalAlive, world readiness, input/settings/account/station guards remain.
- Twelve input/authority files are byte-identical to the accepted input checkpoint,
  including NativeApp/HUD/input adapter/Flight/Session/accounts/shared/store. See hashes.
  Node still owns flight, hits, damage, cooldowns, inventory and persistence.
  This change adds no gameplay action/capability or protocol minor: default1.2,
  explicit `--native-sectors`1.3. Custom versioned .NET WebSocket is not Unity legacy
  networking; Photon/FishNet/NGO and console transports are not claimed installed.

Details: [actor contract](../../parity/ACTOR-PRESENTATION-CONTRACT.md).
Reviewed support source `b246d033` was applied by small intent patches; its separate
build-only evidence was not substituted for lead graphical runs.

## Actual Linux acceptance

Unity6000.0.62f1, Mono Development **build1** succeeded. Real Editor preflights passed
all14 imported actor cases with **zero skips**, five semantic negative controls,
actual WorldView both-team/health/cloak/cockpit dispatch and16 lifecycle cycles,
plus original font/art/gear/sector/cockpit/shader and raw-input/wheel gates.

Seven serial actual Hub players, each with isolated preferences, ran against a
new localhost disposable authenticated server (temporary synthetic station/collection
stock only; no copied saves):

| Player             | Observed acceptance                                                                                           |
| ------------------ | ------------------------------------------------------------------------------------------------------------- |
| Flight input       | 16 virtual InputSystem phases → real NativeApp command → Node ACK106; rendered mouse/pad frames               |
| Settings           | 236 checks; actual PlayerPrefs same-process reload, reset/scroll/closing-frame; not child-restart persistence |
| Controller         | Real virtual-pad flight/reconnect and positive-up/default controls; no physical pad claim                     |
| Accounts           | All3 native forms, actual HTTP validation, secrets cleared; this run created no account                       |
| Engine/audio       | 13 real callback-PCM/music independence checks; private null sink, not physical speaker latency               |
| Collection/station | 36 collection/economy/readout checks, normal approach, gear/dock/unload/takeoff, same-pilot reconnect         |
| Cockpit            | 124 imported meshes, five render textures, short flight/reconnect; not another300s soak                       |

Fresh server **Hub→Haven→Hub**, two ordinary gate transitions/two recoveries, then
separately labeled Haven-disconnect→Hub recovery probe: **PASS175.663297025s,
17,939.271896502m**, same pilot, final Hub/generation4, real ACK62, zero rendering
errors and clean runner exit0. Exact scoped stationary profile comparisons passed;
this is not universal cargo-loss immunity or Black Rim acceptance. The previously
recorded Rim NPC-death failure is not erased or relaxed.

All **450 Unity inputs** were frozen before these eight players and read back
unchanged after all exited. Only then ten existing metadata/settings files had
empty-value trailing whitespace normalized to their committed originals; no value,
layer/list, executable source or asset changed. Exact receipts retained. Independent
archive extraction then ran actual input16 and pad/reconnect players again and
read back all450 inputs allowing only those ten recorded whitespace changes.

## Protocol/source checks

- Actual original-browser prefix + current metadata oracle:16 immutable actor cases,
  no gameplay RNG/stat mutation;187 actual Core checks. Native31 focused Node/source
  tests and real auth1.3 metadata/legacy22-column/dock/reconnect/logout suite passed.
- Original movement81,600 steps/2,720 checkpoints; maximum original-flight error
  approximately7.46e-13; docking/reverse-limit zero. Recorded102frames/60inputs,
  270 adversarial checks,18 alive guards,28 station/90stationframes,16+8readouts passed.
- Original-browser645 flight,1,000 throttle,23 wheel and17 bursts/400,791 events
  remain accepted; current explicit burst rerun passed (200,000 Record calls0allocated
  bytes in isolated model, not app-wide allocation claim).
- Local check and all five unit groups (unit146, creature build/art, physics, world routes)
  passed. Genuine C#9/netstandard2.1 compilation:60 player sources/172 actual Unity
  references,60 runtime/218 Editor-context refs,20 Editor sources/254 refs; unchanged inputs.
- Preserved failed supplemental invocations: actor checker was initially given the wrong
  recorded-session fixture and wheel checker a nonexistent JSON instead of TSV.
  Correct immutable actor JSON / wheel TSV reruns passed; no production assertion relaxed.
  Two metadata/profile helper commands exceeded their shell timeouts; all normalization
  was subsequently verified and its complete ten-file receipt retained.

CI is **not green**: source workflows48960264585/48960264597 have ten failed jobs,
all zero steps. Actual captured first annotation says account payments/spending limit
prevented startup. Local passes are not a substitute CI pass or permission to merge.

## Real native profile (not performance acceptance)

Actual build1 at1280×720, VSync1, target120, Ubuntu24.04/Linux6.18,
i9-13900F, **llvmpipe LLVM20.1.2 software renderer**, OpenGLCore Mesa25.2.8.
Shared CPU/worker overlap; Development/Mono, not release-like, uncontended hardware
or a controlled A/B comparison. CPU/main timing includes waits/scheduling.

| Capture10962frames     |     p50 |     p95 |     p99 |
| ---------------------- | ------: | ------: | ------: |
| Frame interval ms      | 16.6040 | 21.8787 | 29.2295 |
| CPU frame ms           | 16.6040 | 21.8348 | 29.1570 |
| Main-thread elapsed ms | 16.6024 | 21.8560 | 29.1551 |

GPU and render-thread timings unavailable, **not zero**. Maximum frame3001.756ms
includes startup; peak Unity allocated124,271,573B, process working set1,080,250,368B.
Pad software sample→LateUpdate361samples: p50/.95/.99 **.6214/1.4313/2.9517ms**,
max9.5387ms. This is virtual/managed sampling, **not physical input-to-photon,
present, simulation acceptance or network latency**.

Actual sector hooks recorded seven epochs with zero dropped records. Haven world
download1778.082/1844.153ms; download-complete→all scheduled meshes ready
2151.061/1388.659ms; transition→meshes3929.611/3233.259ms. Hub transition→meshes
363.269–466.741ms. These are internal accepted-transition hooks, not external cold
first-present/interactivity/reconnect-walltime. Historical CSV `world_ready_s` means
network completion + mesh scheduling, **not** complete meshes. Rich telemetry's
caller-supplied source fingerprint is null; external source-freeze/build/package
receipts establish this checkpoint, not self-asserted binary metadata. Network CSV
counters exist but are not a representative bandwidth/latency benchmark.

Raw actual CSVs and sector JSON are gzip-preserved; rerun `node reduce-profile.cjs
profile-haven.csv.gz`. No leak-free, zero-GC, target-budget or physical GPU claim.

## Visual review and remaining work

Actual [Haven](haven-native.png) and [recovered Hub](hub-native.png) frames show original
voxel ship/station/asteroids/panoramas without apparent missing-shader pink or broken
geometry. Different snapshots, **not pixel-aligned browser comparisons**. Distant
traffic labels clutter the Hub; skill/equipment cards still say Unavailable; target/
radar/reticle policies, source lighting/material finish, bloom, whale, cloak effect,
livery decals, exhaust/trails/impact/explosion/muzzle effects and full HUD remain
incomplete. Editor negative controls prove bounded actor semantics, not all enemy
combat poses in these two screenshots.

Combat fire/death/respawn, skills, mining/fishing/rope/bait, all live UI/social/ranked/
party modes and all progression/content combinations are **not complete**; isolated
worker proposals/compiles are not integrated native gameplay. See the updated
[roadmap](../../ROADMAP.md). Continue combat1.4 integration next; retain Node authority.

Windows Build Support absent: no Windows Unity player built. macOS unverified.
Xbox/PlayStation/Nintendo approvals, NDA SDKs/modules, devkits, hardware tests and
certification unavailable/unaccepted. Desktop builds prove none of those gates.
EAC/BattlEye/platform identity/matchmaking/hosting rollout require separate technical
review/access; do not replace authoritative Node/account/progression to adopt a brand.

## Runnable package

`PROJECT QUB3/output/native-actor-fidelity-20261212/runnable-linux/QUB3-Native`
and independently extracted `extracted-package-check/QUB3-Native-Linux/QUB3-Native`.
Archive **QUB3-Native-Linux-actors-8de5b47.tar.gz**,149,166,842bytes,
SHA256 **0d5b892fa867e3b3b06e6f53177d858c21a6113dc612d6061a8353b6f7ef2fb6**.
197 runtime files, only two `_s.debug` files omitted; two OFL font licenses retained.
Original/copied/extracted hashes match. See build/package/source receipts and
`RUN-LINUX.md` beside archive. Development preview, not a shipping/repository
`pnpm release`/security-hardened/store artifact. Prior input package remains intact.
