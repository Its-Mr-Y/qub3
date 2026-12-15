#!/usr/bin/env python3
"""Build isolated source copies with one semantic error; oracle/lifecycle must reject each."""
from pathlib import Path
import html, os, subprocess, tempfile
root = Path(__file__).resolve().parents[2]
out = Path(os.environ['QUB3_LOSS_OUTPUT'])
source = root/'native/Unity/Assets/QUB3'
variants = [
 ('wrong-hub-gate', 'Core/Game.cs', '&& Sector == "hub" && Generation == Session.Generation', '&& Sector == "rim" && Generation == Session.Generation', 'source receipt visibility hub'),
 ('wrong-generation-gate', 'Core/Game.cs', '&& Sector == "hub" && Generation == Session.Generation', '&& Sector == "hub" && Generation == Generation', 'generation guard before the next Pump'),
 ('lost-note-payload', 'Core/Game.cs', 'lastRimLoss = RimLossReceipt.TryRead(loss);', 'lastRimLoss = null;', 'source receipt visibility hub'),
 ('keep-stale-on-malformed', 'Core/Game.cs', 'lastRimLoss = RimLossReceipt.TryRead(loss);', 'lastRimLoss = RimLossReceipt.TryRead(loss) ?? lastRimLoss;', 'malformed loss note clears stale receipt'),
 ('wrong-list-separator', 'Core/RimLossReceipt.cs', '+ " × " + postName(items[i].Key)', '+ " x " + postName(items[i].Key)', 'original dropped format hub'),
 ('over-safe-integer', 'Core/RimLossReceipt.cs', 'count > 9007199254740991L', 'count > long.MaxValue', 'unsafe/missing loss withheld'),
 ('wrong-kept-heading', 'Runtime/NativeRimLossMenu.cs', '"Returned with ship"', '"Returned in wreck"', 'original DOM label literals'),
 ('no-profile-restore', 'Core/Game.cs', 'lastRimLoss = RimLossReceipt.TryRead(token);', 'lastRimLoss = null;', 'same pilot Hub menu can show accepted left profile receipt'),
]
for name, relative, old, new, expected in variants:
 with tempfile.TemporaryDirectory(prefix='qub3-loss-control-') as temp:
  temp = Path(temp)
  original = source/relative
  text = original.read_text()
  assert text.count(old) == 1, (name,text.count(old))
  mutant = temp/original.name
  mutant.write_text(text.replace(old,new,1))
  files = [root/'tests/LossReceiptChecks/Program.cs',root/'tests/OwnSpawnChecks/Fixture.cs',
           *source.joinpath('Core').glob('*.cs'),source/'Runtime/NativeRimLossMenu.cs']
  entries = '\n'.join('    <Compile Include="'+html.escape(str(mutant if f == original else f))+'" />' for f in files)
  (temp/'Wrong.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9</LangVersion><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup>\n'+entries+'\n<PackageReference Include="Newtonsoft.Json" Version="13.0.3" /></ItemGroup></Project>')
  log = out/(name+'.log')
  with log.open('w') as f:
   restored = subprocess.run([os.environ['DOTNET'],'restore',str(temp/'Wrong.csproj'),'--source',str(Path.home()/'.nuget/packages')],stdout=f,stderr=subprocess.STDOUT)
   if restored.returncode: raise RuntimeError('restore failed for '+name)
   env=os.environ.copy();env['QUB3_LOSS_ORACLE']=str(out/'original-oracle.json')
   p=subprocess.run([os.environ['DOTNET'],'run','--project',str(temp/'Wrong.csproj'),'--no-restore'],env=env,cwd=root,stdout=f,stderr=subprocess.STDOUT)
  result = log.read_text()
  if p.returncode == 0 or expected not in result:
   raise RuntimeError('semantic wrong variant not rejected: '+name+'; see '+str(log))
  print('REFUSED',name,'expected',expected,flush=True)
print('PASS',len(variants),'compiled semantic wrong variants',flush=True)
