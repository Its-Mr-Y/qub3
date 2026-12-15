#!/usr/bin/env python3
"""Independently compile scratch wrong Core variants; never alter shipping sources."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys

root=Path(__file__).resolve().parents[3]
core=root/'native/Unity/Assets/QUB3/Core'
trace=Path(sys.argv[1]).resolve() if len(sys.argv)>1 else None
out=Path(sys.argv[2]).resolve() if len(sys.argv)>2 else None
if trace is None or not trace.is_file() or out is None:
    raise SystemExit('usage: run-mutations.py <own original oracle JSON> <own scratch output>')
project=root/'tests/ArenaTurretChecks/ArenaTurretChecks.csproj'
variants=[
 ('wrong-turret-lifetime','ArenaTurretPresentation.cs','Lifetime = 20, RepairRadius = 90','Lifetime = 19, RepairRadius = 90','original turret lifetime'),
 ('wrong-projected-size','ArenaTurretPresentation.cs','Math.Min(22, 2100 / distance)','Math.Min(12, 2100 / distance)','original projected square size'),
 ('wrong-owner-spawn','ArenaTurretPresentation.cs','ship.ScopeSpawn == u.OwnerSpawn && ship.ScopeGeneration','ship.ScopeSpawn >= 0 && ship.ScopeGeneration','respawn invalidates previous owner spawn'),
 ('wrong-start-phase','CompetitiveMatchState.cs','Phase = SourcePhase.Active; OverOutcome = null;','Phase = SourcePhase.Unknown; OverOutcome = null;','original startMatch clears G.tur and writes G.over exactly null'),
 ('wrong-over-outcome','CompetitiveMatchState.cs','Phase = SourcePhase.Over; OverOutcome = value;','Phase = SourcePhase.Over; OverOutcome = .5;','only accepted server over writes G.over'),
 ('wrong-turret-hp-range','ArenaTurretPresentation.cs','Finite(row[5], 0, 1)','Finite(row[5], 0, 2)','malformed turret snapshot must be atomic'),
 ('wrong-snapshot-source-clock','CompetitiveMatchState.cs','sourceTime < TurretSourceMilliseconds','sourceTime > TurretSourceMilliseconds','stale source ts never overwrites later snapshot facts'),
 ('wrong-absent-turret','ArenaTurretPresentation.cs','if (token == null) return Array.Empty<Turret>();','if (token == null) return null;','source snapshot omission clears previous turret rows'),
 ('wrong-missing-game-over-hook','Game.cs','Matches.Event(e, Generation, WorldEpoch, MatchMid, Ships);','if ((string)e[0] != "over") Matches.Event(e, Generation, WorldEpoch, MatchMid, Ships);','real accepted e:over replaces death center'),
 ('wrong-bridge-death-after-over','Runtime/NativeSourceNoticeBridge.cs','&& effect.Value.RefreshDeathTimer;','&& true;','real accepted e:over replaces death center'),
 ('wrong-bridge-over-team','Runtime/NativeSourceNoticeBridge.cs','own == 1 ? "Victory"','own == 1 ? "Defeat"','real accepted e:over replaces death center'),
]
original={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in core.glob('*.cs')}
out.mkdir(parents=True,exist_ok=True)
for name,file,needle,wrong,expected in variants:
    scratch=out/name;scratch.mkdir(exist_ok=True)
    for p in core.glob('*.cs'):shutil.copyfile(p,scratch/p.name)
    runtime=file.startswith('Runtime/')
    if runtime:
        changed=scratch/'NativeSourceNoticeBridge.cs'
        shutil.copyfile(root/'native/Unity/Assets/QUB3/Runtime/NativeSourceNoticeBridge.cs',changed)
    else: changed=scratch/file
    body=changed.read_text()
    assert body.count(needle)==1,(name,needle,body.count(needle))
    changed.write_text(body.replace(needle,wrong,1))
    env=os.environ.copy()
    command=[env.get('DOTNET','dotnet'),'run','--project',str(project),
        '-p:TurretSource='+str(scratch)]
    if runtime:command.append('-p:TurretBridge='+str(changed))
    command.extend(['--',str(trace)])
    result=subprocess.run(command,cwd=root,stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,text=True,env=env,timeout=100)
    (scratch/'receipt.txt').write_text(result.stdout)
    assert result.returncode!=0,(name,'wrong variant passed',result.stdout)
    assert expected in result.stdout,(name,'failure was not the intended semantic negative',result.stdout)
    print('PASS independent compiled negative',name,expected)
assert original=={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in core.glob('*.cs')},'shipping Core changed'
print('PASS',len(variants),'scratch wrong variants rejected; installed Core unchanged')
