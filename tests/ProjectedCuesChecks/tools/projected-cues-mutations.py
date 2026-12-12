#!/usr/bin/env python3
"""Compile scratch-only wrong-variant copies; actual shipping Core/Runtime stays untouched."""
import os
from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[3]
source = root / 'native/Unity/Assets/QUB3/Runtime/ProjectedHudCues.cs'
project = root / 'tests/ProjectedCuesChecks/ProjectedCuesChecks.csproj'
if len(sys.argv) != 3:
    raise SystemExit('Provide disposable original-browser trace and own scratch folder')
trace, folder = Path(sys.argv[1]), Path(sys.argv[2])
if not trace.is_file() or not folder.is_absolute() or folder == root or root in folder.parents:
    raise SystemExit('Use existing browser oracle and scratch folder OUTSIDE checkout')
folder.mkdir(parents=True, exist_ok=True)
text = source.read_text()
variants = {
    'wrong-up-arrow': ('double dx = cameraX, dy = -cameraY;',
                       'double dx = cameraX, dy = cameraY;'),
    'wrong-inset30': ('x > 28 && x < w - 28', 'x > 30 && x < w - 28'),
    'wrong-depth': ('&& w > 56 && h > 68 && depth > 1', '&& w > 56 && h > 68 && depth > 2'),
    'engine-off-enemy-visible': ('(ship.SnapshotFlags.Value & 4096) != 0',
                                 '(ship.SnapshotFlags.Value & 4096) == 0'),
    'unknown-camera-used-as-zero': ('if (!Finite(cameraX) || !Finite(cameraY) || !Finite(w) || !Finite(h)',
                                    'if (!Finite(w) || !Finite(h)'),
}
dotnet = os.environ.get('DOTNET')
if not dotnet:
    raise SystemExit('Source /tmp/qub3-lead-env.sh first (DOTNET SDK8)')
for key, (old, new) in variants.items():
    if text.count(old) != 1:
        raise SystemExit('Mutation anchor drift: ' + key)
    file = folder / (key + '.cs')
    file.write_text(text.replace(old, new, 1))
    result = subprocess.run([dotnet, 'run', '--project', str(project),
                             '-p:CuesSource=' + str(file), '--', str(trace)],
                            cwd=root, capture_output=True, text=True)
    if result.returncode == 0:
        raise SystemExit('Incorrect wrong-variant PASSED tests: ' + key)
    if 'Unhandled exception. System.Exception:' not in result.stderr:
        raise SystemExit('Wrong variant failed before test assertion: ' + key + '\n' + result.stderr[-1200:])
    print('PASS rejected independently compiled wrong variant:', key)
print('PASS all five scratch-only compiled semantic negatives')
