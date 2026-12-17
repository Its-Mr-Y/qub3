# QUB3 native protocol 1.9 (backward-compatible with 1.0–1.8)

This is an **additive, opt-in contract** over the reviewed browser protocol, not a replacement production protocol. The server is still authoritative at 30 Hz; input/prediction use shared `STEP = 1/60`; snapshots/self-state are emitted every two ticks (~15 Hz). JSON WebSocket at `/ws`, UTF-8 text. Meters, seconds, radians; right-handed coordinates, +Y up and local -Z forward. Quaternions `[x,y,z,w]`, local intrinsic XYZ Euler increments post-multiply the orientation. Renderer reflection is `(x,y,-z)` and quaternion `(-x,-y,z,w)`; do not change network coordinates to Unity coordinates.

## Authentication and compatibility

1. Native `POST /api/account/login` with JSON `{user,pass}` uses the **unchanged** account API and its existing rate limits, tester access validation, disable checks and salted password storage. Capture its HttpOnly account session cookie in an in-memory `CookieContainer`. Never store/replay a pilot token as an account credential. No API key or auth bypass was added. Account creation for testing is performed only by the disposable helper.
2. Pass that cookie on the WebSocket upgrade. Unauthenticated upgrades still receive the existing refusal. Send:
   ```json
   { "t": "hello", "protocol": { "name": "qub3-native", "major": 1, "minor": 2 } }
   ```
3. Preview must be enabled server-side with `QUB3_NATIVE=1`. Unsupported or malformed versions receive `{t:"refused",kind:"protocol",msg:...}` and close 4003. Native negotiation additionally requires a real account, even if guest testing is allowed. Existing account/pilot selection, bans, session revocation and replacement-window handling remain authoritative.
4. `welcome` retains existing public profile/build/pilot fields and adds `protocol:{name,major,minor,features}`. Account welcome has `token:null`. Version is negotiated before pilot creation/selection. Server chooses minimum supported minor; current server chooses min(requested minor,11);1.2 adds `hub-services` and SHA-256 `catalogHash` of shared.js, while1.0/1.1 retain their old capabilities. Installed explicit6/7 add fishing/mining,8 adds social,9 adds competitive matches,10 adds salvage and11 adds races; the exact required inherited features must also be accepted by the client (see additive sections below). Default native requests2. New source capabilities do not imply acceptance in an older runnable build. Unknown optional fields/messages are ignored. Layout, units or meaning changes require a new major. Minor versions may only add optional fields/features. A legacy hello **without** `protocol` gets the unchanged legacy shape (no native properties or world messages), including with the native flag off.
5. Native checks returned name/major/minor before entering. `pid` is retained in memory: a different pilot after reconnect stops the client rather than silently starting a new pilot. Session expiry/refusal stops retries and returns control to sign-in. Passwords are not retained for automatic re-login. Native HTTP/WebSocket are restricted to loopback in this development slice. Future production enablement requires HTTPS/WSS, endpoint allow-list/review and separate authorization.

## Enter and reconnect

`{t:"sector",s:"hub"}` requests normal sector entry; the server chooses the actual sector. The default 1.2 client refuses a pilot whose saved location is outside Hub rather than clearing that location or inventing a migration. Unnamed accounts must finish name selection in the browser first. Base native post-hello operations are `ping`, `sector`, `in`, `leave`. Negotiated1.2 `hub-services` adds ONLY the dock-gated operations documented below; all other gameplay stays blocked. Hub reconnect uses the same cookie/account/pilot, opens a new socket, repeats negotiation/sector entry and resets sequence/prediction/world queues. The existing server normally removes/re-spawns a Hub ship. Same pilot/progression, **not** same Hub position/ship ID, is the guarantee.

