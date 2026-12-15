# Source-projected target and gate cues — offline bounded continuation

Stacked on owner-integrated `b72716389c93bf89737441fc576bc8454801634e`.
Only original `public/_partB.js` `drawHUD`, `bracket`, `edgeArrow`, `navOn`,
`labelSlot` and exact sector catalog in `shared.js` inform the source path.
This is not a renderer/player/actual hit acceptance result.

- Every locally visible, already-admitted scoped actor uses the host's **same
  unrounded pre-Pump camera/pose clock** as WorldView. Source strict 16px
  projected bracket bounds, source hull radius/clamp/corner lengths, native
  selected-vs-unselected 2.4/1.4 strokes, team/Spectrum-shift colors, and
  enemy bars ONLY with accepted latest typed HP/shield/maxima. Enemy cloak,
  missing time/V/flags, death, enemy engine-off, unknown hull, wrong
  generation/world/MID/spawn/reference and menu/own death withhold cues.
  Ally engine-off remains visible. Unselected enemies do not get an invented
  name, hit, carrying-V or lock indicator. Accepted nearby human allies
  display source `name ◆` only at <450m. The selected card/bracket/lead/LOCAL
  lock diamond continue in the integrated prior HUD and are not overwritten.
- Offscreen/behind enemy edge arrows use **camera-local x, -y** and source
  28px viewport edge / triangle / 0.75 alpha (1 for locally selected).
  No incoming `G.lockSet` exists on the admitted native wire: never treat
  local `LOCKED` as a server lock or pulse every enemy. The separate
  `G.lockSet` red pulsing ring and carrying-V text remain explicitly withheld
  until validated facts exist.
- Projected sector gates use only a validated, **atomically ready public world**
  from `SectorNavigation`, with exact source destination name, Black Rim risk
  suffix, predicted source-coordinate metre distance and 28/40px strict
  marker bounds. Behind/offscreen gates use the original edge-arrow placement,
  0.9 alpha and label collision slots; accepted surviving Guardian/Dreadnought
  capital name/range marks precede gates. The old supplementary bearing panel
  and WorldView's unqualified/unselected name labels are FALLBACK ONLY when
  source projected cues cannot draw; do not duplicate labels when projected.
  No fabricated gate threat, waypoint, reticle hit or V value.
- GUI owns one 16×14 triangle texture (destroyed with HUD), three cached gate
  label styles, fixed 32-slot collision buffer and bounded per-actor/name and
  per-gate range strings. No scene GameObjects or per-Repaint font/texture
  construction; font glyph width measured in existing native Chakra, not
  browser pixel-identical text metrics. World-origin rebase uses existing
  `WorldView.Relative` and raw doubles for gate distance.

The browser also renders beacons, wrecks, tutorial/outing/Haven route,
mining/fishing/race objectives, damage floats, incoming lockSet effects and
several HUD overlays; their data/order/visible screens are NOT accepted by
this change. Browser DOM scale, every font collision with unrelated notices,
GPU triangle raster, Linux player screenshot, crowded actor performance,
network latency and real server target/lock/hit remain for the owner to assess.
No Node/wire/gameplay/input/target adapter/Flight/ACK/authority change.

Offline tests: `tests/ProjectedCuesChecks/README.md`. Source VM executes the
unchanged pinned browser functions and original shared catalog; C#9/net8
checks compile **all installed Core** plus the actual source Runtime geometry
and navigation, not a translated/mock Game. Separately compile all Core+Runtime
against genuine Unity `netstandard2.1` references. The net8 test runtime is
only an offline runner, never Unity's target. Even all passing offline checks
are not Editor/build/player or visual parity.
