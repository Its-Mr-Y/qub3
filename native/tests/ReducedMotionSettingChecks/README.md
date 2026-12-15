# Reduced-camera-motion setting — bounded source checks

Execute `python3 native/tests/ReducedMotionSettingChecks/check-wiring.py`, then run
`dotnet run --project native/tests/ReducedMotionSettingChecks/ReducedMotionSettingChecks.csproj
--configuration Release --no-launch-profile` via the shared `run-limited.py` compiler cap.
The C# check executes actual settings, graphics-preset and accepted-damage model
source. The static check traces the existing WorldView.ReducedMotion hook and
menu-driven same-frame shake retirement; it is not a Unity camera/player test.
Normal Video controls, persistence and screen/UI behavior still require an
owner-authorized real player check. No browser reduced-motion setting is claimed.