- `ping:{t:"ping",c:<monotonic client ms>}` → `pong:{t:"pong",c:...}`. Native sends every 3 s; no server data for 12 s aborts a half-open connection. Connect timeout 10 s. Retries back off 1/2/4/8 s (8 s cap). UI can force a reconnect.
- `match` retains `mid,mode,seed,you,ships,...`. Each ship has `id,name,lo,sp,p,q,v,thr,alive,...`. New `nativeFlight` supplies authoritative `speed,turn,radius,handling:{brake,turn},hub,boosting,landingHeight` for the local ship. It reflects the actual loadout/upgrade/mount/cargo rules; these are not client-chosen stats.
- New `nw` messages follow `match` in reliable socket order:
  - begin: `{t:"nw",begin:true,mid,mode,bound,voxelSize,torus:{R,r},gates:[{p,to}]}`;
  - body descriptor: `{t:"nw",mid,body:{id,kind,p,r,half?}}`; kinds `voxels`, `box`, `core`, `ring`, `halo`, `sphere`;
  - zero/more voxel chunks: `{t:"nw",mid,id,offset,vox:[x,y,z,material,...]}` with at most 4096 integers/frame; concatenate by exact offset. `voxelSize` scales integer voxel centers/edge size. No seed generator is reimplemented in C#;
  - end: `{t:"nw",mid,end:true}`. Do not predict until the complete world and a self-state arrive. Bodies preserve server collision order; core/ring are the existing revolved station profiles, halo the server torus, boxes use exact half extents. Client bounds/body/voxel/frame limits fail closed on malformed worlds.

## Flight input

```json
{
  "t": "in",
  "sp": 1,
  "c": [
    [1, 0, 0, 0, 0, 0, 0.6, false, 512],
    [2, 0, 0, 0, 0, 0, 0.6, false, 512]
  ]
}
```

Array indexes: `0 seq`, `1 yaw`, `2 pitch`, `3 roll`, `4 strafe`, `5 lift`, `6 throttle`, `7 boost`, `8 flags`. Native sends two fixed 60 Hz commands in each ~30 Hz packet. Seq starts at 1 per spawn/connection and strictly increases. Angles/thrust axes clamp [-1,1], throttle clamps [-0.45,1]. Protocol **1.0** masks flags to **64 brake, 128 engine-off, 512 neutral-stop**. Protocol **1.1** adds **256 gear-down** only with the negotiated `hub-docking` feature. Weapons, tools and skills remain masked. The new client accepts a 1.0 server, disables gear and labels the unavailable capability. `landingHeight` is an additive authoritative metadata field; old recordings without it remain decodable. Max inbound server payload remains 16 KiB, first 40 commands/packet only, 90 queued max; server real-time input budget and flood control are unchanged. Spoofed positions, credits, inventory/results fields have no authority.

`m` is the existing full-precision local authoritative state: `ack,sp,p,q,v,av,be,bcd,thr,eo,gd,park,w,sk,...`, plus native-only `nativeFlight`. Accept only current/new spawn and plausible monotonic ack; discard acknowledged commands, restore server state and replay remaining fixed inputs with world collision. Unacknowledged native input is capped at 120 (two seconds); exceeding it forces reconnect, never catch-up speed. Visual correction smoothing cannot modify the server state. Collision damage, HP/shields, progression and persistence are never inferred from predicted contact.

## Other displayed state

`s` snapshots retain existing rows:
`[id,px,py,pz,qx,qy,qz,qw,vx,vy,vz,hp,shield,flags,thr,respawn,kills,assists,deaths,target,captures,carry]`.
Alive bit 1, boost bit 2, cloak bit 128, engine-off bit 4096, gear bit 8192. Local HP/shield and remote alive/transform come from these rows; remote position/quaternion interpolation is delayed 130 ms with a 16-sample cap. No remote combat/catch/item outcome is simulated. Other rows/fields are not a client authority surface.

For negotiated native minor>=3 with existing `sector-travel`, rows optionally append at index22 `{hp,sh,visualHp}`. `hp/sh` are **exact final server maxima**, including fractional fit/pirate factors, not current health or highest-observed values. `visualHp` is the **original browser damage-rendering denominator** reconstructed server-side by the original pure shared stats/worldStats and mounted info.st overlay policy. Do not substitute one for the other: a pirate720/900 authoritative can intentionally render source stage1 using720/1200. Browser/native<=2 rows remain the exact original22 columns. Missing optional metadata stays unknown; no locally guessed maxima. Values are finite bounded numeric maxima (`hp/visualHp>0`, `sh>=0`, <=Int32.MaxValue). [Actor presentation contract](parity/ACTOR-PRESENTATION-CONTRACT.md) covers compatibility and visibility.

