# Station buy-order fill floor (source-only)

This test compiles the installed `Core/Station.cs` directly under .NET8. It checks pure last-received book-row quotes, request binding, exact `minProceeds` and existing sequence admission; it does not run Unity or claim a server-correlated book/transaction response.

```sh
python3 run-limited.py "$DOTNET" run --project native/tests/StationBuyFillMinimum/StationBuyFillMinimum.csproj -p:UseSharedCompilation=false -p:BuildInParallel=false
node --test native/tests/StationBuyFillMinimum/oracle.cjs
```

The Node test executes unchanged original `shared.js` cumulative tax and actual `trading.js.tradingPost` with in-memory synthetic pilots; it checks the original browser fill expression and the installed `StationUI` quote→request seam. To compile a copied mutation without modifying production source, pass `-p:StationSource=/absolute/path/to/copied/Station.cs` to the .NET project. `StationUnknownChecks` independently guards the current source's conservative manual-reconnect lane. No authentication, server, fixture, player, physical input, escrow persistence or buy-fill success receipt is demonstrated.
