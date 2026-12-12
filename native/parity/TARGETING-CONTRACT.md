# Native opt-in target selection / lock / lead — source implementation boundary

`--native-targeting` explicitly requests native protocol >=1.4 (`combat-fire`). The default client remains protocol1.2 and sends no target field; ordinary `--native-combat`/`--native-skills` retain `tg:0`. No Node/wire version change. The Node server resolves `tg` against its own living, opposing-team actors and owns lock, firing, projectiles, hits, damage and outcomes. The client never sends a hit or lock result.

The enabled client observes **current Game.TryRemotePose** for each remote at the same unrounded host `Time.realtimeSinceStartupAsDouble` captured *before Pump* and used by WorldView.Draw. Pump reconciliation still sees the prior-frame tether owner; `CaptureTetherOwnerFrame` remains after Pump and before any Step. The picker executes on each *admitted* Game.Step before prediction, with the original .55 cone, strict .65 hysteresis and actor arrival order. It changes the admitted command's yaw/pitch and per-slot aim only if all lead inputs are known; both projectile speeds are from effective accepted `lo.wep/wep2` (currently laser, kinetic, rocket, mag). The host retains its existing ordered wheel/cursor and frame-sampled fire buttons/shot clock; it does not pretend those are the original per-step `playerCtl` input polling. Lock progresses once after all steps, **including zero-step frames**, on the original browser HUD frame clock `min(.05, rawSeconds) || .016`, independent of the native flight `.1` cap. Negative or nonfinite host deltas are an explicit safety boundary: no local target advancement/transmission in that frame. The local lock retains original .35 cone, strict range, .9 threshold, recon/mirage modifiers and source lead-root oddities. A post-step world-projected primary lead marker, accepted name and local-lock progress appear only when source-local inputs are available. Unknown shield penetration and actor classification are not invented.

Facts policy is **original browser-local**, not an accepted server aura: the reviewed `ProposedBrowserTargetFacts` intentionally supplies `lockX = 1` for the original absent `s.lockX || 1` and uses the current predicted Siege timer (initial undefined/inactive or locally predicted). The separate strict accepted-numeric resolver still returns **unknown** without ingested lockX and is not passed a made-up server aura. Fitted weapons are not reapplied over the already effective accepted `lo`. If the effective hull/weapon ID, skill hull, remote latest typed flags/velocity/server time, spawn, scope, actor reference, world readiness or life are unknown, the dependent lock/lead/picker result fails closed rather than becoming a guessed zero. Valid source hulls come from the pinned shared catalog. The optional source picker may select a *known* enemy when its hull is unknown; this does not grant a local lock or fabricated lead, and Node validates the selected ID independently.

A same-Pump visible engine-off flag immediately clears a retained local lock even if a newer engine-on snapshot follows in the same Pump. Hidden/cloaked/dead/replaced actors, generation/world/MID/spawn changes, menus/focus/station/risk overlays, death, sign-out, reconnect and late Flush clear the sent ID to zero. No row19 other-player target or row22 health maxima are target grants. Neither local lock nor native lead overrides Node's weapon/aim validation. Host Unity changes are confined to `NativeApp` and `NativeHUD`; no Editor/player acceptance is implied by the offline C#9 compilation.

See [bounded follow-up target UI and passive development observer](TARGET-UI-CONTRACT.md) for selected projected bracket/card/bars/lead readout and the remaining browser/UI/player gaps. The present source/clock contract remains unchanged.

## Offline review reproduction

With Node24 and .NET8 available, from repository root:

```
dotnet run --project tests/TargetChecks/TargetChecks.csproj -- /tmp/target-trace.json
node tests/TargetChecks/tools/target-original-oracle.cjs /tmp/target-trace.json
node tests/TargetChecks/tools/host-clock-oracle.cjs
node tests/TargetChecks/tools/host-clock-extracted.cjs /tmp/target-host-clock
dotnet run --project /tmp/target-host-clock/HostClockExtract.csproj
node tests/TargetChecks/tools/server-target-guard.cjs
python3 tests/TargetChecks/tools/run-mutations.py /tmp/target-mutations
```

Trace/mutant paths must be disposable and owned. The first runner compiles **all installed Core**, exercises actual Game/Predictor/Session admission and emitted wire, and records actual pre/post prediction. The second extracts and executes the unchanged original browser picker, target-only `playerCtl` aim, `shared.lockStep` and `shared.leadPt` against those states. The third executes the real Node target branch with original shared targetability. The fourth compiles *scratch copies only* for five wrong-variant controls; it does not mutate shipping Game. `tests/CombatChecks/tools/pins.json` updates only changed Game and new targeting leaves, leaving original shared/client/server pins untouched. Original browser player inputs, actual server-connected target and lock under latency, real death/reconnect, rendered HUD and full weapon/assist/player acceptance remain the lead's gates.
