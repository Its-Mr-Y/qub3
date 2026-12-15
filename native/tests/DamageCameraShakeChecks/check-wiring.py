"""Source-only host checks; cannot establish physical camera movement on Windows."""
from pathlib import Path
s=(Path(__file__).resolve().parents[2]/'Unity/Assets/QUB3/Runtime/WorldView.cs').read_text()
assert s.index('RecordCompletedOwnSkillVisual(game,visualPosition)') < s.index('ApplyDamageShake(game, now);')
for literal in ('game.Death.WasDamaged(now)', 'game.WorldPresentationCurrent && game.LocalAlive',
                'damageShakeHost.StationInputBlocked', 'Freecam == null || !Freecam.Active',
                'game.Death.Spawn == game.Predictor.Spawn',
                'game.Death.Epoch == game.WorldEpoch', 'FlightCamera.transform.position += lastDamageOffset',
                'FlightCamera.transform.position -= lastDamageOffset', 'RetireDamageShake();'):
    assert literal in s, literal
assert s.count('damageShake.Frame(') == 1
print('damage shake source camera wiring checks: pass (source-only)')