`e` contains existing array events; preview handles `add` with ship info, `rem` with ID, and local `sp` with spawn epoch (index 9). A new local spawn flushes pending commands. `note`, `left`, `refused` display status or stop flight. Unknown features remain unsupported; browser remains the full-feature client.

## Regression contract

`tests/protocol/native-protocol.test.cjs` runs through the real-auth isolated runner: failed sign-in, unauthenticated refusal, bad-version refusal, v1 negotiation/world, movement/ack, forged position rejection, stale spawn/seq rejection, same-pilot reconnection, credits/upgrades retention, preview action restriction, legacy shape and logout revocation. Unit tests cover negotiation disabled/default/version boundaries and exact bounded world chunks. C# checker replays a sanitized actual local session and golden current-browser prediction for 8,400 flight steps plus 72,600 docking steps, including actual station/halo/box/voxel collision corrections. Golden fixture provenance uses source hashes; regeneration is deliberate, never an automatic update that can conceal a failed comparison.

## Minor 1: Hub docking

The client requests gear state, never a position, park state, repair, cargo unload or permission to use services. The existing `shared.js` server flight rule requires Hub, gear down, radial distance **460–620 m inclusive**, world Y **0 inclusive to 37 exclusive**, local up within **15 degrees** of deck up, and speed **strictly below 12 m/s**. It secures velocity/angular velocity, settles toward the actual hull/skin landing height at `1-exp(-4*STEP)`, levels pitch/roll and retains the original server repair/unload behavior. Raising gear while engines are on triggers the existing server **+8 m position / +8 m/s vertical velocity** takeoff; engines-off release instead coasts. Ring contact uses landing height only while parked, gear down and deck normal Y >0.99.

C# predicts only those movements/contact rules. It **never changes HP, inventory, credits or progression**. Reconciliation restores `gd` and `park` before replay. `Game.ServerParked` / `ServerGearDown` change only on accepted authoritative self-state. Native UI requires the accepted server confirmation, current connected/playing session, negotiated docking capability and gear down; prediction alone cannot authorize it. Generation/match/reconnect clears confirmation; invalid/future/stale ack cannot create it. Gear-up immediately closes eligibility while awaiting the next server state. Station transactions remain blocked for1.0/1.1. Minor1.2 adds the explicit screened/tested service allowlist below; docking alone does not grant any other gameplay feature.

`native/fixtures/docking.json` records the exact current browser replay path for all **16 hulls × 7 standard/Garden appearances**, plus tilted/high-speed/radial/ceiling/below-deck/engine-off/release/takeoff cases: **121 × 600 = 72,600 steps / 2,420 checkpoints**. Original 1.0 movement/session fixtures are unchanged. Run `node native/tools/generate-parity.cjs --docking` only for a deliberate reviewed re-recording, not as validation. Protocol integration flies a real authenticated disposable pilot to the deck using ordinary commands, keeps sending during settling, raises gear and reconnects to the same pilot; `QUB3_TEST=0`, no teleport or save mutation.

## Transport scheduling and defensive decoding

`Session.Run` starts its I/O loop on the thread pool, never on Unity's rendered-frame synchronization context. A real-loopback C# test installs an intentionally unpumped caller context and verifies zero transport posts, normal flight and reconnect. Every queued frame carries a local connection generation; old/future-generation envelopes are discarded before decoding. Malformed current-generation messages fail closed, clear world/prediction/dock state and dispose the session. An isolated end cannot certify an unbegun world; chunks after end are rejected. Negative acks cannot mutate spawn or erase pending replay.

Native sequence and negotiated minor values must be safe integers. Native boost accepts literal `true` only, and flags must be nonnegative safe integers; malformed flags become zero. These changes are native-only: legacy browser coercion and authoritative axis/throttle limits are retained. In particular, the real reverse limit is **-0.45**, not the initial preview's -0.35 UI restriction; native controls now use -0.45 and a separate 600-step browser fixture verifies that range without replacing the earlier 1.0 fixtures. Native respawn resets server `inLast`/`ack` for the new spawn; browser spawn counters are not changed. Source-extracted spawn/input regressions are not substitutes for a complete native death/respawn gameplay acceptance test.

