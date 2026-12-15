"""Export exact owned production argument selector to a disposable test-only compilation input."""
from pathlib import Path
import sys
root = Path(__file__).resolve().parents[3]
out = Path(sys.argv[1]).resolve()
out.mkdir(parents=True, exist_ok=True)
source = (root/'native/Unity/Assets/QUB3/Runtime/NativeApp.cs').read_text()
source += (root/'native/Unity/Assets/QUB3/Runtime/NativeApp.Authentication.cs').read_text()
a = source.index('        // BEGIN NORMAL_LAUNCH_FEATURES')
b = source.index('        // END NORMAL_LAUNCH_FEATURES', a)
fragment = source[a:b]
for clause in ('var launch = ResolveLaunchFeatures(args);','nativeTutorialRequested = launch.Tutorial;',
               'nativeTargetingRequested = launch.Targeting;', 'requestedFeatureMinor = launch.Minor;',
               'session = new Session(endpoint, requestedFeatureMinor, requestedFeatureMinor == 12);',
               'ServerEndpoint.AutomationAllowed(args, proposed)', 'if (hostFailed || game.Fatal || !game.TutorialSupported) return;'):
    if clause not in source: raise ValueError('Production host not wired: ' + clause)
if source.index('ServerEndpoint.AutomationAllowed(args, proposed)') > source.index('var launch = ResolveLaunchFeatures(args);'):
    raise ValueError('Automated endpoint guard moved after feature selection')
for flag in ('nativeRaceRequested = launch.Race;', 'nativeSalvageRequested = launch.Salvage;',
             'nativeMatchesRequested = launch.Matches;', 'nativeSocialRequested = launch.Social;',
             'nativeMiningRequested = launch.Mining;', 'nativeFishingRequested = launch.Fishing;',
             'nativeSkillsRequested = launch.Skills;', 'nativeCombatRequested = launch.Combat;',
             'nativeSectorsRequested = launch.Sectors;'):
    if flag not in source: raise ValueError('Missing actual host feature binding: ' + flag)
(out/'Projection.cs').write_text('using System;\nnamespace Qub3.UnityClient { internal sealed class NativeApp {\n'+fragment+'\n}}\n')
print('Exported byte-exact NativeApp selection snippet into disposable test compilation input')
