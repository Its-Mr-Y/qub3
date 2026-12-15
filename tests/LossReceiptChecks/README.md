# Native Black Rim receipt — offline source and installed-Core checks

From the isolated checkout root, with `/tmp/qub3-lead-env.sh` loaded and `DOTNET` set:

```sh
node tests/LossReceiptChecks/loss-original-oracle.cjs "$O/original-oracle.json"
"$DOTNET" restore tests/LossReceiptChecks/LossReceiptChecks.csproj --source "$HOME/.nuget/packages"
QUB3_LOSS_ORACLE="$O/original-oracle.json" "$DOTNET" run --project tests/LossReceiptChecks/LossReceiptChecks.csproj --no-restore
QUB3_LOSS_OUTPUT="$O" python3 tests/LossReceiptChecks/mutations.py
node tests/CombatChecks/tools/pins.cjs
```

The source oracle **executes**, rather than reimplements, the unchanged original
`server.js` Black Rim loss writer, `_market.js` item name resolver and `_partB.js`
receipt renderer with original `shared.js` catalog; it records empty, actual
cargo/fitted/bait, numeric-index, unknown-name, rim-hidden and missing cases.
The C# test compiles **all actual installed Core** sources and the actual runtime
menu presenter, using the existing offline original-Session/actual-Game fixture.
It checks left-profile → Hub match → note and repeated notes, persisted same-pilot
welcome, malformed/negative/decimal/out-of-safe-integer receipts, defensive copy,
expired generation, reconnect, other pilot, and strict display gates. Eight
separately compiled scratch wrong-source variants must fail relevant positive
assertions. The separate genuine Unity C#9 reference compile checks all current
Core/Runtime sources against Unity 6000.0.62f1/netstandard2.1; it is **not** a
Unity Editor import, a player, or visual/dropped-cargo acceptance.