The additional checks include **266 C# adversarial assertions** and **12 source-derived Node tests**, with reproduced failing pre-fix negative controls. Peer support findings were independently reviewed/adapted; obsolete patches that reversed generation work were not applied. Physics/rules stay in Node/shared.js; no client repair, transaction, hit or reward authority was added.

## Native Hub services — additive minor2

Feature `hub-services` is enabled only with negotiated minor>=2. Native UI additionally checks `welcome.protocol.catalogHash` against the offline-converted service catalog's shared.js SHA-256; mismatch disables services rather than using stale prices/recipes. Node independently validates every actual price, ownership, material, quantity, escrow and reward. Catalog data is display-only, not authority.

Allowed service types: `starter,buy,upgrade,lo,mount,craft,fit,sell,refine,postBook,postOrder,workshopItem,equipLivery,project,license`. Native requests require an alive server ship parked at the Hub; predicted docking or a receipt does not grant permission. Legacy behavior and old minor guards remain unchanged. Weapon/skill flags are NOT enabled. Exact fields and UI/source catalogue: [STATION-CONTRACT.md](parity/STATION-CONTRACT.md).

`welcome.prof`/`prof.prof` and `cg` remain existing server data. Cargo/vault/credits/skills/fit/mounts/project/tradeSeq are copied atomically for display; no prediction of economic outcomes. `cg.receipt:{items,xp}` records automatic unload and may precede the confirming `m`; retain it pending confirmed dock while gear remains deployed, clear on takeoff/spawn/generation reset. Hull repair/unload are automatic, not new messages. `orderBook` retains `{rows,page,pages,orderId}` with at most20 rows; `liveryEquipped` confirms equip or returns error.

`postOrder` and `workshopItem` use exactly `tradeSeq+1`. A valid-sequence rejected operation can still increment tradeSeq: only authoritative cg resolves it. One request is outstanding at a time; no speculative debit/grant, no timer replay, and no reconnect replay. After disconnect or delayed response, refresh authoritative profile/sequence by reconnect before another transaction. Full pubProf omits transient cg used/cap/st fields; preserve last authoritative cg extensions when merging a profile update. All persistence/escrow remains in store.js/trading.js on Node.

Fixture `recorded-station.json` is a real disposable QUB3_TEST=0 recording:156 bidirectional frames,90 server frames, one receipt,11 books, four1.2 clients, old minor denial and unchanged legacy-browser profile parity. Verify source hashes with `verify-station-recording.cjs`, replay with `--station-recorded`. It contains synthetic public profiles only, not authentication cookies/passwords or real player data.

## Native sector traversal — additive minor 3

The current client **still requests 1.2 by default**. Explicit `--native-sectors`
(or the development-only sector smoke) requests 1.3. `sector-travel` must be
negotiated, not inferred from a received mode or supplied by a requested feature
list. Only `hub`, `haven`, `drift`, and `rim` are admitted; ranked/arena modes,
weapons, skills, mining requests, and fishing remain unsupported. Automatic
server gate traversal now observes the same native <=1.2 Hub-only boundary as
explicit sector entry; the browser path is unchanged.

- 1.3 `match` adds `sector`, which must agree with `mode`. The client allocates a
  new monotonic local **WorldEpoch** for every accepted match, even when the same
  socket returns to a previous MID. Transport generation, WorldEpoch, MID, ship
  and spawn identities must not be substituted for each other.
- `nw.begin` adds `sector`, exact `bodyCount`, total `voxelIntegers`, and
  authoritative `clouds:[{id,p,r,kind}]`. Voxel bodies add `sourceKind`
  (`asteroid`/`hulk`), original `sourceId`, expected `voxelIntegers`, and asteroid
  `tint`. Native assembles the original server-generated packed cells; no new
  local terrain generator or collision proxy replaces them. Bounded exact
  lengths, ordered offsets, material/coordinate/identity validation and aggregate
  budgets fail closed. Source voxels drive both prediction collisions and meshes.
- `nativeFlight.free` conveys the server's transient free-boost entitlement. A
  non-Hub self-state cannot silently guess it. This is a prediction input, not
  permission to grant an ability, damage, XP or an inventory item.
- 1.3 input packets additionally require current `mid`; stale queued input from a
  previous same-socket match is rejected. The existing input flags and budgets
  are unchanged. `vx`/`vr` events carry original field ID and cell ordinal (not
  packed-array offset); bounded pending edits apply atomically to source occupancy
  and update only that body's presentation. No client mining rewards are emitted.
