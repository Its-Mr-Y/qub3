# Ship Video preference / original Garden geometry checks

Node 24, SDK8 (`$DOTNET`), own disposable output folder. From the repository root:

```sh
node native/tests/ShipVideoChecks/ship-video-garden.cjs "$OUT/garden.json"
node native/tests/ShipVideoChecks/ship-video-source.cjs "$OUT/video.json"
$DOTNET run --project native/tests/ShipVideoChecks/ShipVideoChecks.csproj -- "$OUT/garden.json" "$OUT/video.json"
node native/tests/ShipVideoChecks/ship-video-mutants.cjs "$OUT/mutants" "$OUT/garden.json" "$OUT/video.json"
node native/tests/ShipVideoChecks/ship-video-lifecycle.cjs
$DOTNET run --project native/tests/SettingsChecks.csproj
```

The Garden oracle executes the **original** `_garden.js`, `_world.js`, `_partA.js` geometry generator and `_liveries.js` layout/body for all six Garden skins. It compares their full buffer arrays and hull scale to the SHA-pinned immutable shipped `OriginalArt/*.bytes`, then checks 797 sampled source UV/color vertices against **installed Core** under the Unity reflected +Z coordinates. It does not run Unity's `CombineMeshes`, mesh importer or shader. The Video oracle executes original `setVisualMode`, `visualCombatSync` and `applyShipFinish`, including mode-change pulse reset and preservation of livery/cloak. Installed Core/Runtime settings and six separately compiled wrong variants are checked. Static lifecycle checks catch 14 additional scope, preference/row, and effect-gate wrong variants; these are not Editor/player/menu acceptance.

The single native Video preference controls only the original enhanced shield ripple now available; source livery, cloak and base engine/trail shaders remain active in either mode, and missing enhanced pipeline/atmosphere/extra exhaust/bloom is not faked. Further boundaries: [ship Video contract](../../parity/SHIP-VIDEO-CONTRACT.md).
