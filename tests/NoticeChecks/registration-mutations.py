#!/usr/bin/env python3
"""Compile scratch wrong versions of installed Game/bridge; unchanged positive tests must refuse."""
from pathlib import Path
import os, subprocess, tempfile, html
root = Path(__file__).resolve().parents[2]
out = Path(os.environ['QUB3_REGISTRATION_OUTPUT'])
source = root/'native/Unity/Assets/QUB3'
variants = [
 ('unguarded-private-prior', 'Core/Game.cs',
  '&& ReferenceEquals(ownScopeWorld, World) && ReferenceEquals(ownScopeActor, actor)',
  '&& ReferenceEquals(ownScopeWorld, World)', 'unpublished identical identity cannot repair notice owner'),
 ('unguarded-life', 'Core/Game.cs', 'priorActor != null && priorAlive == LocalAlive',
  'priorActor != null && true', 'contradictory alive transition cannot retain scoped writer'),
 ('unguarded-new-spawn', 'Core/Game.cs', '&& actor.ScopeSpawn >= 0 && actor.ScopeSpawn == Predictor.Spawn;',
  '&& actor.ScopeSpawn >= 0;', 'new-spawn add cannot promote a different predictor life'),
 ('unguarded-dictionary-replacement', 'Runtime/NativeSourceNoticeBridge.cs',
  '|| !game.IsAdmittedOwnActor(next)) return;', '|| false) return;',
  'unpublished identical identity cannot repair notice owner'),
 ('unguarded-bound-reference', 'Runtime/NativeSourceNoticeBridge.cs',
  '|| !ReferenceEquals(actor, prior) || ReferenceEquals(prior, next)',
  '|| ReferenceEquals(prior, next)', 'published next cannot follow a forged prior reference'),
 ('reuse-retired-scope', 'Runtime/NativeSourceNoticeBridge.cs',
  'if (notices == null || notices.IsRetired || actor == null',
  'if (notices == null || actor == null', 'retired scoped state must not follow later same-life registration'),
 ('restart-match-on-add', 'Runtime/NativeSourceNoticeBridge.cs',
  'actor = next; // preserve the existing writer state, deadlines and due arrival',
  'Match(0); actor = next; // wrong: restarts timers and erases notes',
  'deferred arrival not rescheduled earlier'),
]
for name, relative, original, wrong, expected in variants:
 with tempfile.TemporaryDirectory(prefix='qub3-rereg-control-') as temp:
  scratch=Path(temp); src=source/relative; text=src.read_text()
  assert text.count(original)==1, (name,text.count(original))
  mutant=scratch/src.name; mutant.write_text(text.replace(original,wrong,1))
  cs=[*source.joinpath('Core').glob('*.cs'), source/'Runtime/NativeSourceNoticeBridge.cs',
      source/'Runtime/NativeNoticeDiagnostics.cs', source/'Runtime/SectorNavigation.cs']
  cs=[mutant if p==src else p for p in cs]
  files=[root/'tests/NoticeChecks/Program.cs',root/'tests/NoticeChecks/RegistrationContinuity.cs',
     root/'tests/NoticeChecks/ViewStub.cs',root/'tests/OwnSpawnChecks/Fixture.cs',*cs]
  items='\n'.join('  <Compile Include="'+html.escape(str(f))+'" />' for f in files)
  (scratch/'Wrong.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9</LangVersion><DefineConstants>DEVELOPMENT_BUILD</DefineConstants><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup>\n'+items+'\n<PackageReference Include="Newtonsoft.Json" Version="13.0.3" /></ItemGroup></Project>')
  env=os.environ.copy(); env['QUB3_NOTICE_ORACLE']=str(out/'notice-original-oracle.json')
  env['QUB3_REGISTRATION_ORACLE']=str(out/'registration-original-oracle.json')
  log=out/(name+'.log')
  with log.open('w') as f:
   restore=subprocess.run([env['DOTNET'],'restore',str(scratch/'Wrong.csproj'),
     '--source',str(Path.home()/'.nuget/packages')],stdout=f,stderr=subprocess.STDOUT)
   if restore.returncode:raise RuntimeError('restore failed '+name)
   result=subprocess.run([env['DOTNET'],'run','--project',str(scratch/'Wrong.csproj'),
     '--no-restore'],env=env,stdout=f,stderr=subprocess.STDOUT)
  recorded=log.read_text()
  if result.returncode==0 or expected not in recorded:
   raise RuntimeError('semantic wrong variant not rejected as expected '+name+'; '+str(log))
  print('REFUSED',name,'expected:',expected)
print('PASS',len(variants),'compiled semantic registration wrong variants')