- `rimwarn` adds current `mid`. Native displays the exact server-authored cargo
  and rounded value and defaults focus to **Decline**. Explicit acceptance sends
  `{t:"rimok",mid}` only for the current immutable warning. The server requires
  negotiated 1.3, alive pilot, matching MID and physical gate occupancy. Native
  consent resets when leaving the encounter. Closing/declining never sends an
  acceptance and cannot leak the same button into flight or services.
- Download completion is not visual readiness: native first validates full world,
  schedules original meshes, and waits for actual initial geometry, sky, gates,
  and clouds before releasing normal controls. Mesh scheduling continues while
  the readiness gate is closed. Any failure leaves sign-out/recovery reachable.

### Original recovery policies, not a stationary-ship guarantee

Hub and Haven disconnects recover through the original Hub entry policy. Drift
resumes near the saved pose but the original spawn path can then impart forward
motion; immediate accepted-match comparison is separate from later braking.
Black Rim may reclaim the **same still-alive ship and spawn** while its original
server ghost remains; that ghost can move under the unchanged Node simulation.
Neither an old pose nor a stationary 60-second ghost is promised. Death/expiry
and cargo-loss scenarios require separate tests and must not be described as
universal progression/cargo preservation.

Native ghost reclaim now resets only its input ACK with the already-reset
queue/sequence cursor, before sending match admission. Browser ACK behavior and
ship/pilot/spawn/position/velocity/loadout/progression are retained. The native
future-ACK rejection guard is unchanged. This fixes the real deadlock where a
fresh predictor at sequence zero could never accept the old ACK needed to enable
its first input.

Regression gates include source-executed browser sector movement (34 cases,
1,794 steps), original collision/occupancy comparisons (369+18), bounded-world
adversarial checks, original art/media/source receipts, unchanged Hub recordings,
and actual authenticated native traversal/recovery. See the latest evidence
report for which real combined-player routes passed; source tests or a ready
screenshot alone do not establish a complete route or full feature parity.

### Finite native ghost AI initialization

Original human ships omit the AI `skill` field. The original Black Rim ghost
step can fall through into `botThink`; with an enemy target, undefined skill can
produce non-finite commands/transforms, serialized as null. Native clients keep
rejecting these malformed transforms. For the native ghost transition only,
missing/non-finite AI skill is initialized with the existing server
`skillOf(rating)` rule, as the ordinary server AI handoff already does. Existing
finite AI skill and original ghost movement/killability/duration remain intact.
No client position fallback, no frozen ghost, and no changed double-step/AI
policy substitutes for original rules. Browser-created ghosts are deliberately
unchanged by this development fix; their pre-existing missing-skill defect is
reproduced and disclosed, not represented as correct behavior or silently fixed
for the live service. A general browser-server correction requires separate
review/release authorization.

## Native combat intent — additive minor 4

Default clients still request **1.2**; `--native-sectors` requests **1.3**.
Only explicit `--native-combat` (or the development combat smoke) requests **1.4**.
It requires both `sector-travel` and `combat-fire`; it never infers permission from
an event or accepts a server-selected higher minor than requested. Old clients,
browser coercions, metadata row22 and authoritative simulation remain unchanged.

For negotiated minor4 with `combat-fire`, input adds **1 primary** and **2 secondary**
to the existing movement/gear mask. Tool/skill bits4/8/16/32 remain blocked. Non-fire
commands keep the original9 columns. Fire commands append original browser fields:
`[seq,yaw,pitch,roll,strafe,lift,throttle,boost,flags,timeMs,aim0x,aim0y,aim0z,aim1x,aim1y,aim1z]`.
Aim vectors use network coordinates; `timeMs` reproduces the original browser
server-offset smoothing and `Math.round(serverNow-130)` rewind presentation time,
not raw local UTC. The existing Node rewind limit, aim validation, input budget,
weapons/heat/cooldowns, hits, damage and rewards remain authoritative.

