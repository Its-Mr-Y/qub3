# Selected target / supplemental native HUD collision — bounded source repair

Branch `dev/native-wave5-hud-collision-20261212` starts at owner-integrated
`afdc599dbd55d844deeacf689d1485ceb44b3d4e`. Source-only worker change;
**no Unity Editor/project import/build/player or new screenshot evidence**.
The reference is the lead's earlier 1280×720 Linux build2 selected Lockjaw PNG
`lead/player2-combat/native-target-check-7e7b53fd-1-2-3-1-4-1.png` in the
shared output tree. It shows the native Drift gate panel (`x890..1250`, y130)
covering the source-positioned target card (`x1004..1260`, y124) and the extra
native sector+gear banner across the chase ship. It also shows two native
Lockjaw labels with differing camera-vs-ship-relative distances. These are
observations of the **prior** player, not a claim about this commit's rendering.

## Changed presentation, not authority

- `_head.html` fixes `#targetcard` at right20/top124, content230, pads10/12,
  left border2 and hides it for physical viewport width <=760px. Existing
  `NativeHUD.TargetCard` remains fixed in logical CSS-equivalent units, including
  its 40/60/80px native row height and 20px rows. New **pure**
  `HudCollisionLayout.LogicalTargetCard` is used by the actual card Fill and
  `TargetCard` scales exactly those same drawn bounds by the actual native HUD
  `min(Screen.width/1280, Screen.height/720)` matrix. No arbitrary constant
  target-sized reservation, guessed shield/gear/weapon, or changed CSS card
  placement. Browser font line-height/pixels can differ from this existing
  native 20px-row approximation; real visual parity is unproven.
- Only a cached, admitted and named selection whose `TargetFrame` passes the
  existing generation/world/MID/spawn/hidden/cloak/engine-off/life gates can
  reserve a card. Shield/through rows are measured only from typed accepted
  shield ID and both accepted, supported local weapon facts, exactly as the
  card itself renders. Nav placement does not send packets, choose a target,
  change the server, or mutate the original frame/lock/lead geometry.
- The optional **native-only** `SectorNavigation` stays x=width-390, y130,
  width360 and retains its original row admission when it fits and doesn't
  intersect the card. At the selected 1280×720 full card, it moves only to
  y212 (80px card bottom +8), retains its 13pt text/old gate rows, and leaves
  the target card fixed. At 640×360 the 360px supplemental gate panel yields
  instead of covering the centered reticle/ship or shrinking clipped gate text.
  Short viewports where complete previously admitted gate rows cannot fit
  similarly yield. The earlier native panel **row admission is unchanged when
  it is drawn**, but the new safe-area rule intentionally suppresses the
  supplemental heading/arrival/entire panel in those cases. No browser
  identity/source gate itself is removed: `SectorGateVisual` still draws the
  accepted 3D original gate meshes, and source accepted arrival notices and
  flight readouts remain owned by their existing paths. Source browser's
  **projected gate marker labels and edge arrows** are not fully ported; do
  not mistake the remaining 3D gates for complete browser navigation cues.
  The 48px `SectorNavigation.Draw` input guard remains; a heading-only plan
  gets a 48px input budget but paints its prior 33px heading box.
- `_partB.js` original `drawHUD` draws an on-screen selected enemy's name once
  directly under its bracket; it does not draw a second generic world label
  above the selected ship. Suppress only that duplicate **native WorldView**
  label when the same admitted named selected target has a valid projected
  `TryBracket`; nonselected labels, unclamped/offscreen/unknown/stale actors,
  reticle and current remote-motion clock are unchanged. The two readouts
  used different baselines (camera distance vs own ship distance). No client
  target selection is treated as a server hit or lock acceptance.
- Original `engineHUD()` leaves `#landinghint` empty during ordinary Drift
  flight unless docking guidance or engines off applies. Native extra
  all-sector gear/sector banner now yields while flying there to stop covering
  the chase ship. Hub legacy banner remains on large viewports. The engine-off
  warning remains in noncockpit modes, relocated at physical y70 only on
  <=760px to keep it above the reticle/ship. That narrow safety layout is
  native-only, not an assertion of pixel-identical browser landinghint CSS.
  The optional native panel's loss at 640 also means no native per-gate bearing
  text there; this dependency is explicit, not silently marked accepted.

## Offline gates and remaining acceptance

`tests/HudCollisionChecks` drives **unchanged original** browser `drawHUD`,
`targetHUD` and shared.js via the existing source VM oracle (1,024 fixtures,
6 negatives), then compares actual all-Core/pure bounds for original CSS facts,
full-size viewport + card combinations, malformed/nonfinite inputs, selected
screenshot geometry, 640×360 safe area and five independently compiled wrong
variants. Installed target Core/HUD/nav layout/responsive suites and genuine
read-only Unity C#9/netstandard2.1 all-Core/all-Runtime reference compilation
are source checks, **not** Unity rendering or visual/player evidence. Lead must
build and rerun actual combat selected-target screenshot and small-viewport
flight before accepting whether all drawn panel/target/ship/source notice
regions are visually separate. Fishing Drift refusal remains independently
unresolved; neither these tests nor a target PNG accept fishing.
