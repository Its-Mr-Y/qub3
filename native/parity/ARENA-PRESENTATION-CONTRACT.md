# Bounded native arena presentation — offline source/Core, not player acceptance

**Base** `d7992d1ac6bb2bb026396bdd2795885ef6ebd03b`. Opt-in
`--native-matches`/protocol 1.9 remains the existing competitive request lane.
This change adds **no wire messages or Node rules**: the authoritative server
continues to own match start, score, capture, timer, result, Elo, inventory,
damage, positions and bot decisions. Default protocol, <=1.8 and other worlds
are unchanged.

## Original writers and presented facts

- `server.js` `Match.sendStart()`: original `mode`, `goal`, `time`, `practice`,
  `trial`, `skirmish`, `sc`, `bc()` and own info.team. `Match.snap()` supplies
  `tm`, `sc`, `bc()`, row `[21]` (rounded carried-credit value), and `tu` (turret
  rows). `finish()` supplies `end`/`prof`/`rows`; **not** final match duration.
  `shared.js` fixes the three domination beacon positions/radius and original
  rating tiers. `public/_partA.js` `buildRocks` renders original server-streamed
  cover with `TINT`, 1.5m fine voxels; no ore or client-synthesized terrain.
- `public/_partA.js` `sectorLook(null)` uses **Hub panorama and star map** but
  **arena-specific fallback** fog `0x0a0e1c`, sun `0xffe4c4`, intensity
  `1.15 * LIGHT_SCALE`. `SectorSky.SetArena()` loads the existing protected Hub
  panorama/star asset and sets that fallback light without accepting arena as a
  real sector. It uses the already-shipped shader, not a new build-dependent one.
- `public/_partB.js` `buildBeacons`, `updBeacons`, `hudDOM`, `drawHUD`, `radar`:
  three noncolliding radius70 spheres, radius70/.8 torus rims, cores and glow;
  accepted owner (-1/0/1), signed capture progress, capturing yellow/contested
  pulse, 46px objective cards, own/enemy scores, source `mm:ss`, original
  fixed-point radar/nav markers. Beacons start **hidden**, appear only on a
  current authenticated 1.9 domination start/updated snapshot, and disappear on malformed,
  missing, stale, leave, reset or result state. No local capture prediction.
- Source drawHUD `carryV>0 && (selected || carryV>=150)` now consumes only typed
  latest row `[21]`, when the actor passes existing scoped projected pose,
  spawn, alive, visibility and engine-off gates. Missing/malformed carry never
  inherits another row's credits. Browser's optimistic own-local carries and
  inventory values are not inferred.
- `public/_partB.js` `showResults`: existing accepted result/outcome/team rows
  remain Node-only. Native readout now distinguishes source Trial vs Duel vs
  Skirmish vs Practice, shows positive/negative rating delta and source tier
  progression, sorts team rows by kills and presents source-rounded damage in
  thousands. A result without accepted end is **not** synthesized from score
  or client kills. The pending source death-center `G.over` phase is not
  reconstructed from absence of a result.

The server-scoped `CompetitiveMatchState` validator treats unknown `bc` as
unknown; only the proven original `snap()` omission of `tu` is defined as an
empty turret collection in the browser, **not implemented here**. Strict
beacon row type/count/range checking happens before mutating score or timer.
HUD/WorldViews both require current `generation/world epoch/MID`, accepted
arena mode, connected/session/world readiness and no pending leave; projected
beacon markers additionally require the pre-Pump captured projected pose frame
witness (including spawn) from `WorldView.TryHudFrame`. Noncompetitive sectors
keep their established SectorView LOD/colors. Arena cover uses full fine
geometry as original `buildRocks`, never coarse sector LOD.

**Deliberately not accepted:** real Unity Editor import/build/shader/panorama,
player/combat/flight visuals, material-blend/pixel parity (existing additive
shader approximates source alpha surfaces), shader variant/link tests, system
GPU memory/GC measurements, procedural turret model/health/time, source
loadout/board/controller action parity, arena hulk specialist material mapping,
enhanced environment reflections, death/spectate/killcam source phase,
result-screen layout and automatic replay, Windows/console/hardware support.
The Node `tu` snapshot has genuine turret rows, but this lane did not add a
fully scoped actor-owner/turret visual state; an own turret cooldown is **not**
permission to invent a turret position. Original source end has no final
elapsed time field. Do not show an inferred timer on results.

## How to reproduce offline

From this isolated checkout after sourcing `/tmp/qub3-lead-env.sh` and changing
back to this checkout (the environment's `$C` points to the lead), with your
own disposable output directory:

```sh
node tests/ArenaPresentationChecks/tools/arena-source-oracle.cjs "$OUT/arena-original.json"
"$DOTNET" run --project tests/ArenaPresentationChecks/ArenaPresentationChecks.csproj -- "$OUT/arena-original.json"
python3 tests/ArenaPresentationChecks/tools/run-mutations.py "$OUT/arena-original.json" "$OUT/mutations"
```

The oracle SHA-pins and **executes unchanged original** `shared.js`,
`public/_partA.js`, `public/_partB.js`: source `sectorLook`, `buildRocks`,
`bcLook`, source fragments of `hudDOM` and `drawHUD`, source `radar`, and
`shared.tier`. The C#9 runner compiles **all installed Core**, compares 901
positive/negative assertions, and checks malformed triples, stale MID/world/
generation, overlays, leave, missing fields and accepted end. Eight independently
compiled scratch wrong-variant controls must fail source/semantic assertions.
`tests/TargetHudChecks` exercises actual installed `Game` row21 ingress
(including missing/malformed/stale/respawn negatives). Genuine Unity-reference
netstandard2.1 C#9 compilation is separate and proves **only compilation**.
No Unity Editor/player/display/audio, test sockets/accounts or services are
started by these checks.
