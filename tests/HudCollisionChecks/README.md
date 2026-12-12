# Source target-card / supplemental navigation collision checks

Run installed browser `targetHUD` and `drawHUD` unchanged, then compile the installed
Core and actual pure layout helper:

```sh
node tests/TargetHudChecks/tools/target-hud-source-oracle.cjs /tmp/qub3-wave5-original-target.json
"$DOTNET" run --project tests/HudCollisionChecks/HudCollisionChecks.csproj -- /tmp/qub3-wave5-original-target.json
python3 tests/HudCollisionChecks/tools/run-mutations.py /tmp/qub3-wave5-original-target.json /tmp/qub3-wave5-collision-mutants
```

Pure bounds cover no target, all four native source card row combinations, viewport
scales, center/reticle, 1280×720 lead-selected-target collision, 640×360, and
malformed/nonfinite input. Mutations compile scratch **only**, never the installed
runtime. The reference PNG is the lead's prior build2 artifact; these source
checks do **not** replace real Unity rendering, actual screenshot comparison or
visual acceptance. The native-only gate panel yields entirely when the minimum
existing 360px/13pt panel cannot avoid ship/reticle. Original 3D world-gate
geometry is not hidden. Browser has projected gate markers not yet fully ported.
