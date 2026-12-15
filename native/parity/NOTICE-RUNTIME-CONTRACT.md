# Native source notice runtime — bounded installed continuation

The native game now emits an event **once for each accepted server `note`**
without comparing `Game.Note` text; that public field remains a diagnostic for
fatal/reconnect UI and is no longer a flight-HUD notice. The event carries the
source-equivalent match-state witness, known string/null message, loss truthiness
and the existing pre-Pump host frame clock. Missing or unsupported message types
are not guessed into a known string. Original note routing priority is loss,
match big-pattern, station, match center, then menu. Station accepted-note text
owns the station notice label; station service diagnostics remain fallback.
An accepted server `left` opens the native menu before subsequent menu notes;
new matches close the old menu. Loss also opens the native menu with a
bounded accepted Black Rim receipt (see [receipt contract](RIM-LOSS-CONTRACT.md));
Node remains sole cargo/inventory authority.

The three FINAL reviewed source packages were installed in order: notice layout,
scoped state and display; arrival plan/one-shot shell; death writer extension
on that notice state. `NativeSourceNoticeBridge` binds a **new native match's**
known empty presentation projection to session generation, world reference,
world epoch, MID and own actor identity/typed scope. Do not import old DOM slots
as if they were known. Source center slots remain scoped to a match across an
accepted *own spawn*; the pending arrival is **also** pinned to the original
spawn. Old callbacks cannot write after retirement, even for an A→B→A sector.
World-loading, reconnect, sign-out and teardown retire the scope; callbacks are
scheduled once per accepted match. Original sector `enter` queues its own
`['add', info(ship)]` before `sendStart`; the new native match/world transfer
arrives before that same-spawn add, while original browser `onEvent` ignores the
already-known own ID. Native `Game` constructs a new `RemoteShip` on every add.
The scoped bridge now follows **only** an accepted typed same-life own add from
its exact bound prior actor, private admitted Game own scope, matching generation,
MID, world reference/epoch, actor ID and predictor spawn; it retains notice
snapshots, deadlines and the single pending arrival instead of re-running Match.
An unobserved/manual dictionary replacement, contradictory alive/spawn, missing
prior/typed spawn, stale or retired owner still cannot bind. No frame-by-frame
repair, notice clock reset, server registration/wire/ACK/flight/input change, or
new authority is introduced. Native sector metadata comes from the four
shipped original `shared.js` arrival strings and `SectorNavigation` original
names at due delivery. Hub uses current supported native **keyboard** defaults
Y/N/Enter, never pad labels; customizable browser bindings are not ported.
Unknown sector/catalog values withhold a callback, not fabricate arrival text.

Original absolute `performance.now()+2500` milliseconds use the captured
unrounded `Time.realtimeSinceStartupAsDouble` before Pump. The deferred callback
is due after 700 milliseconds on that same host clock. The source center timer
uses the independently supplied admitted HUD `dt` (source cap 0.05 seconds,
zero-raw fallback .016). A callback, Draw, Snapshot, OnGUI Layout or Repaint
never advances either timer. Center/big view draws once per Repaint using the
original imported font faces, CSS-inspired center top30%/warning center50%,
raw viewport width, richText=false and GUI state restoration. The bridge
advances only with match/world/own-ship HUD admission, including a dead own ship,
not `LocalAlive` as a surrogate for source P. Native menu/station/loading can
hide the view without turning a draw into a tick.

The original center `_d` death writer runs **after** the HUD prefix. Source
match start establishes `G.over=null` for supported sector matches; the original
checkpoint had no result modes. The separate [arena turret/phase followup](ARENA-TURRET-PHASE-CONTRACT.md)
adds only current accepted competitive9/10/11 match/over/end phase facts; no
`Finished==null` inference and no changes to sector notice routing. Alive ticks invalidate cache. A dead accepted kill with known
killer fact and finite authoritative snapshot countdown uses exact-cache equality,
`Destroyed` plus original subtitle, and renews 0.2 seconds every admitted
frame. Dead snapshots without a confirmed killer fact or server countdown
withhold the death writer rather than infer a respawn timer or `deathBy` name;
existing native server-countdown overlay is preserved for that path. No local
respawn request, death state, Step, replay, ACK or server data ownership changes.
The source death center replaces only the old native death *panel* when its
writer is actually admitted; feed and damage feedback remain.

**Not accepted:** native rim-loss receipt has not had real Unity/player or cargo
acceptance; old DOM content across matches is not migrated; source HUD contains many other center
writers (kill, rank, objectives, click, launching, etc.); original keyboard
rebinding, exact DOM/CSS typography/shadows, all message/window layouts and
original event order across transient world-download races remain incomplete.
Unscoped server notes without MID cannot be disambiguated after a same-generation
match change; stale transport generations and old scoped callbacks are rejected.
Full game parity, live damage/automatic-respawn/player visuals and Unity Editor,
player, Linux/Windows build, physical device, speaker, console acceptance are
**not** inferred from portable compilation and source execution. Lead owns real
Editor/build/player/screenshots and integration with other branch hooks.

The same-life registration correction has offline original `server.js`/browser
writer execution, all-installed-Core replay and semantic wrong-variant controls,
plus a genuine C#9 Unity-reference compile; **it has not been verified in an
Editor or player on this branch**. The lead retains real Linux player death,
GUI placement and automatic Hub return acceptance.
