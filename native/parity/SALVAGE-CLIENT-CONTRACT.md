# Opt-in native 1.10 wreck salvage/hacking (bounded, unaccepted in player)

Source anchors: `shared.js` `HACK_R=45`, `hackGen`, `hackEval`, `rot4`, `hackNodeOf`;
`server.js` `wkEv`, `Match.hackStart`, `Match.hackEnd`, own-wreck pickup and
`handle` hack/hackdone/hackx; `public/_partA.js` WRECK_GEO/CRATE_GEO and
`wreckAdd`/`wreckRem`; `public/_partB.js` `hackTarget`, `tryHack`, `hudMode`,
`openHack`, `renderHack`, `hackTick`, `hackResult`; `public/_fishart.js`
`peachFieldAction`. The original Node loot, RNG, success/failure, cargo-cap,
Salvage/Hacking XP, respawn and Store/milestone rules are **unchanged**.

- Explicit `--native-salvage` requests `qub3-native` **1.10**, including the
  existing fishing6/mining7 prerequisites. Default remains1.2, `--native-mining`
  remains7. This isolated baseline clamps requested8/9 to7; it advertises no
  social8 or match9 feature. Those are separate owner integration branches.
  Exact10 welcome/feature gating is checked by both Session and Game. The
  original browser and <=7 `hk`/`hkr` shapes remain byte-identical.
- Native-only hack/hackdone/hackx require a negotiated salvage capability and
  exact match ID + actor spawn, a live sector ship, and a valid safe ID/active
  original server puzzle. A malformed answer cannot invoke original hackEnd's
  failure burn. Only native10 `hk`/`hkr` and event `e` include the match scope;
  the original handlers still run with unchanged server authority. No invented
  version8/9 actions, fire masks or fake fish/tag outcomes are introduced.
- Game receives initial `match.wrecks` and buffers matching-MID `wk`/`wr`
  during sector download (1024 bounded; overflow retires the set), publishing
  only after current-generation/WorldEpoch/MID validation of accepted sector
  voxel/body counts and edit witness. Hacking also requires the admitted own
  spawn and current prediction world. Wrecks persist visually
  through death; new matches/reconnects clear them. A matching-ID `wk` updates
  item count/owner without moving the original mesh position. Source voxel
  crates and lock-striped containers are constructed with the existing native
  vertex-color voxel builder; only accepted server positions are rendered.
- Nearest wreck (including *own* wreck), not nearest hackable object, has the
  source's 45+60m hint window. An own wreck gets a fly-through notice; Node
  alone handles its scoop/cargo. Beyond45m gets a range notice. H / unchorded
  D-pad Down first requests an accepted Peachskip offer or pocket via the
  existing fishing channel, then falls back to the nearby hack target. A
  request does not open the modal; only scoped Node `hk` does.
- The original seeded randomized-Prim 5×5 wreck / 6×6 container puzzle is
  drawn from the Node seed, level and original stack list; the client only
  rotates tiles and previews graph connectivity. Mouse click or selected tile
  (arrows/D-pad; Enter/Space/A) rotates. Q/Y submits clicks once; Esc/B aborts
  and closes locally; timer expiry sends clicks. The modal blocks Host flight,
  targeting and skill input from its first accepted frame. Result/interrupt
  feedback is sourced solely from scoped Node `hkr`; profile/cargo HUD stays
  dependent on Node `cg`/`prof`. No local cargo, XP, failed-burn, success or
  outcome prediction is installed.

Evidence is under the lane's private `salvage10` output: **fresh executed
original-JS shared puzzle + browser proximity/Peachskip oracle vs actual all-
Core Game**, strict malformed/stale/world/count/fit/capability negatives, six
separately compiled wrong Core variants, three wrong backend variants, original
Node authenticated failure→abort→success/`cg` sockets on own19202/19203,
portable native regression and genuine C#9/netstandard2.1 Unity-reference
compile. Unit fixture regressions must remain green; these checks are NOT
Unity Editor import/build/player/visual or physical controller acceptance.
Full source-visual/audio parity, all wreck/sector/loot/cap cases and
Windows/console/hardware evidence remain open for the lead.

Composition followup: native 1.10 and 1.11 inherit actual 7/8/9 features and
strict welcomes; separate disposable 19194/19195 sockets passed on the composed
branch after one prior legitimate refusal when randomly populated containers
were absent at the fixture start. The original lane evidence on 19202/19203
remains independently scoped; none of this is player or visual acceptance.
