# Remote motion and tether-owner frame contract

This is a native presentation/prediction adapter for the reviewed browser client,
not a new simulation authority or protocol capability. Node still owns life,
positions, hit detection, cooldowns, damage, inventory and persistence. The
existing WebSocket protocol, input serializer, ACK admission and shot timestamp
policy are unchanged.

## Time and interpolation

The existing browser-clock estimator exposes **unrounded** `srvNow() - 130` for
remote interpolation. Fire history continues to use its separately rounded
`ShotMilliseconds`. `NativeApp` captures one monotonic frame timestamp before
`Pump`, then uses that timestamp for owner-pose capture and `WorldView.Draw`.
There is no receipt-time, wall-clock or position-difference velocity fallback.

Each remote sample retains its actual numeric wire server timestamp and velocity.
The sampler walks **arrival order**, including duplicate/out-of-order timestamps,
uses the installed Three r187 quaternion branches and interpolates velocity.
After the latest sample it extrapolates position for at most 0.25 seconds while
retaining its rotation and velocity. The existing 16-sample bound is unchanged.
The old receipt-time `RemoteShip.Pose` remains available but is no longer the
WorldView actor/label motion path.

Unknown optional data is not silently invented: only the newest contiguous suffix
with known timestamp and velocity can be sampled. A latest unknown sample makes
motion unavailable; a subsequent known suffix can resume without bridging that
gap. Initial ship info has no snapshot timestamp. Numeric strings, coerced flags,
missing velocity and missing timestamps do not become known presentation facts.

## Current eligibility and lifecycle

`Game.TryRemotePose` requires playing, connected, ready state and the same
session generation, match ID, world epoch, exact current actor object and
witnessed spawn scope. Latest **typed** snapshot flags must say alive, and the
actor must not be Hidden. Interpolated delayed `pose.Alive`, HP=0 and missing HP
are not current life authority. Hidden enemy-cloak zero coordinates are not
buffered; unhide clears old buffered coordinates. Match, reconnect, connection
reset, actor replacement/removal, spawn, kill and loadout invalidate optional
motion metadata as appropriate. WorldView binds meshes to actor **identity**,
not just reusable numeric IDs, and suppresses ineligible geometry and labels.

This is intentionally stricter than the browser retaining an old interpolated
object when new optional metadata is unavailable. It does not add per-row
match/spawn provenance to `s`: that wire message has none. Do not interpret the
local scope fields as proof against every stale same-socket snapshot.

## Tether ordering and pending replay

Original browser update interpolates nonlocal actors before local fixed steps;
original reconciliation binds `P.thBy` before replaying pending commands, without
running interpolation again inside that replay.

Native `Game.CaptureTetherOwnerFrame` runs **once after Pump, before any Step**,
even on a frame with no local steps. It copies eligible remote positions by value
and freezes those positions for the frame. Reconciliation inside Pump therefore
uses the **prior frame's** captured interpolated owner pose. Predictor rebinds
before **every** forward/replayed command, because authoritative restore and
skill ticking clear the transient pose. Collision/skill-tick ordering is retained.

The binding revalidates current life, visibility, metadata, generation, world,
match, own spawn and both actor identities. It also invalidates a capture when its
sample anchor was cleared, invalidated or evicted. Revalidation is not a second
position sample: pending replay must not accidentally use the newly received
snapshot's position. Without a capture or eligible full owner ID there is no
owner pull; never substitute the origin. Zero owner has no pull; a self owner has
zero relative displacement in the original and likewise has no pull. Oversized
wire IDs cannot alias native integer IDs. Accepted legacy optional skill fields
retain their previous known/unknown state.

This only predicts the source flight force. It grants no tether hit, damage,
healing, deployable, teleport, protection or outcome authority. The six previously
owner-unresolved skill-flight fixture frames remain explicitly blocked; separate
eligible-owner movement/replay fixtures do not retroactively accept them.

## Acceptance boundaries

- Actual-Core checks compare source-executed interpolation and eligible-owner
  forward/pending-replay outcomes, including unknown/lifecycle negatives.
- Editor fixtures admit recorded-shaped info/snapshots through actual Core.
  Their connected/ready scaffold is explicit and offline; mesh references, five
  negative controls, sixteen WorldView cycles, far-origin and cockpit layer
  checks must continue to run, not be skipped to hide missing actors.
- Optional development `--native-remote-check --native-remote-output <file>` is
  a passive observer alongside the existing real combat smoke. It compares
  actual remote transforms against the same cached Draw timestamp and current
  sampled pose; combat smoke alone owns ordinary flight, shots, reconnect and
  exit. Both receipts must pass. Missing, pending or failed observer receipts
  are not acceptance even if the process exits zero. Diagnostic branch and
  hidden/dead/unknown counters cover **only observed** cases.

Source/compile checks are not graphical acceptance. A rendered transform check
is not a browser pixel comparison, occlusion test, jitter/loss matrix, physical
GPU benchmark or full target/aim/lock implementation. Windows/module and console
approval/SDK/devkit/certification blockers remain explicit in the full checklist.
