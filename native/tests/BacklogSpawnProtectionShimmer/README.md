# Accepted spawn-protection shimmer — leaf-only source checks

This module does **not** grant spawn immunity or modify targeting, health, shield, Node rules, protocol or player state. Browser `public/_partB.js` seeds `protLeft/protSpan` from accepted full `info.prot` or `e.sp[10]`, displays an additive `0x5ff7ff` radial sprite, and uses independent authority flag4 (own `srvProt`, remote `prot`) to gate the visual. Original event `e.sp[10]` falls back to 2.5 seconds *only when omitted*, never when an explicit null, nonfinite value or wrong spawn is received. Source `G.t` and `dt` advance the visual; no wallclock reconnect aging.

Run from this exact isolated checkout with its installed .NET8 SDK and Node:

```sh
python3 '/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/unity-lead-20261212-69ba9a/run-limited.py' \
  "$DOTNET_ROOT/dotnet" run --project native/tests/BacklogSpawnProtectionShimmer/BacklogSpawnProtectionShimmer.csproj \
  -c Release -p:UseSharedCompilation=false -p:MaxCpuCount=1
node native/tests/BacklogSpawnProtectionShimmer/original-oracle.cjs
```

Core test executes the installed `SpawnProtectionPresentation.cs`, not a rewritten model: remote full info, own snapshot missing duration, own vs remote flag semantics, exact independent fade/radius, accepted spawn/default/explicit zero, duplicate and stale identities, concealment, cockpit/menu/death/removal/reconnect, nonfinite/malformed event and frame refusal. JS test executes the original browser `_partB.js` source expressions via `vm` with synthetic actors, including one expected initial fixture failure from a reused lexical `const` and missing `cockpitOn` dependency, both fixed in final test. No server/browser/player runs. `NativeSpawnProtection.cs` uses existing `ShipFxAdditive` radial material (`_Radial=1`, Blend One One), pre-multiplies `#5ff7ff` by pure fade, bounds64 visual-only slots and destroys its own mesh/material/objects; it never touches `ShipShieldView` impact effects.

`Game.cs` and `WorldView.cs` remain untouched by this leaf. An **unapplied** host-capture patch is in the corresponding board activation output. The host must capture initial add info even before `Playing`, wait for the authoritative own ACK before publishing a tentative own `sp`, bind remote event/snapshot to current actor instance/gen/world/MID/spawn, clear on new world/connection/removal/death, advance once per browser-bounded frame, and draw only current admitted visible ship sprites. Legacy `e` has no MID on the wire; existing current actor/session/world admission is the strongest available guard. No host patch, Unity native player, Windows package, GPU appearance, input/hardware, network or full parity acceptance follows from this leaf.
