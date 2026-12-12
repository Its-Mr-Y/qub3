# Arena presentation source/Core comparison (offline only)

Read [the narrow contract](../../native/parity/ARENA-PRESENTATION-CONTRACT.md).
With Node24 and DOTNET 8 available and `OUT` set to **your own disposable output
folder**:

```sh
node tests/ArenaPresentationChecks/tools/arena-source-oracle.cjs "$OUT/arena-original.json"
"$DOTNET" run --project tests/ArenaPresentationChecks/ArenaPresentationChecks.csproj -- "$OUT/arena-original.json"
python3 tests/ArenaPresentationChecks/tools/run-mutations.py "$OUT/arena-original.json" "$OUT/mutations"
```

This does not launch the Editor or accept arena visuals/player input. The
original source hash pins are unchanged because this branch does not edit JS
source. The Unity runtime must separately compile with real Unity 6 references.
