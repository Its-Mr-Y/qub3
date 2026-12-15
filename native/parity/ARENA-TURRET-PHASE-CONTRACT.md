# Bounded arena turret/phase followup — source/Core and compilation, not Unity player acceptance

**Exact integration base** `4d44c70300941a198433ae0f9649e093f98a6f05`.
The separately tested arena-world/HUD prerequisite is `33b7f45b3d25b0e81f010ce0030ec17575a3e9f2`
(rebases frozen `e1593607ce243838c022059f8c8f11365ada71e7` without
replacing race, input, mining, fish, surface, menu or own-registration hooks).
This followup changes **no Node server, wire serialization, original JS, protocol
version, match rule, score, damage, inventory or player input**. Existing
competitive9/10/11 event/snapshot envelopes already carry authoritative MID.
Tutorial12 belongs to its compositor and is not accepted by this worker.

## Proven original source facts and admission

- `server.js` `Match.deploy`, `turretStep`, `snap` and `bcast` write `tu`
  events `["tu",id,owner,x,y,z]`, `tx`, and snapshot rows
  `[id,x,y,z,team,r2(hp/TUR_HP),r2(t),owner]` in a competitive MID envelope.
  `snap` omits `tu` only when the authoritative turret list is empty. The
  original browser `turAdd` initializes event HP=1 and t=`S.TUR_T`; `onTur`
  updates source pose, owner-based last own timer, normalized HP and timer,
  and removes turrets absent from a later snapshot. Native does not infer a
  position from an actor, self skill cooldown, tool fit, unknown team, hidden
  position, or a missing/invalid row.
- Scoped Core checks exact negotiated competitive capability, connected
  Session generation, current `Game.World`/epoch/MID, admitted match, World
  readiness/ACK, server source `ts` monotonicity for `tu` snapshots, exact
  remote owner *actor instance*, team, generation/MID/epoch and spawn. An
  original event lacks `ts`, so it enters only the already-admitted current
  MID event envelope, never through an inferred source time. Invalid row
  types/ranges/duplicate IDs reject atomically. Unknown owner suppresses that
  row. Unavailable source pose leaves it hidden, **not at world origin**.
  Repeated `tu` for an existing ID does not restart life. A validated current
  `snap` with omitted `tu` clears, but an unclocked/non-snapshot omission does
  not assert empty. A later spawn or actor replacement hides the old owner
  until a fresh accepted server row or event binds its new scope.
- `public/_partA.js` `turretMesh` supplies source box dimensions and separate
  team core, four angled legs and allied radius90/24×16/0.045 repair field.
  Native uses pooled shared owned meshes, the already-shipped lit/glow/additive
  shaders, per-slot team color and float-origin-relative positions; its repair
  additive blend is a **visual approximation**, not source alpha/BackSide pixel
  parity. Original `public/_partB.js` `drawTurrets` supplies the bounded
  square size `clamp(2100/d,6,22)`, 1.4px outline, normalized HP strip and
  `TURRET ceil(t)s` within 700m. Accepted turret radar points use the
  existing source-derived arena radar projector. HUD projected cues require
  the same already-captured **pre-Pump remote frame** witness and an unblocked
  overlay; no additional clock sample, snapshot packet or target acquisition.
- `public/_partB.js` `cleanup` clears old turrets; **only** accepted
  `startMatch()` proves `G.over=null` for the new arena identity. Server
  `['over',result]` sets result 0/0.5/1; the original onEvent writes
  `Victory`/`Defeat`/`Draw` based on accepted own team and `centerMsg(...,
  'Match over',3)`. This followup retains a typed `Active`→`Over` fact in
  `CompetitiveMatchState` and presents this exact current over center through
  the existing scoped `NativeSourceNoticeBridge`. While dead before an accepted
  over, the source death center is eligible with known killer/respawn facts;
  after over it is suppressed. `end` retires world/MID/phase/tu and the notice
  bridge; absence of `Finished` never proves `G.over`. Source arena notes stay
  excluded from sector-only notice routing. A fresh start resets the scope;
  leave/reconnect never resurrects stale center/turret pixels.

## Reproduction and explicit gaps

With Node24/.NET8, from this isolated branch, see
[`tests/ArenaTurretChecks/README.md`](../../tests/ArenaTurretChecks/README.md)
for original-source execution, **all installed Core**, strict negative and
independently compiled mutation controls. Compile **all installed Core and
Runtime** C#9/netstandard2.1 against actual read-only Unity6 Linux references
separately; compilation cannot accept scene lifetime, shader variants, alpha
blending, GPU/performance or layout. Existing arena, target HUD and projected
checks also run. No Unity Editor/player, screenshot, accounts, sockets,
servers, physical hardware, Linux build or console validation by this worker.

**Still open:** original `tf` firing-head rotation, `tx` destruction burst/audio,
actual turret shots/projectiles/repair visuals, source-exact alpha BackSide
blend and material shadow parity, owner lost/dropped server scenarios under
real multiplayer, actual tested panorama/beacon/turret lifecycle and real
arena death/over/end pixels/frame budget in a Unity player. The source `end`
result has no final elapsed time; native never invents one. Original local
killer/cause unknown remains withheld; generic fallback may differ when facts
are unavailable. Native world geometry is presentation only: collision,
projectiles, hit/damage, healing and outcomes remain authoritative Node.
No full arena/game/platform parity or actual player acceptance is claimed.