Minor4 `in.tg` admits only a nonnegative safe integer. Zero explicitly clears the
old requested target; invalid values cannot replace it. The server still validates
actual lock eligibility. Default and non-targeting lanes send **tg:0**. Explicit
`--native-targeting` uses the original browser-local picker/lock and source-known
per-slot lead on admitted fixed steps. Node still validates target IDs and
owns all hit/lock/damage results.
See [bounded targeting contract](parity/TARGETING-CONTRACT.md) for supported guns,
unknown facts, frame ordering and unaccepted real player/latency/visual gates. Mouse0
and pad RT>0.35 request primary; Mouse2 and LT>0.35 request secondary.
Without a known selected target, native nose aims remain prediction-based
presentation, not a hit/position authority.

Accepted self `m.w` displays original seven fields
`[heat0,heat1,overheatFlags,cd0,cd1,side0,side1]`; malformed values cannot partially
mutate it. Negative cooldown and heat slightly above1 are valid source crossings,
not reasons to invent a client cooldown clamp. Reset on match/generation/death/spawn.

Original `e` combat records are receive-only:

- `['f',shipId,[origin],[[velocity],...],slot,lockTargetId]` pools kinetic/rocket/mag visuals.
- `['bz',shipId,slot,dx,dy,dz,length,hitShipId]` pools laser visuals.
- `['k',killerId,victimId,...]` updates a bounded death feed; snapshot row15 alone
  supplies the local respawn countdown. The server automatically respawns; the
  native overlay sends no invented respawn request. Local spawn clears pools,
  weapon readout, prediction and death state through existing epoch guards.

Native currently renders server-confirmed own shots too (no speculative own shot
anticipation). Visual homing does not test hits or move authoritative entities.
Hidden actors remain hidden even with buffered transforms. Pools are bounded512
projectiles/128 beams, with one shared mesh/five materials and explicit disposal.
This contract enables firing, not full combat/SFX/death/ranked parity. Actual
Linux laser+kinetic emit/reconnect smoke does not establish damage, kills or all
weapons. See the combat evidence report for exact accepted tests and blockers.

## Native skill intent — additive minor 5

Only explicit `--native-skills` (or development `--native-skills-smoke`) requests
**1.5**, requiring `sector-travel`, `combat-fire` and `skill-requests`. Default1.2,
sector1.3 and fire1.4 remain unchanged. The three original skill requests add
**4 / 8 / 16** to flags; the exact mask is991. Tool32 remains blocked. Skill-only
inputs keep9 columns; combined fire keeps16. No extra client effect/health/target
payload is introduced, and all outcomes use the existing Node skill methods.

F/Y, R/D-pad Up and C/D-pad Left are gated input intents, not effect decisions.
Dock/services and View chords own their existing actions. R on1.5 repairs;
Reconnect remains in the native menu. Coalesced edges drain only in the admitted
Game.Step; never on Flush, a refused Step or each catch-up command. Identity,
focus, overlays, readiness and life transitions clear pending ownership.

Native own cards consume accepted `m.sk` and the last own turret row of complete
`s.tu`, not remote timer flags. Unknown/missing optional data is not ready/zero;
no local countdown or heal is invented. Recall READY is advisory, not a request
veto. [Skill request contract](parity/SKILL-REQUEST-CONTRACT.md) bounds parsing,
input safety, real-player smoke and pure tests. The subsequent
[skill-flight/profile contract](parity/SKILL-FLIGHT-CONTRACT.md) adds native skill-aware
movement/replay, cockpit recovered gauges and accepted profile.fit ingestion
**without a protocol change**. Scoped tether-owner binding, active-device glyphs,
all skill effects/VFX/SFX and full gameplay acceptance remain incomplete. No new
authority or live service enablement is authorized.

## Composed native mining 1.7, social 1.8 and competitive match 1.9 — opt-in

This isolated composition builds on real lead mining7 (including fishing6), not a
numeric imitation. `--native-social` opts into **exact 1.8** and inherits the
mining/fishing/skills/combat/sector host; `--native-matches` opts into **exact
1.9**, inherits that same actual social+mining+fishing host and enables only
`competitive-match`. Default 1.2, browser/legacy and <=1.7 masks and request
paths stay as before. The followup below composes real 1.10 and 1.11 into this
host; `Session.SocialWelcome` (8), `Session.CompetitiveWelcome` (9–12),
and `Session.SalvageWelcome` (10–12) require *all* inherited flags and a typed
`chatDisabled` flag where applicable. Game
refuses a downgraded or incomplete welcome. Never infer permission from minor
or a caller-supplied features list without the exact accepted gate.

