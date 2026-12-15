# Development-only original Haven mining acceptance (player run pending)

This opt-in fixture does **not** give the client ore or turn a candidate into a hit.
Only the lead may build/import/run the Linux Unity development player and inspect
actual screenshots, GPU presentation, input or sound. The worker has only compiled
C#9/netstandard2.1 source against genuine Unity references, run original JS/source
oracles, Core admission and a disposable ORIGINAL Node server. Nothing here validates
Windows, hardware controllers, console compatibility or a live/persistent pilot.

## Fresh disposable original backend, not a real player

From the checked-out candidate **after integrating the mining smoke commit**, use
Node 24 and the existing installed dependencies, an available private loopback port
with its adjacent admin port, and a fresh capture directory. In separate terminals:

```sh
node native/tools/mining-smoke-server.cjs 18173
mkdir -p /tmp/qub3-native-mining-acceptance
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-native-mining-acceptance \
  native/Unity/Builds/Linux/QUB3-Native \
  --native-server http://127.0.0.1:18173 --native-mining-smoke \
  -screen-width 1280 -screen-height 720 -screen-fullscreen 0
```

`mining-smoke-server.cjs` stages the _current original source_ in its own OS
temporary directory, signs up exactly one **new** identity-checked `nativefixture`
account, stops that server, verifies no rig/bait, and changes only its fresh
pilot's mining XP to `S.XP_AT[S.ORE_LVL[0]]`. Its `fit.tool` remains the known
empty original standard laser; ferrite cargo starts at zero. It restarts the
original Node server on `127.0.0.1`, prints temporary fixture location, and
deletes it when terminated. It refuses a reused/changed identity or changed
source ferrite/laser catalog. **Never** pass a live server, existing pilot store,
real account, real password or non-loopback port. Do not use this helper's fixed
fixture sign-in as a production account. Stop the helper after the player exits;
verify it removed its own temporary directory. Keep screenshot/output directories
separate per run; no screenshots are auto-reviewed.

The `--native-mining-smoke` flag exists only for `DEVELOPMENT_BUILD` / Unity
Editor. It implies opt-in `--native-mining` capability 1.7; ordinary/default
clients stay 1.2. Host hooks compose movement Command axes with the original
sector controller and queue Input System keyboard/mouse/pad state; the ordinary
Host sampler, Game.Step prediction/batching and Node server run unchanged.
It never invokes Step/Flush/Pump/Receive/Send/Mine, mutates a world or sets a
position, grant, damage, odds, time, cargo or cooldown. The real server controls
the accepted mining edit (`vx` / `vr`) and cargo (`cg`). Source `S.genField`
Haven seed is deterministic, but the fixture never replaces the server's field.

## Observed milestones and honest refusal

1. Connected original Hub: exact negotiated7, actual accepted profile with
   **known-empty tool fit**, current generation, MID, world epoch, spawn, life
   and declared published world. Hub permits mining (source whale-contact path),
   **never** fishing scope; this observer does not mine a Hub whale. Capture Hub.
2. Normal `NativeSectorSmoke.PlanWaypoints`/`Steer` to current accepted Haven gate.
   No teleport or forced sector transition. Haven world and owner must be newly
   accepted. The host's _source_ Haven default mining tool mode remains on.
3. Choose a real unmined ferrite ore0 cell from published voxel occupancy; derive
   source current asteroid radii via `MiningWorldCapture.TryLiveBounds`, NOT
   streamed `Body.Radius`. Read-only route planning sorts candidate _navigation_
   rocks by distance, never the source ray's world/field order. Each straight
   planned leg must clear current live asteroid bounds and hull. Search is
   bounded to 24 eligible cells per rock/240 probes. If no verified direct leg
   and original current source ray selects the exact ferrite source ordinal,
   **refuse**; don't invent a route or change a ray.
4. Ordinary steer to outside the selected rock, brake, use source-style turning
   axes toward that voxel. Require still-current source nose ray to same field
   and ordinal at <=170m before holding virtual mouse primary. No controller
   hardware is tested. The Host must sample 32|1 in actual mining mode, not
   fishing or a fallback gun. Advisory mine readout/beam Renderer.enabled are
   separately observed, not GPU pixel/authoritative hit evidence.
5. Wait for **accepted** matching original `VoxelChanged` on `vx` (source field
   ID and ordinal), **accepted** `Station.Profile.cargo.ferrite` increase and
   positive ACK of the first held-input sequence; an XP increase is separately
   recorded, never inferred or required as a local outcome. Release via normal
   virtual mouse; require fire/tool bits cleared; ordinary same-pilot reconnect
   must obtain new generation/world epoch and current mining admission.
6. Output `native-mining-smoke.json` contains _only_ stage names, bounded relative
   times, scope IDs, fit/mode/render booleans, source field ID/ordinal, ACK/seq,
   receipt booleans and screenshot requests with distinct Unity frame IDs. No
   cookie, password, pilot ID, raw socket, full profile, inventory dump, world
   coordinates or client-predicted ore yield is serialized. `passed:true` is a
   **scoped** Hub→Haven source ferrite-vx/cg/ACK/reconnect run, not all mining
   tools, mining levels, all ore, visual approval or parity. `passed:false`
   includes a fixed refusal reason; do not edit it into a pass.

The normal Hub→Haven gate flight and its initial geometry share the **same 205 s**
Gate-phase clock. Hub initial readiness stays 70 s; other non-Gate readiness stays
35 s; neither changes Game input admission, world guards or server authority.
The maximum wall-clock run is **475 s** (including original Hub→Haven gate and
reconnect). If native player or world fails, screenshots are absent, or no
reachable natural ferrite candidate passes all source checks, report the failure
and keep its evidence. A successful screenshot _request_ still needs the lead
to confirm file readback and inspect each distinct frame. Later gates include
Haven/Hub art, correct beam occlusion, real physical keyboard/controller, all
ore tiers, mining inventory persistence, performance, backend authority and
Windows build module. Source-only tests are not player acceptance.
