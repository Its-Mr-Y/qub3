# Accepted own-spawn scope identity — bounded native lifecycle fix

This is a **native metadata correction**, not a browser admission-policy rewrite,
new wire protocol, target enablement, hot migration, or player acceptance record.
It changes only `Core/Game.cs`; the portable tests compile all installed Core
sources, not a test replacement Game. The originating development base is
`5570cd4e5ee6747cf6fbbca13c7e01faa8fa2bfe` (combat-audio evidence checkpoint).

## Two native defects

1. Existing accepted higher-spawn own `m` reconciliation advanced
   `Predictor.Spawn` without advancing the admitted own `RemoteShip.ScopeSpawn`.
2. The early all-actor `sp` prepass assigned own scope before the later own
   stale/duplicate-spawn guard rejected the event. A stale event could therefore
   regress metadata while leaving the accepted predictor lifecycle unchanged.

Both are metadata-provenance bugs. Consumers must not relax identity guards to
work around them. Original browser `reconcile` actually rejects higher-spawn `m`,
and original `onEvent` accepts stale `sp`. Those differences are exercised and
retained as counterexamples; blindly copying either would alter established
native reconciliation, pending-input and readiness behavior.

## Bounded policy

`Game` retains the actual own actor and World references registered by admitted
`AddShip`, only with integer `info.id` and nonnegative integer `info.sp`.
Registration is cleared on reset, match replacement and own removal. Public
fixture/dictionary/World replacement is not accepted registration.

Binding runs **after** successful existing world-ready reconciliation changes
spawn, or after the existing newer-own-spawn event guard and predictor reset.
It requires connected/current session generation, ready registered World, known
MID, exact registered references, actor id/generation/world epoch/MID agreement,
and a known scope spawn equal to the previous or incoming accepted spawn. The
early prepass still invalidates HP/motion as before, but assigns spawn only to
remote actors; the later admitted own path owns its scope assignment.

Missing actors are not created. Unknown or contradictory provenance is not
repaired. A same-spawn ACK intentionally cannot hot-repair arbitrary prior scope
corruption. An already corrupt running process needs the existing legitimate
match/re-entry lifecycle, not a weaker scope condition.

No life, health, pose, ACK, pending/replay/input batch, Step/Pump/Flush, transport,
authority, readiness, weapon/skill/death, tether ordering or remote-spawn policy
is changed. Accepted `m` while dead still does not revive the local actor. A new
own `sp` preserves `Playing` when the match already has an admitted ready world
and accepted self state; it does not insert a new respawn pause. In a newly
loading match, `Playing` remains false: a spawn may restore the alive fact, but
cannot admit prediction or serialized input. An `m` received before world
completion cannot grant readiness, and world completion alone still cannot do
so. Only subsequent accepted self state in the ready world resumes ordinary
input. Target id remains zero. No target, mining, fishing, tool32 or capability is enabled.

## Verification and remaining gates

See [OwnSpawnChecks](../../tests/OwnSpawnChecks/README.md). Its new default suite
requires aligned identities and fails on the old native code. It includes
controlled world readiness, accepted/stale/duplicate events, ACKs, ordinary input,
death, re-add, generation, exact registration references and unknown provenance.
The current 104 scenarios additionally check ready-world respawn preservation
and loading-world spawn/input negatives for minors 2/3/4/5. They require no
prediction or emitted input before both world completion and accepted self state;
the first ordinary command after admission must advance and serialize.
The source oracle executes pinned original browser functions with genuine Three
math and inert UI/art hooks; it is not an actual browser or whole-game oracle.

Local compiler/control/trace receipts are a separate lead handoff, not a reason
to update shared source pins wholesale. Only the reviewed Game entry in
`tests/CombatChecks/tools/pins.json` changes for this source revision. Other pins
and all browser/Node/protocol files are unchanged.

Unity import/build/player preservation, real reconnect/death/respawn/sector paths,
visual inspection and complete target integration remain lead-owned acceptance
steps. A portable pass does not accept an extracted native player or full parity.
