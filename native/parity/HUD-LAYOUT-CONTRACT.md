# Native HUD overlap and panel-budget repair — partial

This is a small native presentation repair, **not full original HUD/CSS parity**.
No Core/Host/input/network/clock/authority changes. Reviewed source baseline6fb955f,
source-informed peer final HUD handoff, with independently compiled initial35-base
counterexamples retained outside the checkout. Use33, not35.

- Cargo occupies logical y14..66. Non-Hub generic notice moves from45..72 to74..101,
  leaving8 logical units; Hub/no-cargo stays45. Existing NativeHUD GUI.matrix uses
  min(width/1280,height/720). No text/font/state/admission or input changes.
- SectorNavigation remains a **native supplemental**, raw-screen panel, not an
  original CSS guide. Host origin/360width/210maximum stays unchanged. Draw keeps
  its original visibility/width>=240/height>=48 entry guard and same content.
- Actual panel height33+24*arrival+44*admittedGates: one gate77, one+arrival101,
  no content33. Preserves every gate/arrival which fitted the old budget: four
  gates fit210 and arrival alone fits57. Heading ends28; gate y+42<=height−5.
- Scene, GUI state restoration, pointer/controller/input ownership, original
  cockpit layers28+29, fonts/audio/settings/accounts, READONLY1.4 vs actionable1.5,
  private life/admitted Step/ACK/tether/Hidden and streaming guards unchanged.

[Portable installed-source checks](../../tests/HudLayoutChecks/README.md) compare
24,750 prior Draw-admission cases and11 viewport scales. They are not execution of
Unity GUI/font/layout or browser DOM/CSS. Genuine Editor/player and actual rendered
frames are a separate required gate; record actual results, not inferred passes.

## Still open

Original CSS center starts30% and warning bignote is a distinct50%-translated node;
current Game.Note is not equivalent. Original note routing3.2s/2500ms and sector
arrival scheduling/death writers are separate work. Original safe includes Haven,
original Hub cargo/cockpit visibility differ from current native policy. This repair
does not silently change those behaviors. Large-font/long-text/wrapping/small-screen
raw anchors, Host header/error, world labels/banner/other canvas overlaps, complete
reticle/lead/lock/radar/skill styling/full UI and pixel parity remain unaccepted.
