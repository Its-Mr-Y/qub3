"""Output-only actual Core + verbatim shipping own-skill host/App composition; no Unity run."""
from pathlib import Path
import sys,json,hashlib,subprocess
root=Path(__file__).resolve().parents[3];out=Path(sys.argv[1]).resolve();assert not out.is_relative_to(root);out.mkdir(parents=True,exist_ok=True)
def block(path,start,end):
 s=(root/path).read_text();a=s.index(start)+len(start);b=s.index(end,a);return s[a:b]
base='native/Unity/Assets/QUB3/';parts={k:block(base+p,'// SOURCE41-OWN-SKILL-'+tag+'-BEGIN','// SOURCE41-OWN-SKILL-'+tag+'-END')for k,p,tag in [('fields','Runtime/WorldView.cs','STATE'),('host','Runtime/WorldView.cs','HOST'),('app','Runtime/NativeApp.cs','APP')]}
s=(root/(base+'Runtime/NativeApp.cs')).read_text();a=s.index('var skillCommandGame=game;');b=s.index('var state = game.Predictor.State;',a);command=s[a:b];assert command.index('view.PrepareOwnSkillFeedbackFrame(skillCommandGame);')<command.index('game.Step(cmd);')<command.index('finally { skillCommandGame.EndOwnSkillFeedbackFrame(); }');assert s.index('finally { skillCommandGame.EndOwnSkillFeedbackFrame(); }')<s.index('view.Draw(game, visual, remoteFrameSeconds);')
v=(root/(base+'Runtime/WorldView.cs')).read_text();assert 'RecordCompletedOwnSkillVisual(game,visualPosition);' in v
settings=(root/(base+'Runtime/NativeSettings.cs')).read_text();a=settings.index('    public enum NativeVisualQuality');b=settings.index('}',a)+1
(out/'Quality.cs').write_text('namespace Qub3.UnityClient {\n'+settings[a:b]+'\n}\n')
t=(Path(__file__).parent/'ports.cs').read_text()
for k,value in parts.items():assert t.count('// @'+k+'@')==1;t=t.replace('// @'+k+'@',value)
(out/'Composed.cs').write_text(t)
# Immutable pre-feature Flight/SkillState copies for state-mutation differential ONLY.
parent='c4940c692c42ccb3cd02797297bc98372a6b90be'
for name in ['Flight.cs','FlightSkillState.cs']:
 raw=subprocess.check_output(['git','-C',str(root),'show',parent+':'+base+'Core/'+name],text=True).replace('namespace Qub3.Native','namespace Baseline',1)
 if name=='Flight.cs':raw=raw[:raw.index('    public sealed class Predictor')]+ '}\n'
 (out/('Baseline'+name)).write_text('using Qub3.Native;\n'+raw)
refs='\n'.join(x for x in Path(sys.argv[2]).read_text().splitlines()if x.startswith('-r:'));assert refs
src=[*sorted((root/(base+'Core')).rglob('*.cs')),out/'BaselineFlight.cs',out/'BaselineFlightSkillState.cs',out/'Quality.cs',out/'Composed.cs'];(out/'test.rsp').write_text('-nostdlib+\n-target:exe\n-langversion:9.0\n-nologo\n-out:"'+str(out/'test.exe')+'"\n'+refs+'\n'+'\n'.join('"'+str(p)+'"'for p in src)+'\n');(out/'binding.json').write_text(json.dumps({k:hashlib.sha256(v.encode()).hexdigest()for k,v in parts.items()},indent=2)+'\n');print('Bound verbatim shipping ownSkill host/App +realCore +immutable pre-feature physics differential; Unity/audio ports synthetic.')
