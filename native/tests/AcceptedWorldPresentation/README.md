# Source22 accepted-world presentation host checks

This batch composes only finished leaves utility0381, shimmerd838 and status7639
on exact source20 aeba46eb. The authors' unchanged leaf oracles are reused, not
rerun as a broad test matrix. `Program.cs` compiles **all actual Core** and drives
actual Game.Accept/Pump using the existing synthetic recorded-session fixture;
no socket is connected and no server, Editor, player, fixture or API is started.
It tests current ACK/actor/world prerequisites, finite own snapshot position/
velocity, no prediction mutation, accepted local m.sk and independent timer
clock, contradictory MID/older timestamp, malformed/omitted ob, wrong own actor,
spawn/death/left/reconnect retirement and explicit-MID full add versus unscoped
sp/add duration refusal. `host-guards.cjs` checks only new seams and preserved
protected source20 paths (including Station, Session, account livery, death/
haptics and unchanged culling masks); source pin checks remain separate.

```sh
DOTNET_PROCESSOR_COUNT=1 python3 /path/to/run-limited.py /path/to/dotnet run \
  --project native/tests/AcceptedWorldPresentation/AcceptedWorldPresentation.csproj \
  -p:UseSharedCompilation=false -- native/fixtures/recorded-session.json
node native/tests/AcceptedWorldPresentation/host-guards.cjs
node tests/CombatChecks/tools/pins.cjs
```

## Accepted data and exact limitations

- Utility `ob` is the original server team-filtered complete snapshot. Capture
  happens after the current accepted `s` actor loop, with an admitted private
  own actor, same world/generation/epoch/MID/spawn and a successfully reconciled
  own ACK lease. No hidden mines queried or inferred. Canonical typed object
  models live in Game so first snapshots are not lost before renderer subscribes.
- Original sector `s` has **no wire MID, spawn or ACK**; its current receive/
  actor/own-ACK lease is not an invented per-row correlation ID. A present MID
  must match; timestamp cannot regress. The client cannot prove an arbitrary
  delayed legacy unscoped snapshot belongs to an old match. No new protocol is
  introduced. Own smoke copies finite `s` row P/V, never prediction as server.
- Full scoped `match.ships[].prot` and explicit current-MID `e.add` full info
  supply shimmer duration. **No raw legacy `e.sp` duration is captured, queued,
  or certified by a later own ACK**. That respawn path remains unavailable until
  sufficient authoritative full info exists. Snapshot bit4 gates visuals only;
  no immunity/targeting state is modified. A delayed initial world download can
  delay first visual-duration aging relative to browser RAF: not full parity.
- Only local **accepted** `m.sk` repair/bulwark/siege timers emit skill motes;
  render dt decrements a separate presentation clock. Remote timers remain null.
  Default high rates are supported; low/medium settings mapping is absent. No
  unrelated enhanced graphics toggle is used as quality.
- Source22 never edits Build.cs or shader assets: status cubes use the existing
  Resources-retained `QUB3/FishingBasic` opaque unlit source-color/fog shader.
  Utility and shimmer load existing Resources shaders; missing/unsupported
  optional shaders warn and disable only that effect, never block world build.
- All pools dispose on WorldView.Clear; generation/epoch/MID/spawn changes clear
  transient resources; LateUpdate clears new standalone pools even when
  NativeApp stops calling Draw after left/over/disconnect. Existing
  prior-drawn death facts/haptics and mask27/28/29 stay.
  Deputy's separate mask26 change is not included in this branch.

One matching real Unity C#9/.NET Standard2.1 three-context **compiler-only** check
is performed for the complete immutable batch. This does not import shaders or
validate Editor/player, pixels, audio, hardware, frame budget, Windows binaries,
original full feature coverage or console compatibility.
