#!/usr/bin/env python3
"""Focused read-only source guards; NOT shader compilation or player proof."""
from pathlib import Path
ROOT = Path(__file__).resolve().parents[3]
core = (ROOT / 'native/Unity/Assets/QUB3/Core/NativeFishingState.cs').read_text()
app = (ROOT / 'native/Unity/Assets/QUB3/Runtime/NativeApp.cs').read_text()
auth = (ROOT / 'native/Unity/Assets/QUB3/Runtime/NativeApp.Authentication.cs').read_text()
render = (ROOT / 'native/Unity/Assets/QUB3/Runtime/NativeFishingEventParticles.cs').read_text()
shader = (ROOT / 'native/Unity/Assets/QUB3/Runtime/Resources/FishingOpaqueTint.shader').read_text()
checks = [
    (core.index('if (!Phase.TryAccept(') < core.index('Present(PhaseAccepted'), 'post-validation phase callback'),
    (core.index('if (catchCounts.TryGetValue(') < core.index('Present(CatchAccepted'), 'new-count-only private callback'),
    (core.index('int strong = Id(e[2])') < core.index('Present(PublicAccepted'), 'validated splash strength'),
    (core.index('bool same = splashActor != null') < core.index('Present(PublicAccepted'), 'exact actor/owner witness'),
    (core.index('lines.TryGetValue(id, out var line)') < core.index('if (kind == "fc")'), 'prior hook before clear'),
    ('TryEffectNumber(e[3]' in core and 'FishingCatalog.FishById.ContainsKey((string)e[2])' in core,
        'finite validated fc coordinate and palette'),
    ('ReferenceEquals(game.Fishing, fishingPresentationOwner)' in app
        and 'ReferenceEquals(session, game.Session)' in app and 'game.FishingScopeCurrent()' in app,
        'same game/state/session plus actual accepted scope'),
    ('fishingReceiveSeconds = Time.realtimeSinceStartupAsDouble' in app,
        'callback receive clock, never Pump frame time'),
    ('combatSfx.Play(Qub3.Native.AudioPreview.CombatSound.Kill' in app
        and 'fishingNoticeAudio.PlaySound(key, scope, scope' in app, 'actual common sound routes'),
    ('DrawFishingParticles(Time.unscaledDeltaTime);' in app
        and 'catch (Exception)' in app[app.index('void DrawFishingParticles'):app.index('// Game.Pump invokes this only after Combat.Accept')],
        'GPU failure isolated from world renderer'),
    (app.index('game.Pump(remoteFrameSeconds)') < app.index('SyncFishingPresentation();', app.index('game.Pump(remoteFrameSeconds)'))
        < app.index('hapticOutput?.Frame(game, settings', app.index('game.Pump(remoteFrameSeconds)')),
        'scope loss retires voices immediately after Pump'),
    ('UnbindFishingPresentation();' in auth[auth.index('async void SignOut'):]
        and 'RetireFishingPresentation();' in app[app.index('void OnWorldLoading'):app.index('void SyncControlEpoch')],
        'retirement at logout, teardown and world loading'),
    ('Resources.Load<Shader>("FishingOpaqueTint")' in render and 'CombatAdditive' not in render,
        'own tint shader not additive'),
    ('ZWrite On' in shader and 'Blend Off' in shader and '"Queue"="Geometry"' in shader
        and '#pragma multi_compile_instancing' in shader and 'UNITY_ACCESS_INSTANCED_PROP(Props, _Tint)' in shader,
        'opaque depth-writing instanced tint contract'),
    ('p.Position.X - origin.X' in render and 'p.Position.Y - origin.Y' in render
        and 'p.Position.Z - origin.Z' in render, 'per-frame floating origin rebase'),
]
for passed, name in checks:
    if not passed:
        raise SystemExit('FAIL ' + name)
print('PASS', len(checks), 'focused host/shader/lifecycle guards; no GPU/player claim')
