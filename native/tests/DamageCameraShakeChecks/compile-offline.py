from pathlib import Path
import json,subprocess,hashlib,time,sys
P=Path('/mnt/c/Users/defyd/OneDrive/Desktop/PROJECT QUB3')
R=Path(sys.argv[1]) if len(sys.argv)>1 else Path('/mnt/c/Users/defyd/.codex/worktrees/unity-feature-staging-20261213/qub3')
O=Path(sys.argv[2]) if len(sys.argv)>2 else P/'output/unity-feature-lead-20261213/compile-initial'
O.mkdir(parents=True,exist_ok=True)
B=P/'output/unity-lead-20261212-69ba9a/source41-skill/genuine-final'
old=json.loads((B/'report.json').read_text()); rows=[]; inputs=set()
for c in old['compilations']:
 name=c['name']; out=O/name;out.mkdir(exist_ok=True)
 text=(B/c['response']).read_text().replace(str(B/'source'),str(R))
 # Add the new Core file to both runtime source profiles (not the Editor tools profile).
 if name != 'editor-tools':
  source='"'+str(R/'native/Unity/Assets/QUB3/Core/NativeGraphicsPresets.cs')+'"'
  if not (R/'native/Unity/Assets/QUB3/Core/NativeGraphicsPresets.cs').is_file():
   raise SystemExit('missing graphics preset source')
  text += '\n'+source+'\n'
  shake='"'+str(R/'native/Unity/Assets/QUB3/Core/DamageCameraShake.cs')+'"'
  if not (R/'native/Unity/Assets/QUB3/Core/DamageCameraShake.cs').is_file():
   raise SystemExit('missing damage shake source')
  text += shake+'\n'
 # Keep real assembly refs/defines and compiler options from the accepted baseline.
 text=text.replace(str(B),str(O))
 for line in text.splitlines():
  if line.startswith('-additionalfile:'):
   dest=Path(line.split(':',1)[1].strip('"')); src=B/dest.relative_to(O);dest.write_bytes(src.read_bytes())
  if line.startswith('-r:'):inputs.add(Path(line[3:].strip('"')))
  elif line.startswith('"') and line.endswith('.cs"'):inputs.add(Path(line.strip('"')))
 (out/'compile.rsp').write_text(text)
# Runtime outputs do not exist until earlier profiles compile.
inputs={p for p in inputs if not p.is_relative_to(O)}
h=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
before={str(p):h(p) for p in inputs}
for c in old['compilations']:
 out=O/c['name'];t=time.monotonic()
 r=subprocess.run([old['compilerHost'],old['compiler'],'-noconfig','@'+str(out/'compile.rsp')],capture_output=True,text=True,cwd=R)
 (out/'compiler.log').write_text(r.stdout+r.stderr)
 rows.append({'name':c['name'],'exit':r.returncode,'sources':c['sourceCount']+2*(name!='editor-tools'),'references':c['referenceCount'],'seconds':time.monotonic()-t})
 print(rows[-1],flush=True)
 if r.returncode:print((r.stdout+r.stderr)[-9000:],flush=True);break
changed=[p for p,v in before.items() if h(Path(p))!=v]
result={'repo':str(R),'head':subprocess.check_output(['git','-C',str(R),'rev-parse','HEAD'],text=True).strip(),'pass':len(rows)==3 and all(x['exit']==0 for x in rows) and not changed,'compileOnly':True,'profiles':rows,'changedInputs':changed,'inputs':before,'profileBasis':str(B/'report.json')}
(O/'report.json').write_text(json.dumps(result,indent=2)+'\n')
sys.exit(0 if result['pass'] else 1)
