"""Source wiring check; not Unity renderer or Windows player acceptance."""
from pathlib import Path
base = Path(__file__).resolve().parents[2] / 'Unity/Assets/QUB3/Runtime'
world = (base / 'WorldView.cs').read_text()
view = (base / 'ShipFxView.cs').read_text()
assert 'shipFxFrameSeconds, visualQuality);' in world
assert 'bool cloaked, double dt, NativeVisualQuality quality)' in view
assert 'ShipFxRules.QualityChanged(ref slot.Quality, ref slot.QualitySet, quality)' in view
assert 'slot.Primed = false;\n                slot.Trail.SetActive(false);' in view
assert 'if (ShipFxRules.TrailVisible(quality)) slot.Trail.SetActive(emission);' in view
assert 'bool spriteOn = emission && throttle.HasValue;' in view
assert 'ShipFxRules.EngineQualityScale(quality)' in view
assert 'plume?.Draw(slot.Index, slot.TrailId' in view
assert "isLocal ? (double?)state.Throttle : info.Throttle" in world
assert 'ShipFxRules.RemoteReady(' in world
print('PASS ship effects current draw quality wiring and slot reset (source-only)')
