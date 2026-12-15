"""Static host wiring only; not proof that Unity composited GPU pixels."""
from pathlib import Path
r = Path(__file__).resolve().parents[2] / 'Unity/Assets/QUB3/Runtime'
panel = (r/'NativeSettingsPanel.cs').read_text()
source = (r/'NativeFlightRenderScale.cs').read_text()
smoke = (r/'NativeSettingsSmoke.cs').read_text()
for literal in ('renderScale = world.gameObject.AddComponent<NativeFlightRenderScale>()',
                'renderScale.Bind(world)', 'renderScale.SetRequested(Model.RenderScale)',
                'Model.Adjust(81, direction)', 'MeasureSelection(81)',
                'Render scale: '):
    assert literal in panel, literal
for literal in ('camera.targetTexture = target;', 'if (source && source.targetTexture == target) source.targetTexture = null;',
                'Graphics.Blit(target, destination);', 'if (awaitingPresentation)',
                'app.MenuOpenForSocial || app.SettingsOpen', 'QualitySettings.antiAliasing > 1',
                'NativeFlightScaleCapture', 'NativeFlightScalePresenter'):
    assert literal in source, literal
assert 'NativeSettings.VisualPrefix + "renderScale"' in smoke
print('fixed render scale host wiring: PASS (static only)')
