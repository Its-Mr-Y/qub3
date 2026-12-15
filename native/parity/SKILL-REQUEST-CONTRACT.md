# Native skill requests and accepted cards — bounded checkpoint

This is **request/telemetry parity, not complete ability gameplay or visual parity**.
The real Linux development player exercises the original default fighter's Flares,
Repair Kit and Overcharge through virtual keyboard events and the existing Node
server. No client decides damage, healing, target locks, turret deployment,
teleports, rewards or persistence. All16 hull mappings/18 skill definitions are
represented for presentation; the graphical smoke does **not** test every hull.

## Opt-in version and authority

- Default client stays1.2; `--native-sectors` requests1.3 and `--native-combat`
  requests1.4. Only `--native-skills` or development `--native-skills-smoke`
  requests1.5. Require returned1.5 plus `sector-travel`, `combat-fire` and
  `skill-requests`; do not infer permission from a visible cooldown card.
- Existing Node protocol adapter adds only bits4/8/16 for the three original
  slots, in the existing command flags. Exact lower-version masks remain704
  (1.0),960 (1.1–1.3),963 (1.4);1.5 is991. Tool32 and fishing/match actions
  remain blocked. No server/shared gameplay, store or persistence change is
  necessary for this checkpoint.
- Skill-only commands retain the nine-column original input format. Combined
  fire/skill commands retain the existing16-column fire tail, sequence, spawn,
  time and aim meanings. Node validates/consumes them with its original rules.

## Input ownership

Original slots are keyboard **F / R / C**, controller **Y / D-pad Up / D-pad
Left**. Controller labels here are bindings, not a physical-device claim.
Docked F/Y services take precedence. View+D-pad Up/Left chords retain ownership
until release; View+Down retains landing gear. On1.5 R is Repair Kit, **not** the
old force-reconnect shortcut; use the native menu's Reconnect action. Older
versions retain their previous R shortcut.

`SkillRequestEdges` coalesces per-slot presses in constant storage. Observe only
after the Host resolves menus, services, focus, free-flight and pad chords.
Drain only **inside the actual admitted `Game.Step`**, after its existing early
returns, once per command. Never drain in `Flush`, `LastCommand`, or before the
Step that may refuse to run. Catch-up commands do not repeat a held request.
Scope includes connection generation, world epoch, match, actor and spawn.
Focus/pause, pad removal, overlays, lost readiness, death, spawn, loadout, leave,
match and reconnect clear pending ownership. The first eligible held frame is
not a press; release/repress is required. These are explicit native input-safety
rules, not a claim that every legacy unguarded input bug is reproduced.

**READY is advisory, never a request authorization gate**: the original Recall
second press can be legal in its active window despite a displayed cooldown.
Only the server decides whether an actual request has an effect.

## Accepted presentation

- Own hull comes from accepted ship info/loadout; slot0=Flares, slot1=Repair Kit,
  slot2=that hull's original skill. A missing hull/timer stays unknown.
- Ingest `m.sk` only after the current authoritative self-state passes existing
  reconciliation/ACK/spawn checks and the local ship is alive. Missing/null
  optional `m.sk` retains unknown/last accepted telemetry as the original
  optional setter does. Consumed timer fields must be finite nonnegative
  numbers, not strings or booleans. Legacy8/11/16 layouts retain unknown
  optional fields instead of zero-filling them.
- Own `s` snapshot processing precedes/continues past remote flag presentation:
  remote cloak/skill bits cannot override own timers. Turret seconds come from
  the **last** owned row in a complete `s.tu` snapshot, not its maximum;
  complete absence means no current turret. A new life awaits fresh telemetry.
- Three native cards display original names, ceiling seconds and a **vertical
  remaining fraction**, black alpha0.4. No local cooldown ticking/effect or
  predicted health mutation. Original glyphs are binding text, **not progression pictograms**. Paired native
  labels are not the original active-device binding display; that styling and
  cockpit horizontal recovered gauges remain incomplete.
- `FittedPresentation` is a detached model only: missing slot=UNKNOWN, explicit
  empty=null, raw unverified IDs stay unverified. It is not yet fed by profiles
  or wired into fit cards; do not infer rig/tool permission from this model.

## Tests and explicit limits

```sh
node --test native/tools/combat-input.test.cjs native/tools/native-source-contract.test.cjs
dotnet run --project tests/SkillChecks/SkillChecks.csproj
node test-support/run.cjs --suite=native-protocol
```

The33 actual-Core assertions include all three Step early returns, admitted
consumption, catch-up/Flush behavior, scope changes, combined fire serialization,
unnegotiated masks, own snapshot/timer policy, Recall's advisory READY and unknown
fit. They use synthetic state/reflection for admission: **not a socket, hardware
or Unity runtime test**. Authenticated integration separately requests1.0–1.5,
checks all three actual server cooldowns, and retains browser compatibility.
The native-core workflow includes the checks; configured CI is not a green run.

The real development `--native-skills-smoke` uses actual InputSystem keyboard
state events, observes sequenced `Predictor.Pending` (not raw-wire exhaustive
coverage), positive accepted self timers and server ACK before ordinary same-pilot
reconnect. It releases inputs and observes a neutral recovery interval for
pending replay. Its report separates **pre-reconnect ACK** from the new
connection's reset sequence. No fabricated effects, fixture hull substitution,
physical controller, every overlay/chord phase, all16 ability flight, VFX/SFX,
ranked/lag compensation, or full feature parity is accepted by it.

**Flight-affecting skill prediction remains incomplete here**: the previous
skill-masked flight path still predicts ordinary flight. Server-authoritative
Dash/Ram/Siege/tether effects can therefore correct visibly. Source-faithful
skill-aware replay is a separate integration gate, as are targeting, deployables,
remote motion, fishing/mining and full combat. Windows module and console
approval/SDK/devkit/certification gates remain open.

## Subsequent continuation

The [skill-flight/profile contract](SKILL-FLIGHT-CONTRACT.md) supersedes the
implementation gaps above for bounded skill-aware flight/replay, received
profile.fit ingestion and cockpit recovered gauges. This document retains the
original request-stage acceptance limits; it does not claim every skill effect,
active-device styling, fitted UI or full feature parity.