At **1.8 and later through 1.12**, server `allows()` adds only the original `chat`, `pcreate`,
`pjoin`, `pleave`, `pinvite`; see [social contract](parity/SOCIAL-CONTRACT.md).
Only **1.9 and its 1.10/1.11/1.12 descendants** add `queue`, `cancel`, `practice`, `duelchallenge`, `duelaccept`,
`duelcancel`. Existing `leave` is still allowed, but a 1.9 competitive leave
needs its current server MID. Original Node owns teams, party eligibility,
matchmaking, bots, score, hits, Elo, progression and saves. There is no `ready`
request, fabricated result/rank, or authority migration. All older mode
admissions and source input masks remain in force.

The server adds its *own* MID to 1.9–1.12 competitive arena `s`/`e`/`end`, and sector identity to
arena `match`/`nw.begin`, never to the browser or older native peers. Only the
exact competitive capability can enter `tdm`, `dom`, `solo`, `duel` world chunks;
StrictSector is still mandatory for all other worlds. The native world uses
original server cover voxels/collision, source arena torus values and a
visual-only ring plus the original browser's Hub-panorama fallback. Existing
ACK, prediction, movement, tether, remote interpolation, combat and mining
ordering remain in place. Typed match state scopes server queue, duel, scores
and authoritative result/profile by generation, epoch, MID and Hub/arena
lifecycle; MID-less lobby and offer messages are accepted only in live Hub.
Countdown suppresses Step until accepted zero. The sector-only source-death
notice bridge assumes unknown `G.over` is null; arena notes are **withheld**
from that bridge rather than faking sector death state. A separate native
match panel displays _only_ accepted score/result/profile data. Match result
`res`, `practice`, `skirmish`, `forfeit`, each row's `human`, and an offer's
`incoming` must be present and typed as original Node emits them: missing is
unknown, never fabricated as loss, ranked, AI or outgoing challenge. The social
party panel is present at 1.9; group queue eligibility remains Node-owned and
requires real player validation, not a synthetic client `ready` command.

Source-executed comparisons, actual Core+Runtime C#9 compilation, and
ordinary authenticated disposable loopback flows prove bounded source paths,
not Unity Editor/player readiness, completed timed match outcomes, organic
hits, every mode/objective, input hardware, visual parity or release acceptance.
See the external `matches-compose` handoff for exact receipts and open gates.

## Inherited native salvage 1.10 and race 1.11 — source/Core/socket bounded

`--native-salvage` requests 1.10. `--native-races` requests 1.11 and
also installs the real native 7 mining, 8 social, 9 match and 10 salvage
hosts. Default 1.2 and legacy browser requests keep their old masks and
payloads. Each negotiated 1.10/1.11 welcome requires the **complete** prior
mining/fishing, social, competitive and salvage features; 1.11 additionally
requires `race-intent`. A minor number or one isolated feature is insufficient.
Opt-in 1.12 tutorial is added below; all earlier versions remain intact. Server predicates are nested:
10 salvage requires real 9 competitive/8 social/7 mining/6 fishing, and 11
race publications require salvage and `race-intent`.

In source sectors, original `wrecks`/`wk`/`wr` are display-only. The H/D-pad
Down action honors Peachskip offers/pockets first, then requests the nearest
eligible server wreck. Server `hackStart`/`hackEnd` alone decides the puzzle
seed, completion, loot, cargo and persistence. Native `hack`/`hackdone`/`hackx`
are admitted only at a current source MID/spawn in a sector with salvage
capability; `hk`/`hkr` and native `e` carry server scope for 10–12 only.
See [the salvage contract](parity/SALVAGE-CLIENT-CONTRACT.md).

In Haven/Drift/Rim at 11, `nw.begin.raceCourse` is copied exclusively from
already generated source `Match.track.gates` after original rock/hulk
clearance. Exact 8/10/12 bounded rings, normals, par and source names are
required; Hub and competitive arenas have no course. Only original server
`race` and `rboard` publications receive `{mid,sp,sector}` for 11–12, after
source results are computed; 10 and below retain old messages. Scoped Core
publishes go/gate/end/off, leaderboard and PB to native ring/HUD and source
center; no native message starts/completes a race or grants credits/rank.
The server's unmodified `raceTick`/`raceDone` and persistence remain sole
authority. Original-source oracles, all-Core checks, compiled negatives and
an authenticated Hub-only race socket do **not** verify a completed lap or
Unity Editor/player/GPU/physical input acceptance.

