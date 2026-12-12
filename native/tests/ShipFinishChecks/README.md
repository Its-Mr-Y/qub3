# Ship finish/source checks

Use Node 24 and `$DOTNET` SDK8 with C#9. Run from repo root and choose your own disposable output folder:

```sh
node native/tests/ShipFinishChecks/ship-finish-source.cjs "$OUT/source.json"
$DOTNET run --project native/tests/ShipFinishChecks/ShipFinishSourceChecks.csproj -- "$OUT/source.json"
node native/tests/ShipFinishChecks/ship-finish-lifecycle.cjs
node native/tests/ShipFinishChecks/ship-finish-mutants.cjs "$OUT/mutations" "$OUT/source.json"
node native/tools/export-ship-liveries.cjs "$OUT/rerender"
```

The first script executes **original reviewed JS**, not a translated test-only Game. The checker compiles installed Core, and mutants compile separate scratch copies only. The exporter executes original canvas drawing offline in a headless `about:blank` browser; it never starts the game. The portable checks are not GPU/Unity Editor/player/visual acceptance. For bounds and limits see [ship finish contract](../../parity/SHIP-FINISH-CONTRACT.md).
