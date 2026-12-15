# Bounded fixed-scale source checks

With this checkout, run:

```bash
python3 native/tests/FixedRenderScaleChecks/check-wiring.py
python3 '/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/unity-lead-20261212-69ba9a/run-limited.py' \
  '/mnt/c/Users/defyd/Documents/Codex/2026-12-11/freehand-chat/work/native-toolchain/dotnet/dotnet' \
  run --project native/tests/FixedRenderScaleChecks/FixedRenderScaleChecks.csproj --configuration Release --no-launch-profile
```

The C# check executes the actual settings/preset/sizing/camera-lifecycle code with tiny offline Unity substitutes. It covers persisted 50–150% settings, 70/90/100 presets, cap/missing/NaN, allocations/resize, borrowed camera pre-render/after-present restoration, pause/resume, MSAA refusal, foreign target and camera replacement. It cannot demonstrate Unity callback ordering, actual bloom pixels, screenshot, HUD or Windows player parity. Those require a separately authorized real player test by the build owner. The existing `native/tests/GraphicsPresetChecks/check-wiring.py` has a stale assertion claiming scale is unsupported; its path is outside this lane and needs a follow-on update on staging. Never keep that false assertion just to obtain a green check.
