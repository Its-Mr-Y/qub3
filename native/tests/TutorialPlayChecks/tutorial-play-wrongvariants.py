#!/usr/bin/env python3
"""Compile three intentionally incorrect tutorial clients without touching working sources."""
from pathlib import Path
import os, subprocess, tempfile
root=Path(__file__).resolve().parents[3]
core=root/'native/Unity/Assets/QUB3/Core'
out=Path(os.environ.get('QUB3_TUTORIAL_OUT', '/tmp/qub3-tutorial-compose'))
out.mkdir(parents=True, exist_ok=True)
variants=[
 ('missing-tutorial-advertisement', 'Session.cs', 'feature == "tutorial-intent"', 'feature == "race-intent"', 'missing required feature tutorial-intent'),
 ('fake-hub-tutorial', 'Game.cs', 'Sector = mode;', 'Sector = mode == "tut" ? "hub" : mode;', 'real tutorial mode not Hub'),
 ('local-completion-without-server', 'Game.cs', 'Tutorial.Response(true);', 'Tutorial.Response(false);', 'only accepted Node response marks complete'),
]
ref=Path(os.environ.get('HOME','/home/freehand'))/'.nuget/packages/newtonsoft.json/13.0.3/lib/net6.0/Newtonsoft.Json.dll'
dotnet=os.environ.get('DOTNET') or '/mnt/c/Users/defyd/Documents/Codex/2026-12-11/freehand-chat/work/native-toolchain/dotnet/dotnet'
logs=[]
for name,filename,before,after,expect in variants:
    source=core/filename;original=source.read_text()
    assert original.count(before)==1,(name,'ambiguous source anchor',original.count(before))
    with tempfile.TemporaryDirectory(prefix='qub3-tutorial-play-wrong-') as directory:
        tmp=Path(directory);src=tmp/'src';src.mkdir()
        for f in core.glob('*.cs'):
            dest=src/f.name
            if f==source:dest.write_text(original.replace(before,after))
            else:dest.symlink_to(f)
        test=root/'native/tests/TutorialPlayChecks/TutorialPlayChecks.cs'
        (tmp/'wrong.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><LangVersion>9.0</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="src/*.cs"/><Compile Include="{test}"/><Reference Include="Newtonsoft.Json"><HintPath>{ref}</HintPath></Reference></ItemGroup></Project>''')
        r=subprocess.run([dotnet,'run','--project',str(tmp/'wrong.csproj'),'--',str(root/'native/fixtures/recorded-session.json'),str(out/'guide.json')],cwd=root,capture_output=True,text=True,timeout=100)
        log=r.stdout+r.stderr
        logs.append(f'{name}: compiled variant exit {r.returncode}; {log[-750:]}')
        if r.returncode==0 or expect not in log:
            (out/'playable-wrongvariants.log').write_text('\n'.join(logs))
            raise SystemExit(f'{name} not caught by {expect}: {log[-900:]}')
(out/'playable-wrongvariants.log').write_text('\n'.join(logs))
print('Three independently compiled wrong variants rejected by installed all-Core checks')
