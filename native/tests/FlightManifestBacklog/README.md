# Flight-deck manifest and docking receipt — source-only checks

This leaf compiles against the approved `9f870f7` source and stays unwired until the integration owner reviews `output/unity-task-board-20261212/activations/uport-flight-manifest/host-wiring.patch` (unapplied). No new service transport, in-flight plotting exception, local cargo grants, XP calculation, or automatic identify retries. Node and the existing Station remain authoritative.

From the isolated worktree with an installed offline .NET8 SDK, run the capped test:

```sh
python3 /mnt/c/Users/defyd/OneDrive/Desktop/PROJECT\ QUB3/output/unity-lead-20261212-69ba9a/run-limited.py \
  "$DOTNET_ROOT/dotnet" run --project native/tests/FlightManifestBacklog/FlightManifestBacklog.csproj \
  -c Release -p:UseSharedCompilation=false -p:MaxCpuCount=1 -- \
  native/Unity/Assets/Resources/service-catalog.json
node native/tests/FlightManifestBacklog/original-oracle.cjs
```

`Program.cs` compiles the actual `Core/FlightManifestPresentation.cs` and uses the actual source-derived `service-catalog.json`. Synthetic active ship and accepted profile/receipt cover fitted/base guns, tool/util/mod/bait, catalog cargo order, known empty and unknown, dead/non-sector, original dock receipt + canister, stale/duplicate click, sign-out/new generation, and no second request. `original-oracle.cjs` executes original `public/_partB.js` renderManifest and renderDockReceipt/click functions against synthetic DOM and actual `shared.js` catalog. The original uses `mineralCase` (not `mineralCase1`) as an unidentified canister; tested accordingly.

Missing acceptance: host wiring has not been applied/compiled, no Unity Editor/player, actual menu/input/storage navigation, server socket, fresh docking/undocking or Windows package. Read-only source checks and genuine C#9 Unity-reference compile do not fill those gates. Original wreck-lead plot is visible in flight, but this leaf explicitly disables its request: base `Game.Service` and `Station.TryRequest` require docking, while server has a narrow live-sector exception. Only the integration owner can authorize a separate transport change.
