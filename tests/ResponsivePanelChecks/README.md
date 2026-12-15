# Responsive native panel geometry (offline)

`dotnet run --project tests/ResponsivePanelChecks/ResponsivePanelChecks.csproj` compiles
all installed Core and the real pure `NativePanelLayout` on C#9. Cases cover
640×360 through 1920×1080, original large-viewport native rect coordinates,
content insets, scrolling after a tall server note, and no motion on a visible
controller selection. `python3 tests/ResponsivePanelChecks/tools/responsive-panel-mutants.py
<owned-scratch-dir>` compiles five wrong variants from **scratch copies** of the
helper. It never changes the shipped source. Layout bounds are not evidence of
Unity IMGUI pixels, focus, fonts, or human/controller acceptance.

`node tests/ResponsivePanelChecks/tools/responsive-panel-source.cjs` executes
current original `pilotNamed`, `askPilotName`, `toMenu` and reads the current
original CSS responsive menu height limits. Neither test substitutes browser
HTML rendering or exercises real Unity IMGUI keyboard focus/pixels.
