# Native HUD layout budget checks

```sh
dotnet run --project tests/HudLayoutChecks/HudLayoutChecks.csproj
```

Compiles actual installed `HudLayoutIntent`, actual `SectorNavigation` (its genuine
non-Unity branch), and all actual Core. No mock navigation/old replacement sources.
24,750 cases compare against transplanted original native Draw-admission math
from accepted6fb955f: heading/gate/arrival bounds and adjacent float boundaries,
including the rejected base35 counterexamples (fourth gate at210/arrival at57).
Eleven viewport scales check cargo/notice geometry; this is logical math, **not
actual Unity GUI, browser CSS/fonts, or pixel-aligned screenshot acceptance**.

The narrow repair retains existing native visibility/text/style/input policies.
Remaining source CSS/notice/death/arrival/Haven/Hub/cockpit policy differences and
small-screen/wrapping/other label overlaps are not solved by these checks.
