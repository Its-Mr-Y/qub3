# Native free-flight input contract — bounded, not full game/input parity

Baseline: reviewed main `2b67c77bc6be24b82cf0e39433f7974e25cbb277`; continuation
`dev/native-flight-input-20261212` on sector checkpoint `54448c6`.
The Node server, existing account/progression/persistence, protocol, movement rules
and server outcomes are unchanged by this input continuation. Default negotiation
remains1.2; sector travel still requires explicit1.3. No Unity legacy networking,
client hit/damage authority or replacement account backend is introduced.

## Executed-source contract

`native/tools/flight-input-oracle.cjs` executes the pinned original browser mouse
listeners, pad polling, frame cursor and `playerCtl` free-flight/no-target lane.
It verifies645 sequential rows in `native/fixtures/flight-input.tsv` by default.
`wheel-input-oracle.cjs` independently executes the original wheel listener and
throttle setters for23 ordered event cases. Regeneration requires explicit
`--write`; it does not silently bless modified source or fixture output.

- Raw pad axes pass through the original .15 radial deadzone/exponent1.5, then
  the cursor's SECOND .05 radial remap. Native default pad sensitivity is1,
  not the earlier accidental1.5. Pad swap/inversion and global inversion remain
  distinct in the pure map; native preferences/remapping UI is not implemented.
- `NativeFlightInput` uses InputSystem `ReadUnprocessedValue()` on both sticks.
  Ordinary `ReadValue()` applies Unity's own deadzone BEFORE the browser stages
  and is incorrect. A real Editor virtual-device negative control distinguishes
  the two with moderate raw(.5,.25) axes, not only endpoint values.
- Absolute/relative mouse viewport geometry, bottom-left Unity Y to browser Y,
  initial new-device baseline, pad/mouse cursor ownership and neutral pad release
  follow the documented source no-target lane. Native polling cannot recover a
  same-position, zero-delta DOM mousemove that InputSystem does not expose.
- Q/LB and Space/South combine with OR; keyboard strafe adds to pad strafe and
  clamps. Brake suppresses boost. Arrow keys are UI/navigation, NOT flight yaw or
  pitch. Host overlay/focus/death/world-readiness guards remain enforced.
- Wheel throttle is one .1 step PER EVENT SIGN, in event order with per-step
  clamps; not proportional to magnitude and not a summed frame delta. Ten up
  events reach1; up then down AT1 leaves.9, not1. A constant-memory clamped-translation composer retains every delivered event sign
  in order without frame-sized buffering or per-frame event replay. It preserves
  stop-hold state. Finite source parity is checked to1e-12, not bitwise IEEE-754
  equality for every arbitrary double sequence.
- Real player testing found Unity merges wheel state events BEFORE `onEvent`.
  The adapter owns `disableRedundantEventsMerging=true` for its attached lifetime
  and restores the prior policy on teardown when the same settings object is
  still active. The real Editor gate proves old merged behavior(.1), corrected
  ten-event behavior(1), opposite-event order(.9), both65th-opposite-event controls, and policy restoration.
  Disabling redundant event merging increases high-rate device processing work;
  physical1000Hz/8000Hz device CPU/latency testing remains outstanding.
- Pad removal preserves source cursor ownership semantics while the native host
  applies its existing throttle safety reset; it no longer accidentally powers
  an explicitly switched-off engine back on. Native focus/reset safety is not
  claimed to be identical to every browser blur edge case.

## HUD corrections

The steering ring uses the original radius `.3*min(viewport width,height)`;
local cursor position and line use current native input, not server authority.
Skills sit ABOVE the weapon/shield row, separated by8 native pixels. Safe Hub
hides the weapon row. Tests check bounds and cursor projection at three
resolutions. Native card sizing/readability, IMGUI styling, forward center
reticle, heat/lock/target indicators and full browser pixel layout are not
accepted as identical. This is a correction of concrete overlap/order defects,
not a full HUD parity claim.

## Reproduce portable checks

From the repository root (Node and .NET8 installed):

```sh
node native/tools/flight-input-oracle.cjs
node native/tools/wheel-input-oracle.cjs
dotnet build native/tests/NativeChecks.csproj -t:Rebuild
dotnet native/tests/bin/Debug/net8.0/NativeChecks.dll --flight-input native/fixtures/flight-input.tsv
dotnet native/tests/bin/Debug/net8.0/NativeChecks.dll --wheel-input native/fixtures/wheel-input.tsv
node native/tools/wheel-burst-oracle.cjs
dotnet native/tests/bin/Debug/net8.0/NativeChecks.dll --wheel-bursts native/fixtures/wheel-bursts.tsv
dotnet native/tests/bin/Debug/net8.0/NativeChecks.dll --hud
```

The flight checker also executes1000 throttle cases. Existing81,600 movement
steps/2,720 checkpoints, recorded server frames, adversarial admission, station,
readouts and LocalAlive checks remain separate required regressions.
Multiple test projects share output directories; rebuild each project and run its
explicit DLL to avoid treating a stale apphost for another checker as evidence.

## Real development player acceptance

Build using the documented `SoundtrackBuild.Linux` command; it runs the genuine
Editor raw-axis/wheel controls as well as existing source-art/sector/font gates.
With a NEW disposable loopback server, isolated HOME/XDG_CONFIG_HOME and capture
directory, run `--native-flight-input-smoke --profile-native`. Do not combine
smoke flags. This helper creates its own virtual Mouse/Keyboard/Gamepad, queues
actual InputSystem state events, observes `NativeApp.LastCommand`, then requires
positive server ACK progress. It does not inject commands into prediction or
change server outcomes. It restores its owned devices/global background policy.
Require exit0 and `native-flight-input-smoke.json` passed with16 checks, no errors
and `ackAdvanced:true`; a pure mapper test is not a substitute.

The first actual player attempt FAILED after10 phases: ten queued wheel events
were merged and produced throttle.1. That receipt remains retained. The fix was
validated by real Editor controls and subsequent real player14-phase/ACK pass.
A later review exposed the64-event buffer bound; the final composer adds two
65th-event native regression phases and17 executed-browser bursts/400,791 events;
full current-build regression/package/profile outcomes belong in the accompanying
evidence report, not inferred here. Virtual devices/null-sink audio/software GPU
are not physical controller/speaker/hardware graphics acceptance.

## Not implemented or not accepted

Target assist/lock/lead, weapons/fishing/skills input, full binding/deadzone/
sensitivity/inversion settings UI, complete menu/text-input ownership, physical
hotplug/replug, platform glyphs, accessibility, physical input-to-photon,
network jitter/loss matrix and complete browser HUD/visual parity remain.
Windows module is absent; macOS and all console access/hardware/certification
remain unverified. No main merge, deployment, live player migration or store
submission is authorized by these development checks.
