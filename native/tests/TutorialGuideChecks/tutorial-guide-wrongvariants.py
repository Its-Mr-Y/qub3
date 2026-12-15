#!/usr/bin/env python3
"""Compile intentional semantic regressions against the same installed all-Core test."""
from pathlib import Path
import os,subprocess,tempfile,shutil
root=Path(__file__).resolve().parents[3]
out=Path(os.environ.get('QUB3_TUTORIAL_OUT', '/tmp/qub3-tutorial-compose'))
out.mkdir(parents=True, exist_ok=True)
core=root/'native/Unity/Assets/QUB3/Core'
source=core/'FirstOutingGuide.cs'
route=core/'FirstOutingRoute.cs'
original=source.read_text()
variants=[('wrong-ore-threshold',source,'if (plate >= 2)','if (plate >= 1)', 'refine-one title'),
          ('wrong-route-side',route,'position.X < 0 ? -1 : 1','position.X < 0 ? 1 : -1','left-start metres'),
          ('wrong-pve-guide',source,'(sector == "drift" || sector == "rim")','(sector == "drift")','Rim with project')]
dotnet=os.environ.get('DOTNET') or '/mnt/c/Users/defyd/Documents/Codex/2026-12-11/freehand-chat/work/native-toolchain/dotnet/dotnet'
fixture=str(out/'guide.json');session=str(root/'native/fixtures/recorded-session.json')
logs=[]
for name,path,before,after,expected in variants:
    text=path.read_text()
    assert text.count(before)==1,(name,'mutation anchor ambiguous')
    with tempfile.TemporaryDirectory(prefix='qub3-tutorial-mut-') as directory:
        tmp=Path(directory);dest=tmp/'src';dest.mkdir()
        for f in core.glob('*.cs'):
            target=dest/f.name
            if f==path:target.write_text(text.replace(before,after))
            else:target.symlink_to(f)
        test=root/'native/tests/TutorialGuideChecks/TutorialGuideChecks.cs'
        (tmp/'wrong.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="src/*.cs"/><Compile Include="'''+str(test)+'''"/><Reference Include="Newtonsoft.Json"><HintPath>'''+str(Path(os.environ.get('HOME','/home/freehand'))/'.nuget/packages/newtonsoft.json/13.0.3/lib/net6.0/Newtonsoft.Json.dll')+'''</HintPath></Reference></ItemGroup></Project>''')
        r=subprocess.run([dotnet,'run','--project',str(tmp/'wrong.csproj'),'--',fixture,session],capture_output=True,text=True,timeout=90,cwd=str(root))
        log=r.stdout+r.stderr
        logs.append((name,r.returncode,log[-650:]))
        if r.returncode==0 or expected not in log:
            (out/'wrongvariants.log').write_text('\n'.join(f'{n}: exit {code}\n{text}' for n,code,text in logs))
            raise SystemExit(f'Wrongvariant {name} not detected as {expected}: {log[-1200:]}')
(out/'wrongvariants.log').write_text('\n'.join(f'{n}: compiled; rejected exit {code}\n{text}' for n,code,text in logs))
print('All three compiled semantic wrongvariants rejected by installed all-Core checks')
