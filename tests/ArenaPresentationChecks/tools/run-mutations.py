#!/usr/bin/env python3
"""Semantic controls: compile scratch wrong variants, never edit installed source."""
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
    raise SystemExit('usage: run-mutations.py <owned trace.json> <owned scratch dir>')
project=root/'tests/ArenaPresentationChecks/ArenaPresentationChecks.csproj'
variants=[
 ('wrong-rock-palette','ArenaPresentation.cs','{ .36, .33, .31 },','{ .46, .43, .40 },','source buildRocks red'),
 ('wrong-contested-color','ArenaPresentation.cs','b.State == 1 ? Capture : Owner(b.Owner, team)','b.State == 2 ? Capture : Owner(b.Owner, team)','source bcLook/team/contested'),
 ('wrong-progress-side','ArenaPresentation.cs','(b.Progress > 0) == (team == 0)','(b.Progress > 0) == (team == 1)','original HUD progress side'),
 ('wrong-radar-range','ArenaPresentation.cs','qi.Rotate(point - origin) / 800','qi.Rotate(point - origin) / 700','actual original radar x'),
 ('wrong-unknown-beacon','CompetitiveMatchState.cs','if (token == null) return null; // Absent is unknown, never neutral.','if (token == null) return new List<Beacon>().AsReadOnly(); // wrong inferred neutral','missing objective withheld'),
 ('wrong-scope-mid','CompetitiveMatchState.cs','&& Mid == mid;',';', 'strict generation/world/MID'),
 ('wrong-arena-sun','ArenaPresentation.cs','ArenaSun = "#ffe4c4"','ArenaSun = "#d5edff"','source sectorLook(null) distinct arena fog'),
 ('wrong-carry-threshold','ArenaPresentation.cs','acceptedCredits.Value >= 150','acceptedCredits.Value >= 100','source carry threshold and target-only low value'),

]
orig={p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in core.glob('*.cs')}
out.mkdir(parents=True,exist_ok=True)
for name,file,needle,wrong,expected in variants:
    scratch=out/name;scratch.mkdir(exist_ok=True)
    for p in core.glob('*.cs'):shutil.copyfile(p,scratch/p.name)
    changed=scratch/file
    data=changed.read_text()
    assert data.count(needle)==1,(name,needle,data.count(needle))
    changed.write_text(data.replace(needle,wrong,1))
    env=os.environ.copy()
    command=[env.get('DOTNET','dotnet'),'run','--project',str(project),'-p:ArenaSource='+str(scratch),'--',str(trace)]
    result=subprocess.run(command,cwd=root,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,env=env,timeout=100)
    (scratch/'receipt.txt').write_text(result.stdout)
    assert result.returncode!=0,(name,'wrong variant passed',result.stdout)
    assert expected in result.stdout,(name,'wrong variant failed for another reason',result.stdout[-1400:])
    print('PASS scratch semantic negative',name, '=>',expected)
for p in core.glob('*.cs'):
    assert hashlib.sha256(p.read_bytes()).hexdigest()==orig[p.name],p
print('PASS',len(variants),'compiled wrong variants rejected; installed Core SHA unchanged')
