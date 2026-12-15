"""Source-only checks; not a Unity runtime or Windows graphics acceptance test."""
from pathlib import Path
base = Path(__file__).resolve().parents[2] / 'Unity/Assets/QUB3/Runtime'
panel = (base/'NativeSettingsPanel.cs').read_text()
smoke = (base/'NativeSettingsSmoke.cs').read_text()
for literal in ('NativeGraphicsPresets.Apply(Model,', 'Changed(frameChanged: true)',
                'Application.targetFrameRate = Model.FrameCap', 'view.VisualQuality = Model.VisualQuality',
                'QualitySettings.antiAliasing = Model.VisualAntiAliasing',
                'view.FlightCamera.allowMSAA = Model.VisualAntiAliasing',
                'renderScale.SetRequested(Model.RenderScale)'):
    assert literal in panel, literal
for key in ('"msaa"', '"graphicsPreset"'):
    assert key in smoke, key
print('graphics preset source wiring checks: pass (source-only)')
