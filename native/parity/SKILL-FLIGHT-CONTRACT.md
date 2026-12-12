# Skill-aware flight, cockpit gauges and accepted profile fit

This extends the [1.5 request checkpoint](SKILL-REQUEST-CONTRACT.md), not the
protocol or gameplay authority. Default1.2, sector1.3, combat1.4 and explicit
skills1.5 negotiate exactly as before. Tool32 remains blocked. Existing Node
accounts, progression, cooldown decisions, health, damage, deployables, targeting,
teleports, catches, rewards and persistence remain authoritative and unchanged.

## Native prediction and replay

`FlightState.Skill` is an independent deep-cloned local prediction state. Own hull
comes only from accepted own match/loadout/spawn info. Original command ordering
is slots0→2, throttle/control, shared flight, world collision, then skill timer
tick. Reconciliation restores accepted `m.sk` **before** replaying pending inputs.
Missing optional state retains the previous fields as original `setSkillState`
does; legacy8/11 layouts do not zero their missing tail. Consumed values must be
finite nonnegative numbers, not coerced strings/bools. Owner IDs use safe-integer
range, not Int32 truncation. A new life does not reuse the old skill state. A same-hull equipment receipt
preserves received timers like original setLoadout; it still clears pending input
edges. Cross-hull display currently awaits fresh accepted telemetry.

Dash, Siege, Ram and active Harpoon change local flight using the original turn,
thrust, brake, boost and stop conditions. Cooldowns/effect timers are speculative
only inside movement/replay. HUD/cockpit timers remain **received** telemetry;
local prediction does not author damage, healing, protection, deployment or a
Recall teleport. Recall's second request is not vetoed by a READY display.

**Tether pull was incomplete at the skill-flight checkpoint.** Original browser
reconciliation binds `thBy` through its current `G.byId` remote actor pose. The
[remote-flight continuation](REMOTE-MOTION-CONTRACT.md) now adds scoped,
interpolated prior-frame owner binding before each forward/replayed command; it
needs no new owner-position wire field. Unknown owner is not a position at(0,0,0).
Six old controlled oracle frames still lack eligible scoped owner snapshots and
remain explicitly blocked, not retroactively claimed as six parity matches.
Separate source-executed moving-owner/capture/replay checks do not establish a
live received tether, latency or all ability-outcome acceptance.

## Native presentation

Flight cards retain the original skill names and110px outer width, with11px
wrapped names and a black alpha0.4 vertical **remaining** cooldown fraction.
Original glyphs are binding text, not progression SVG artwork. Current paired
F/Y, R/UP, C/LEFT labels still differ from the browser's active-device/custom
binding presentation; that is an open fidelity gate.

The cockpit abilities texture replaces placeholders with the three accepted
names, binding labels, status/ceiling seconds and a horizontal **recovered**
`1 - remaining/cooldown` gauge at the original78+82*i row layout. READY is cyan,
ACTIVE white and COOLDOWN amber. Unknown/dead values never become full READY
gauges. Minor versions without skill intent remain labeled read-only. Five
projected textures,124 original canopy meshes and reserved layers28/29 are kept.
Native text rasterization/materials and browser pixels are not identical.

## Accepted fit is not permission

Only welcomed server `profile.fit` is ingested: welcome, full prof, successful
pname/tutdone, left.prof, and partial cg.fit. Missing full fit clears to UNKNOWN;
a cg omitting fit retains the previous snapshot. Missing individual slots are
UNKNOWN; explicit null is EMPTY. Arrays, bools, objects or blank consumed IDs
fail closed. Generation/disconnect/refusal and a new welcome reset the view,
including same-pilot reconnect. The exposed `IFittedFitView` is read-only.

The50 baked CRAFT names/slots are labels only and require the exact local catalog
fingerprint and successful server station/catalog negotiation. Unknown or
wrong-slot IDs remain raw/unverified. Empty is not an equipped item. Stored
profile fit is distinct from effective weapon loadout. Vault ownership, ship
flags and displayed labels grant no rig/tool/fire/fit authority. Fitted UI and
real equipment-change acceptance remain separate work.

## Reproducible checks and actual-player bounds

```sh
node tests/SkillFlightChecks/tools/skill-flight-oracle.cjs
dotnet run --project tests/SkillFlightChecks/SkillFlightChecks.csproj
node tests/FitChecks/tools/fit-profile-oracle.cjs
dotnet run --project tests/FitChecks/FitChecks.csproj
dotnet run --project tests/SkillChecks/SkillChecks.csproj
node test-support/run.cjs --suite=native-protocol
```

The flight oracle executes immutable original browser/shared functions:442
matched frames of448, six unresolved-owner frames explicitly blocked, seven
wrong-order/mask controls and two pending replays. Fit tests use original server
migration/pubProf and50 CRAFT labels with40 current-Core ingress checks. The33
request/presentation checks include optional legacy retention and strict numeric
ingestion. Pure C# tests are not socket, Unity or physical-input acceptance.
Recorders verify fixtures by default; `--write` requires deliberate source review.

A development player built with `--native-skills-smoke` uses real virtual
InputSystem F/R/C and observes three distinct admitted requests, received server
timers, final-command ACK and normal same-pilot recovery. For the four
flight-affecting hulls, it separately samples the actual predictor field, request
sequence and LastAck: positive **before ACK** proves a bounded local prediction
observation; positive only after ACK does not. It also records the received five
fit slots; default empty fits do not prove real fitted-equipment integration.

To select equipment for one new synthetic pilot only:

```sh
node native/tools/local-server.cjs 18092 --skill-hull-fixture interceptor
# Build normally, then run against that disposable loopback server:
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-interceptor \
  native/Unity/Builds/Linux/QUB3-Native \
  --native-server http://127.0.0.1:18092 --native-skills-smoke --profile-native
```

Add `--native-skills-cockpit` to the development smoke to send a real V edge
after positive cooldowns and let the existing read-only canopy/texture observer
capture before normal recovery. No direct view or gameplay state is written.

The helper validates an exact original SHIPSKILL hull, rejects combat-fixture
combinations and checks that the save contains only its newly-created pilot.
It changes that synthetic pilot's offline owned hull/clean loadout/selection
flags before restarting the original authoritative server. Existing station
resource seeding remains explicit. No HP, protection, position, AI, cooldown,
ability outcome or imported/live data is altered. Use a fresh fixture for each
hull; never point it at player saves. Request/timer/recovery coverage of every
hull is not every skill's effects/hits/visuals or full feature parity.

Actual Linux builds and profiles require their own evidence receipt. Software
llvmpipe is not a physical GPU budget; CPU/render/GPU availability and loading
semantics must be reported honestly. Physical device-to-photon latency, Windows
build module, Mac hardware and all console access/certification remain open.
