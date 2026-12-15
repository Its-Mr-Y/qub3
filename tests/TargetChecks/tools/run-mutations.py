#!/usr/bin/env python3
"""Only scratch copies of installed Core, never installed Game or immutable oracles."""
from pathlib import Path
import subprocess,sys,os,hashlib,shutil,json
root=Path(__file__).resolve().parents[3]
core=root/'native/Unity/Assets/QUB3/Core'
out=Path(sys.argv[1]).resolve() if len(sys.argv)>1 else Path('/tmp/qub3-target-mutations')
project=root/'tests/TargetChecks/TargetChecks.csproj'
node=root/'tests/TargetChecks/tools/target-original-oracle.cjs'
dotnet=os.environ.get('DOTNET','dotnet')
mutants=[
 ('no-target-field','Game.cs','TargetForWire?.Invoke() ?? CombatAim.NoSelectedTarget','CombatAim.NoSelectedTarget','scoped target field'),
 ('no-wire-lead','ProposedTargetAdapter.cs','command.FireAimPrimary=aim.Primary; command.FireAimSecondary=aim.Secondary;','command.FireAimPrimary=CombatAim.Nose(state.Rotation); command.FireAimSecondary=CombatAim.Nose(state.Rotation);','actual wire primary target lead'),
 ('no-steering-assist','ProposedTargetAdapter.cs','command.Yaw=aim.Yaw; command.Pitch=aim.Pitch;','command.Yaw=0; command.Pitch=0;','actual wire includes source assisted steering'),
 ('early-lock-threshold','TargetPolicy.cs','LockSeconds = .9','LockSeconds = .8','frame0 progress'),
 ('same-pump-off-ignored','Game.cs','AdvisoryRemoteEngineOff?.Invoke(ship);','{}','engine off invalidates same-Pump lock before a new pick'),
 ('flight-cap-as-lock-clock','ProposedTargetAdapter.cs','Math.Min(.05,rawUnscaledSeconds)','Math.Min(.1,rawUnscaledSeconds)','source lock clock 0.08'),
]
positive={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in core.glob('*.cs')}
results=[]
for name,file,needle,replacement,expected in mutants:
    dest=out/name;dest.mkdir(parents=True,exist_ok=True)
    for p in core.glob('*.cs'):shutil.copyfile(p,dest/p.name)
    src=(dest/file).read_text()
    if src.count(needle)!=1:raise RuntimeError(name+' mutation preimage count '+str(src.count(needle)))
    (dest/file).write_text(src.replace(needle,replacement,1))
    trace=dest/'mutant-trace.json'
    command=[dotnet,'run','--project',str(project),'-p:Qub3Core='+str(dest),'--',str(trace)]
    run=subprocess.run(command,cwd=root,capture_output=True,text=True,timeout=85)
    output=(run.stdout+run.stderr)
    oracle=None
    if name=='early-lock-threshold' and run.returncode==0:
        oracle=subprocess.run(['node',str(node),str(trace)],cwd=root,capture_output=True,text=True,timeout=20)
        output+=oracle.stdout+oracle.stderr
    passed=expected in output and (run.returncode!=0 or (oracle is not None and oracle.returncode!=0))
    (dest/'result.log').write_text(output)
    results.append({'name':name,'expectedFailure':expected,'rejected':passed,'coreExit':run.returncode,'oracleExit':oracle.returncode if oracle else None})
    print(('PASS' if passed else 'FAIL')+' rejected '+name+' via '+expected)
(out/'results.json').write_text(json.dumps({'sourceHashes':positive,'controls':results},indent=2)+'\n')
if not all(r['rejected'] for r in results):sys.exit(1)
