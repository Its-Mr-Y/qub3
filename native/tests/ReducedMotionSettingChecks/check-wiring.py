"""Existing-host source hook check. Static proof, not a Unity player run."""
from pathlib import Path
root = Path(__file__).resolve().parents[2] / 'Unity/Assets/QUB3/Runtime'
settings = (root / 'NativeSettings.cs').read_text()
panel = (root / 'NativeSettingsPanel.cs').read_text()
smoke = (root / 'NativeSettingsSmoke.cs').read_text()
world = (root / 'WorldView.cs').read_text()
app = (root / 'NativeApp.cs').read_text()
for literal in ('ReadBool(store, VisualPrefix + "reducedCameraMotion", false)',
                'store.Write(VisualPrefix + "reducedCameraMotion"', 'ReducedCameraMotion = defaults.ReducedCameraMotion;',
                'case 82:', 'ReducedCameraMotion = direction > 0;'):
    assert literal in settings, literal
for literal in ('view.ReducedMotion = Model.ReducedCameraMotion;', 'Model.ReducedCameraMotion = fresh.ReducedCameraMotion;',
                'if (selected == 82)', 'selected == 82 ? 5', 'visualPosition == 5 ? 82',
                'Reduced damage camera motion: '):
    assert literal in panel, literal
assert 'NativeSettings.VisualPrefix + "reducedCameraMotion"' in smoke
assert 'damageShake.Frame(scope, true, true' not in world # host uses admitted facts, never a fixture
assert 'own.HudHp.Value, own.HudShield.Value, Time.unscaledDeltaTime, Cockpit, ReducedMotion)' in world
assert 'damageShakeHost.StationInputBlocked' in world and 'RetireDamageShake();' in world
assert '|| menu' in app and '|| SettingsOpen' in app and 'settings.Navigate(k, pad)' in app
print('reduced motion settings to existing WorldView damage model: PASS (static only)')
