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
materials. The anchored derelict carrier uses its own material table. Its hull
plates, trim, windows, scorch and drive cores weigh 3, 12, 4, 1 and 3 units per
cell respectively. Gates, active ships, buildings and non-voxel collision
proxies produce no gravity.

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
When a gravity kick accelerates an engine-off ship past normal thruster speed,
the ship carries momentum across restart. Neutral follows the current trajectory.
While thrust would slow the ship, assist redirects the current velocity without
changing its post-gravity magnitude. Gravity and impacts can still remove energy.
Braking, reverse, a deliberate neutral stop, very low speed, thrust catching up,
special movement, winch loads and leaving the gravity sector end this behavior.
The server supplies an optional true-only `gravityCarry` flag on the pilot's
state and in `nativeFlight` so reconciliation can replay an in-progress turn.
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
2. The return gate is **(0, 80, -1800)**. Within 320 m of the gate, pilots are
   protected from training drones. Outside that area, Practice Alpha and Beta
   patrol the approach. Each respawns after 12 seconds, with respawn delayed while
   a living pilot is within 90 m of its spawn point. The entry hint explains the
   protection and delay. Try curving a shot past them. There is no PvP, pirate
   wave, loot or XP in the range.
3. Follow **Meridian** to **(-665, 95, -365)**. The derelict carrier spans
   **352.5 m** with a **52.5 × 31.5 m** hangar open on both sides. The projected waypoint
   clears on approach; a compact Meridian distance remains on the chase status
   panel or cockpit navigation instrument, leaving the flight path clear. Fly toward the lit opening along +Z. For a reproducible
   pass, start 75 m before the center with velocity **(0, 0, 140) m/s** and cut
   engines. Expect a deflection toward the heavier engine banks. The hull
   contributes **315,248** mass units from **46,116** fixed cells. It has no
   cargo containers, and the mining laser works on rocks only.
4. Repeat the pass through the bored moon at **(680, -40, -495)**. The 40
   asteroids include a tilted belt around the planetoid and smaller clusters
   with exposed seams. The first six retain their original IDs and cell order.
   Try the dense binary at **(-400, 0, -150)** and **(-180, 0, -150)**, and the
   cluster at **(500, -40, -100)** / **(420, 80, 220)**. Coast past rather than aim
   directly at a rock. Apply thrust again to escape.
5. The small all-Ferrite rock at **(250, 40, -500)** is suitable for starter mining.
   The dense planetoid at **(0, 0, 600)** has **462,781 real cells**, about **72.9 m**
   collision radius, and initial mass **5,321,978**. Respect its strong well.
6. **T** selects tool mode. The range accepts practice cuts at any mining level,
   even with a full hold. Cuts alter the gravity field and regrow after three
   minutes. Practice cuts and salvage puzzles award no cargo, progress or XP.
7. Two initial drifting wrecks are near the binary and planetoid. Approach and
   hack them. They stop moving during the puzzle and stay outside body surfaces.
8. The chase HUD and cockpit display **GRAV … g** and the direction of pull
   relative to your ship. The reading is field acceleration divided by 9.81.

## Automated checks

```sh
node --test mmo/test-voxel-gravity.cjs mmo/test-voxel-gravity-server.cjs mmo/test-gravlab-bots.cjs
node mmo/test-voxel-gravity.cjs --fixture .test-runs/voxel-gravity.json
dotnet run --project tests/VoxelGravityChecks/VoxelGravityChecks.csproj -- .test-runs/voxel-gravity.json
node native/tools/export-service-catalog.cjs --verify
```

The first test verifies exact sums, CoM movement, reversible edits, body-size
scaling, 120 seconds of orbital stability, curved flybys, bounded projectiles,
whole-segment hits, recoverable debris and sector gating. It also flies a fighter
through both the carrier and moon with the full field active, checking for
collision responses and unintended position corrections. The second launches a
fresh, account-backed **disposable loopback** server and uses existing browser-only
test hooks to verify Hub travel, real mining events, flight, weapon fire and wreck
updates. The third exercises the practice drones. These tests leave the native
protocol's test-hook permissions unchanged.

The C# executable links **all current Core sources**. It parses the actual native
chunk stream of 41 bodies and 727,903 cells, compares 2,940 browser/shared flight frames,
8,192 material resolutions, exact mass/moments, 120 real projectile-presentation
frames, initial mined state, and ACK replay before/after mining. Floating-point
comparisons use a 2e-9 relative tolerance. Integer mass and moments restore exactly.
Latency, packet loss and concurrent authoritative edits can still cause network
corrections.

After editing shared code, format, export `service-catalog.json`, update the
`OriginalSectors/{catalog,references}.json` source SHA, and regenerate the browser
with `node build.cjs`. A Unity player fly-through and a deployed server check are
separate from these local simulation and protocol tests.

## Windows-only v32.5 compatibility candidate

The server admits the retained v32.4 client only while the Windows feed is v32.5
and the unchanged Mac feed is v32.4. An explicit `QUB3_MIN_CLIENT_VERSION` override
still requires an exact version match. This is a reviewed pair, not a blanket
minimum-version exemption; a later Windows release needs another compatibility
review. No client-reported platform is trusted, so a v32.4 Windows client is also
compatible during this overlap.

Keep the v32.4 Mac package and feed intact. The older client receives server-owned
asteroids, carrier geometry and drone actors, but retains code-based Discord
sign-in, its older carrier colors and no Meridian approach label. Its old range
HUD still says “NO HOSTILES”; that label is outdated in the expanded range. The
new 320 m protection / respawn hint and browser handoff polish require the newer
Windows client (or the next consolidated Mac build). No Mac executable acceptance
is claimed by source-level compatibility tests.
