# Source-executed projected cues, offline only

From the isolated checkout (Node24/.NET8 via `/tmp/qub3-lead-env.sh`), using
only **own disposable** output paths:

```sh
node tests/ProjectedCuesChecks/tools/projected-cues-source-oracle.cjs /tmp/projected-browser.json
$DOTNET run --project tests/ProjectedCuesChecks/ProjectedCuesChecks.csproj -- /tmp/projected-browser.json
python3 tests/ProjectedCuesChecks/tools/projected-cues-mutations.py /tmp/projected-browser.json /tmp/projected-mutations
```

Oracle pins current original `public/_partB.js` and `shared.js` and invokes
actual `drawHUD`/`bracket`/`edgeArrow`/`navOn`/`labelSlot` against passive
Three/canvas mocks; no shipping Game code is copied into tests. Compares
1441 source gate/actor records (360 source-projected gates, 323 visible
nonselected enemy/ally brackets, 208 enemy edge arrows, zero allied edge
arrows and a nearby engine-off friendly human name) and three strict browser
visibility negatives, including original sector danger names/metres and arrow
coordinates. Compiles installed all-Core `Game` with real scoped match/world/
remote snapshots for latest typed flags, real engine-off enemy versus friendly,
malformed flags/V, cloak/death, stale generation/reset and malformed world-gate
batch refusal. Five independent wrong-rule scratch copies must fail runtime
assertions, not merely compilation. Net8 is test-runner-only; all native
Core+Runtime must independently compile under C#9/netstandard2.1 with genuine
read-only Unity DLLs. No browser screenshot or Unity/player evidence here.
