#!/usr/bin/env python3
"""Compile the ACTUAL Runtime WorldReady/Hub/Tut methods, then targeted broken variants."""
from pathlib import Path
import subprocess,tempfile,sys
root=Path(__file__).resolve().parents[2]
source=root/'Unity/Assets/QUB3/Runtime/NativeTutorialSmoke.cs'
method_prefix='        bool WorldReady(Game g) =>'
def methods(contents):
 start=contents.index(method_prefix)
 worldready=contents[start:contents.index(';',start)+1]
 hub=contents.index('        bool Hub(Game g)',start)
 tut=contents.index('        bool Tut(Game g)',hub)
 block=worldready+'\n'+contents[hub:contents.index(';',tut)+1]
 if 'bool Hub(Game g)' not in block or 'bool Tut(Game g)' not in block:raise Exception('source method boundaries changed')
 return block
current=methods(source.read_text())
parent=subprocess.check_output(['git','-C',str(root),'show','defc874c8ca15c21fe25796ca6a87d57c7d91145:native/Unity/Assets/QUB3/Runtime/NativeTutorialSmoke.cs'],text=True)
original=methods(parent)
if current==original:raise Exception('candidate still uses parent WorldReady')
variants={'PARENT-defc-observer-refusal':original,'CANDIDATE':current,
 'WRONG-nonstrict-world-admitted':current.replace('&& g.World.StrictSector &&','&& true &&'),
 'WRONG-body-count-not-checked':current.replace('&& g.World.DeclaredBodyCount == g.World.Bodies.Count','&& true'),
 'WRONG-own-scope-not-checked':current.replace('&& Own(g);','&& true;')}
for name,code in variants.items():
 if name.startswith('WRONG') and code==current:raise Exception('wrong variant not applied: '+name)
 with tempfile.TemporaryDirectory(prefix='qub3-actual-runtime-ready-') as d:
  out=Path(d)
  program=(Path(__file__).parent/'RuntimeWorldReadyChecks.cs').read_text().replace('__WORLDREADY_FROM_ACTUAL_SOURCE__',code)
  (out/'Program.cs').write_text(program)
  (out/'Guard.cs').write_text((root/'Unity/Assets/QUB3/Core/NativeTutorialSmokeGuard.cs').read_text())
  (out/'Checks.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><DefineConstants>DEVELOPMENT_BUILD</DefineConstants><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup></Project>')
  cmd=['python3','/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/unity-lead-20261212-69ba9a/run-limited.py','/home/freehand/.local/tools/dotnet8/dotnet','run','--project',str(out/'Checks.csproj'),'--configuration','Release','--',sys.argv[1]]
  result=subprocess.run(cmd,text=True,capture_output=True)
  log=result.stdout+'\n'+result.stderr
  lines=[x for x in log.splitlines() if 'FAIL ' in x or 'compiled actual Runtime predicate' in x or 'error CS' in x]
  print(name,'exit='+str(result.returncode), '\n'.join(lines))
  if (result.returncode==0)!=(name=='CANDIDATE'):
   raise SystemExit('unexpected actual-runtime predicate result '+name+'\n'+log[-3000:])
print('PASS real Runtime gate: original parent and all three deliberate wrong variants refused')
