#!/usr/bin/env python3
"""Wrong HUD variants compile ONLY scratch Core copies; originals remain untouched."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

root = Path(__file__).resolve().parents[3]
core = root / 'native/Unity/Assets/QUB3/Core'
project = root / 'tests/TargetHudChecks/TargetHudChecks.csproj'
trace = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else None
out = Path(sys.argv[2]).resolve() if len(sys.argv) > 2 else None
if trace is None or out is None or not trace.is_file():
    raise SystemExit('usage: run-mutations.py <owned source trace.json> <owned scratch directory>')
mutations = [
    ('radius-ignores-size', 'case "interceptor": radius = 3.1 * .85; return true;',
     'case "interceptor": radius = 3.1; return true;', 'source setLoadout radius'),
    ('always-locked-diamond', 'Clamp(progress, 0, 1);', 'Clamp(1, 0, 1);',
     'browser local lock diamond'),
    ('mag-as-laser', 'case "mag": l = k = x = 1.0 / 3.0; break;',
     'case "mag": l = 1; break;', 'unchanged original shared.through'),
    ('wrong-behind-threshold', 'cameraDepth < 1 || x <= 16',
     'cameraDepth < 0 || x <= 16', 'nonfinite/depth/strict edge'),
    ('unwitnessed-maxima', 'if (!admittedMaxima || !shield.HasValue',
     'if (!shield.HasValue', 'unknown typed health, typed maxima'),
]
positive = {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in core.glob('*.cs')}
out.mkdir(parents=True, exist_ok=True)
results = []
for name, needle, wrong, expected in mutations:
    dest = out / name
    dest.mkdir(exist_ok=True)
    for p in core.glob('*.cs'):
        shutil.copyfile(p, dest / p.name)
    file = dest / 'TargetHudGeometry.cs'
    contents = file.read_text()
    if contents.count(needle) != 1:
        raise RuntimeError(name + ': original preimage count ' + str(contents.count(needle)))
    file.write_text(contents.replace(needle, wrong, 1))
    run = subprocess.run([os.environ.get('DOTNET', 'dotnet'), 'run', '--project', str(project),
                          '-p:Qub3Core=' + str(dest), '--', str(trace)], cwd=root,
                         capture_output=True, text=True, timeout=80)
    text = run.stdout + run.stderr
    (dest / 'result.log').write_text(text)
    rejected = run.returncode != 0 and expected in text
    results.append({'name': name, 'expectedFailure': expected, 'rejected': rejected,
                    'exit': run.returncode})
    print(('PASS' if rejected else 'FAIL') + ' rejected ' + name + ' via ' + expected)
(out / 'results.json').write_text(json.dumps({'positiveSourceHashes': positive,
                                               'controls': results}, indent=2) + '\n')
if not all(r['rejected'] for r in results):
    raise SystemExit(1)
if positive != {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in core.glob('*.cs')}:
    raise SystemExit('installed source changed during scratch mutations')
