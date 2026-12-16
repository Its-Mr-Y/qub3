# Voxel gravity: experimental range

Gravity is a shared simulation capability, **enabled only in `gravlab`**. Other
sectors and competitive matches retain zero gravity. No save-schema migration is
needed: mass is derived from authored cells and authoritative mined occupancy.

## Physics contract

`shared.js` owns the gameplay model; `Core/VoxelGravity.cs` is its double-precision
Unity port. The service catalog exports both constant tables. The server publishes
`gravity` / `gravityScale` with native world metadata and match starts, and the
local acceleration vector in motion acknowledgements (`gravity`, also included
in `nativeFlight`). Unity derives the same field from the streamed voxel bodies,
not a guessed asteroid radius/mass. It applies the same kick during live prediction
and pending-command replay, before engine-off, assist, brake and position updates.

| Material | Mass per occupied 1.5 m cell |
| --- | ---: |
| Rock/crust | 1 |
| Ferrite | 3 |
| Lumen | 4 |
| Pyrene | 6 |
| Aetherium | 8 |
| Solarium | 10 |
| Qubite | 12 |
| Voidstone | 16 |

The existing packed ore bytes remain 0–3. `voxelMaterial(sector, bodyId, ordinal,
ore)` resolves the actual zone ore, using the exact pre-existing signature-seam
rules outside the lab. Mining rewards and gravitational weight now use that same
resolver. The lab's dense bodies deterministically contain all four high-density
materials. Hulk material bytes have a separate 0–4 density mapping. Buildings,
gates, ships, and non-voxel collision proxies are not gravity sources.

Mass `M = Σw` and integer **cell-space** first moment `P = Σ(cell * w)` are cached
per body. World center is `bodyOrigin + 1.5 * P / M`. Initial occupancy is scanned
once. `gravityEdit` and Unity's authoritative `Field.SetRemoved` update mass and
moments in O(1), idempotently, on mining and restoration. `vr` is an addition of a
previously mined cell; arbitrary new authored grids require a new publication
(native streams are intentionally immutable after publication). The JS cache also
invalidates when an authored voxel array is replaced. Empty bodies have zero mass
and pull, with their origin as the defined empty center.

For each source, acceleration is toward its current weighted center, with magnitude
`6 * M * gravityScale / (r² + soft²)`, where `soft = max(12 m, bodyRadius / 2)`.
Vectors are summed in published body order, then total acceleration is capped at
**65 m/s²**. Exactly at the center, contribution is zero. These are gameplay units,
not kilograms or an unsoftened physical singularity.

Ships use the ordinary thrust/assist controller on top of gravity. At zero thrust,
assist counteracts some drift; **Y / engines off** is the free-coast/orbit mode.
Ships still collide with the real mined voxel grid. Asteroids remain anchored.
Stationary wells bend a flyby but do not provide unlimited net energy: this is
orbital/slingshot-style curvature, not a moving-planet energy-transfer model.

Projectiles receive the same bounded kick after homing and before movement;
server segment collision remains authoritative. Browser and Unity received/own-shot
presentation also curve. Render-frame projectile visuals are not gameplay authority.
Salvage/loose-object integration caps pull at **12 m/s²**, speed at **30 m/s**,
applies `exp(-0.15 dt)` damping, and substeps at most 1/60 s. Conservative body
bounding spheres plus 6 m clearance keep wreck centers outside surfaces, even in
concave mined terrain. Surface-inward velocity is removed and tangential velocity
is damped. Wreck positions are republished at 5 Hz and held steady during a hack.
This intentionally keeps wrecks out of asteroid caves rather than trapping loot.

## Range and manual check

1. Enter free flight in the Hub. Follow the **Gravity Test Range** gate marker at
   **(0, -700, -2300)**. This gate is the entry point; there is no menu teleport.
2. The return gate is **(0, 80, -1800)**. There are no hostiles or PvP. Guns are
   explicitly permitted for trajectory tests without enabling ordinary PvE spawns.
3. Try the dense binary at **(-400, 0, -150)** and **(-180, 0, -150)**, and the
   cluster at **(500, -40, -100)** / **(420, 80, 220)**. Coast past rather than aim
   directly at a rock. Apply thrust again to escape.
4. The small all-Ferrite rock at **(250, 40, -500)** is suitable for starter mining.
   The dense planetoid at **(0, 0, 600)** has **462,781 real cells**, about **72.9 m**
   collision radius, and initial mass **5,321,978**. Respect its strong well.
5. **T** selects tool mode. The range accepts practice cuts at any mining level,
   even with a full hold. Cuts alter the gravity field and regrow after three
   minutes. Practice cuts and salvage puzzles award no cargo, progress or XP.
6. Two initial drifting wrecks are near the binary/planetoid. Approach and hack;
   they stop moving while the puzzle is open and stay outside the body surfaces.
7. Chase HUD and cockpit flight readouts display **GRAV … g**. This is the field
   acceleration divided by 9.81, not a proper-acceleration/freefall accelerometer.
   The vector is also available as `FlightState.Gravity` for future pull cues.

## Automated checks

```sh
node --test mmo/test-voxel-gravity.cjs mmo/test-voxel-gravity-server.cjs
node mmo/test-voxel-gravity.cjs --fixture .test-runs/voxel-gravity.json
dotnet run --project tests/VoxelGravityChecks/VoxelGravityChecks.csproj -- .test-runs/voxel-gravity.json
node native/tools/export-service-catalog.cjs --verify
```

The first test verifies exact sums, CoM movement, reversible edits, body-size
scaling, 120 seconds of orbital stability, curved flybys, bounded projectiles,
whole-segment hits, recoverable debris and sector gating. The second launches a
fresh, account-backed **disposable loopback** server and uses existing browser-only
test hooks to verify Hub travel, real mining events, flight, weapon fire and wreck
updates. It never changes the native protocol's test-hook permissions.

The C# executable links **all current Core sources**. It parses the actual native
chunk stream including the planetoid, compares 1,800 browser/shared flight frames,
8,192 material resolutions, exact mass/moments, 120 real projectile-presentation
frames, initial mined state, and ACK replay before/after mining. Floating-point
comparisons use a 2e-9 relative tolerance; integer mass/moments restore exactly.
This verifies matched deterministic inputs, not absence of all network corrections
under latency, packet loss, or concurrently arriving authoritative voxel edits.

After editing shared code, format, export `service-catalog.json`, update the
`OriginalSectors/{catalog,references}.json` source SHA, and regenerate the browser
with `node build.cjs`. Unity verification for this task is **compile-staging only**;
no Unity player build or deployment is part of this feature.