## Opt-in native tutorial 1.12 and first outing guide — source/Core/socket bounded

`--native-tutorial` requests exactly 1.12; it installs the actual prior 6 fishing,
7 mining, 8 social, 9 competitive, 10 salvage and 11 source race host. A typed
exact-12 welcome must include **every** prior feature plus `tutorial-intent` and
typed `chatDisabled`. No later minor, isolated feature or earlier native client
gains tutorial operations. Default 1.2, legacy browser and ≤1.11 behavior, masks
and authority stay intact. `allows()` admits only original `tutorial`, `tutoffer`,
`tutdone`. The original server retains its tutorial practice arena, drones,
`TUT.min=0`, simulation, progression and save; native `tutdone` additionally
requires current server match MID/spawn. Original browser requests remain unscoped.

Accepted `match.mode=tut` with `tutorial:true` and no sector opens the source
empty ARENA=1000 flight world. Strict world chunk admission requires matching
identity, original torus, zero bodies/clouds/gates and zero voxel budget. A
visual-only course ring and original star panorama render independently of
sector and competitive arenas. Menu and HUD offer source five-step prompts from
accepted own motion, kills and skill telemetry. `Finish` requires the local
readout then waits for original Node `tutdone` with an accepted profile before
showing completion and requesting scoped leave/Hub return; skip never completes.
The server does **not** validate client lesson steps and no client grants XP,
credits or save flags. See [first outing contract](parity/FIRST-OUTING-CONTRACT.md).

Original source-executed guide/tutorial oracles, installed all-Core checks, real
disposable authenticated Hub/tutorial/socket lifecycle and genuine compile-only
Unity references are bounded evidence, **not** actual Editor/player, rendering,
real input/audio, platform, release or full parity acceptance.

### Greenhouse entrance orbit (v33.4, additive `greenhouse-orbit`)

Native 1.3+ can request `greenhouse-orbit` alongside `greenhouse`. The server
only echoes `greenhouse-orbit` when both were requested. There is no minor bump.
Omitting the capability never grants a client a moving gate. Older clients may
fly while the gate is static during the split-feed rollout.

- A capable client's Hub `nw` begin can include `gateOrbit: { mid, epoch, ts }`.
  The Greenhouse gate's `p` is evaluated at `ts`. All values are integers; `epoch`
  is a durable UTC millisecond activation time, `ts` is server milliseconds, and
  `mid` is the Hub match ID. Before cutover the metadata is absent. The other
  sectors and private Greenhouse `nw` remain unchanged.
- The Hub sends `{ t: 'gateOrbit', mid, epoch, ts }` approximately once per
  second when the orbit is scheduled or active. This also starts the orbit for
  clients already in the Hub. Apply only to the current Hub world and retain the
  first accepted epoch for that world. Ignore old clock samples. Estimate time
  using the local monotonic clock, correcting sample error with a bounded slew.
  Reinitialize on reconnect/world change. A browser can request the same
  capability in its top-level `hello.capabilities` and receives Hub `match`
  metadata and the same scoped updates. This browser option is presentation
  only; it does not grant the existing native-private Greenhouse console.
- Orbit v1 (`shared.js`, mirrored by native `World.GreenhouseOrbit`): let
  `e = max(0, ts - epoch)`, in ms; `run = e < 20000 ? e²/40000 : e - 10000`;
  `a = 2π * (run % 1800000) / 1800000`, `u = min(1, e / 90000)`. The wire
  center is `(1860 sin(a), 220 + 440 u²(3 - 2u), 1860 cos(a))`, and the gate
  faces radially. The 660 m cruise altitude clears cross-Hub approaches; the
  start at `[0,220,1860]` avoids a cutover jump. The server evaluates before Hub
  simulation and uses a swept 42 m trigger in gate-relative space.

Release sequencing and durable host state: see [`docs/greenhouse-orbit.md`](../docs/greenhouse-orbit.md).
