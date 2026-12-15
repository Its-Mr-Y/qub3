# Source achievement ribbon formula check

Run from the project root with the real .NET path:

```sh
C=/absolute/path/to/isolated/qub3
python3 output/unity-lead-20261212-69ba9a/run-limited.py /home/freehand/.local/tools/dotnet8/dotnet run --project "$C/native/tests/AchievementRibbonChecks/AchievementRibbonChecks.csproj" -- "$C/public/_partB.js" "$C/native/Unity/Assets/QUB3/Runtime/ShipAchievementPlume.cs" "$C/native/Unity/Assets/QUB3/Runtime/Resources/ShipFxAdditive.shader" "$C/native/Unity/Assets/QUB3/Runtime/ShipFxView.cs"
```

Checks independent original-expression positions/colors/opacities for both source shapes at three times and two power states, reflected exhaust axis, host gate and pooled resource-disposal wiring. Static source checks and the Unity reference-assembly compile are **not** runtime visual/player acceptance; no Editor/player is launched here.
