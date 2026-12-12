#!/usr/bin/env python3
"""Compile controlled scratch wrong variants of installed sources; expect runtime refusal."""
from pathlib import Path
import os, subprocess, tempfile, html, sys
root = Path(__file__).resolve().parents[2]
out = Path(os.environ['QUB3_NOTICE_OUTPUT'])
source = root/'native/Unity/Assets/QUB3'
variants = [
 ('wrong-absolute-deadline', 'Core/SourceNoticeState.cs', 'sourcePerformanceNowMilliseconds + 2500', 'sourcePerformanceNowMilliseconds + 250', 'original deadline'),
 ('strict-boundary', 'Core/SourceNoticeState.cs', 'sourcePerformanceNowMilliseconds >= noteUntilMilliseconds', 'sourcePerformanceNowMilliseconds > noteUntilMilliseconds', 'original big boundary'),
 ('ignored-identical-publications', 'Core/Game.cs', 'NoticeAccepted?.Invoke(Note, hasLoss,', 'if (Note != "cargo hold full") NoticeAccepted?.Invoke(Note, hasLoss,', 'accepted big warning'),
 ('wrong-arrival-delay', 'Runtime/NativeSourceNoticeBridge.cs', 'frameSeconds * 1000 + plan.Callback!.DelayMilliseconds', 'frameSeconds * 1000 + 70', 'arrival not early'),
 ('death-timer-not-refreshed', 'Core/SourceNoticeState.cs', 'if (effect.RefreshDeathTimer) centerSeconds = SourceDeathCenterEffect.DeathSeconds;', 'if (effect.RefreshDeathTimer && effect.RewriteCenter) centerSeconds = SourceDeathCenterEffect.DeathSeconds;', 'original HUDdt death-repeat'),
]
for name, relative, old, new, expected in variants:
 with tempfile.TemporaryDirectory(prefix='qub3-notice-control-') as d:
  d=Path(d); src=source/relative; data=src.read_text();assert data.count(old)==1, (name, data.count(old))
  mutant=d/src.name;mutant.write_text(data.replace(old,new,1))
  cs=[*source.joinpath('Core').glob('*.cs'),source/'Runtime/NativeSourceNoticeBridge.cs',source/'Runtime/SectorNavigation.cs']
  cs=[mutant if p==src else p for p in cs]
  items='\n'.join('  <Compile Include="'+html.escape(str(p))+'" />' for p in [root/'tests/NoticeChecks/Program.cs',root/'tests/NoticeChecks/ViewStub.cs',root/'tests/OwnSpawnChecks/Fixture.cs',*cs])
  (d/'Wrong.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup>\n'+items+'\n<PackageReference Include="Newtonsoft.Json" Version="13.0.3" /></ItemGroup></Project>')
  log=out/(name+'.log')
  with log.open('w') as f:
   restore=subprocess.run([os.environ['DOTNET'],'restore',str(d/'Wrong.csproj'),'--source',str(Path.home()/'.nuget/packages')],stdout=f,stderr=subprocess.STDOUT)
   if restore.returncode:raise RuntimeError('restore failure '+name)
   env=os.environ.copy();env['QUB3_NOTICE_ORACLE']=str(out/'original-oracle.json')
   run=subprocess.run([os.environ['DOTNET'],'run','--project',str(d/'Wrong.csproj'),'--no-restore'],env=env,stdout=f,stderr=subprocess.STDOUT)
  text=log.read_text()
  if run.returncode == 0 or expected not in text: raise RuntimeError('semantic control did not refuse '+name+'; '+str(log))
  print('REFUSED',name,'expected',expected)
print('PASS',len(variants),'compiled semantic wrong variants')
