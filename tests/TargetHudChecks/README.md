# Source-executed target HUD checks

From repository root with Node24/.NET8 available:

```sh
node tests/TargetHudChecks/tools/target-hud-source-oracle.cjs /tmp/target-ui-browser.json
$DOTNET run --project tests/TargetHudChecks/TargetHudChecks.csproj -- /tmp/target-ui-browser.json
python3 tests/TargetHudChecks/tools/run-mutations.py /tmp/target-ui-browser.json /tmp/target-ui-hud-mutants
```

Only the current original `shared.js` and `public/_partB.js` are executed in Node's VM against stubbed, passive canvas/Three/DOM input. Both files are pinned and never copied into a test replacement. The C#9 runner compiles **all installed Core**, compares 1,024 original weapon/shield/hull+projection examples and six original life/hide/geometry negatives. It also feeds actual `Game` admitted match, world and snapshots with typed fractional maxima and malformed/stale/spawn/refit/generation negatives. Mutation controls must reject independent wrong rules. This is not Unity GUI/Editor/player or actual server hit/lock acceptance. See `native/parity/TARGET-UI-CONTRACT.md`.
