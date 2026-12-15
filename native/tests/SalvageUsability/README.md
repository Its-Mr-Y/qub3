# Native salvage modal usability

Run through the shared limiter: `dotnet run --project native/tests/SalvageUsability/SalvageUsability.csproj -p:UseSharedCompilation=false -- <checkout>`. Covers native 5×5/6×6 keyboard/controller selection wrap and accepted-puzzle replacement, clamped state, 70 responsive panel layouts and tiny-window guard, plus read-only source checks for actual view wiring and once-only Game submission. Does not award loot, drive the Unity IMGUI frame, launch an Editor/player or prove pixels.
