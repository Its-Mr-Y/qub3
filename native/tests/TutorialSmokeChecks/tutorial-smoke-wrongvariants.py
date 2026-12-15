#!/usr/bin/env python3
"""Compile exact source and two broken guards; only exact source may pass."""
from pathlib import Path
import os,subprocess,tempfile
root=Path(__file__).resolve().parents[2]
guard=(root/'Unity/Assets/QUB3/Core/NativeTutorialSmokeGuard.cs').read_text()
checks=(Path(__file__).parent/'TutorialSmokeChecks.cs').read_text()
runner='/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/unity-lead-20261212-69ba9a/run-limited.py'
dotnet='/home/freehand/.local/tools/dotnet8/dotnet'
variants={
 'actual':guard,
 'WRONG-duplicate-endpoint-accepted':guard.replace('server != 1', 'server < 1'),
 'WRONG-self-MID-not-checked':guard.replace('&& selfMid == mid && selfEpoch == epoch', '&& selfEpoch == epoch'),
}
for name,src in variants.items():
 if name!='actual' and src==guard:raise SystemExit('failed to form deliberate wrong guard '+name)
 with tempfile.TemporaryDirectory(prefix='qub3-tutorial-smoke-wrong-') as tmp:
  folder=Path(tmp)
  (folder/'Guard.cs').write_text(src)
  (folder/'Checks.cs').write_text(checks)
  (folder/'Checks.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><DefineConstants>DEVELOPMENT_BUILD</DefineConstants><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup></Project>''')
  result=subprocess.run(['python3',runner,dotnet,'run','--project',str(folder/'Checks.csproj'),'--configuration','Release'],capture_output=True,text=True)
  output=result.stdout+'\n'+result.stderr
  print(name+' exit='+str(result.returncode)+' expected='+('0' if name=='actual' else 'nonzero'))
  print('\n'.join(line for line in output.splitlines() if 'FAIL ' in line or 'tutorial smoke guard' in line))
  if (result.returncode==0)!=(name=='actual'):raise SystemExit('unexpected result for '+name+'\n'+output[-1200:])
print('PASS exact original and both intentionally broken source variants discriminated')
