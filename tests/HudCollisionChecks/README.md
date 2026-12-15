# Original target / native card and supplemental-panel occlusion (offline)

From this checkout, use the pinned Node/.NET toolchain (`source /tmp/qub3-lead-env.sh; export C=$PWD`), and put all fixtures/scratch outside the checkout:

```sh
node tests/TargetHudChecks/tools/target-hud-source-oracle.cjs /tmp/qub3-target-original.json
python3 "$QUB3_RUN_LIMITED" "$DOTNET" run --project tests/HudCollisionChecks/HudCollisionChecks.csproj -p:UseSharedCompilation=false -p:MaxCpuCount=1 -- /tmp/qub3-target-original.json
python3 tests/HudCollisionChecks/tools/run-mutations.py /tmp/qub3-target-original.json /tmp/qub3-hud-mutants
node tests/ProjectedCuesChecks/tools/projected-cues-source-oracle.cjs /tmp/qub3-projected-original.json
python3 "$QUB3_RUN_LIMITED" "$DOTNET" run --project tests/ProjectedCuesChecks/ProjectedCuesChecks.csproj -p:UseSharedCompilation=false -p:MaxCpuCount=1 -- /tmp/qub3-projected-original.json
```

Set `QUB3_RUN_LIMITED` to the lead's `run-limited.py` for every compiler invocation, including the mutation script. Original browser `drawHUD`/`targetHUD` and CSS are read-only oracles; 1024 target and 1441 projected browser records execute the unchanged original. Installed Core and real `HudCollisionLayout`/`ProjectedHudCues` are compiled: source-semantic camera-relative marker coordinates, 640×360/1280×720/1920×1080 scales, card rows sized for wrapped through text and long names, reservations, mobile hide gate, panel overlaps, offscreen/invalid inputs. Seven baseline scratch **compiled wrong production layout variants** plus the new upward-slot-collision variant must fail; not substituted test implementations. Source-order assertions also guard DOM-over-canvas layering, but neither they nor .NET8 font-free bounds tests prove actual Unity GUI pixels. The native card obtains Chakra font heights during GUI Repaint; Unity C#9 compile is separate from visual/player acceptance. No Unity Editor/player/browser window or fixture server is started.

The followup slot test executes the actual `SafeGateSlot` helper against the
existing source `edgeArrow` coordinates. It preserves the arrow x308/y692 and
lifts only a gate label which the previous native cf42 correction would place
on a prior capital label. Test-local prior baselines are explicitly synthetic,
not server/received actors. For a narrow single new wrong-source control, pass
`overwrite-capital-label` as the script's optional third argument; all previous
seven controls were already recorded in the first-commit handoff.
