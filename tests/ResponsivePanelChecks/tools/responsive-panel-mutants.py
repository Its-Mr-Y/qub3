#!/usr/bin/env python3
"""Compile wrong helper variants only in worker-owned scratch space."""
import hashlib
import json
import os
import pathlib
import subprocess
import sys

root = pathlib.Path(__file__).resolve().parents[3]
source = root / 'native/Unity/Assets/QUB3/Runtime/NativePanelLayout.cs'
project = root / 'tests/ResponsivePanelChecks/ResponsivePanelChecks.csproj'
out = pathlib.Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else None
if out is None:
    raise SystemExit('usage: responsive-panel-mutants.py <worker scratch dir>')
out.mkdir(parents=True, exist_ok=True)
original = source.read_text()
sha = hashlib.sha256(source.read_bytes()).hexdigest()
mutants = [
    ('force-selection-after-wheel', 'bool followSelection) => followSelection',
     'bool followSelection) => true', 'pointer wheel may hide selected row without snap-back'),
    ('legacy-negative-account-top', 'Fit(screenWidth, screenHeight, 530, 610, -10)',
     'new Bounds(screenWidth * .5f - 265, screenHeight * .5f - 315, 530, 610)', 'account (640, 360) panel bounds'),
    ('legacy-negative-menu-top', 'Fit(screenWidth, screenHeight, 480, 500, -15)',
     'new Bounds(screenWidth * .5f - 240, screenHeight * .5f - 265, 480, 500)', 'menu (640, 360) panel bounds'),
    ('center-all-large-menu', 'Fit(screenWidth, screenHeight, 480, 500, -15)',
     'Fit(screenWidth, screenHeight, 480, 500, 0)', 'legacy menu y'),
    ('missing-selection-scroll', 'return Math.Max(0, bottom - viewportHeight);',
     'return scroll;', 'scroll down to Settings'),
    ('wrong-settings-bottom-inset', 'Math.Max(0, screenHeight - 40)',
     'Math.Max(0, screenHeight - 20)', 'legacy settings height'),
]
results = []
for name, needle, wrong, expected in mutants:
    assert original.count(needle) == 1, name + ' preimage mismatch'
    path = out / (name + '.cs')
    path.write_text(original.replace(needle, wrong, 1))
    run = subprocess.run([os.environ.get('DOTNET', 'dotnet'), 'run', '--project', str(project),
        '-p:LayoutSource=' + str(path), '--no-restore'], cwd=root, text=True,
        capture_output=True, timeout=80)
    log = run.stdout + run.stderr
    (out / (name + '.log')).write_text(log)
    rejected = run.returncode != 0 and expected in log
    results.append(dict(name=name, rejected=rejected, exit=run.returncode))
    print(('PASS' if rejected else 'FAIL') + ' wrong variant ' + name + ': ' + expected)
(out / 'results.json').write_text(json.dumps(dict(sourceSha256=sha, controls=results), indent=2) + '\n')
assert all(x['rejected'] for x in results), 'wrong variant not caught'
assert hashlib.sha256(source.read_bytes()).hexdigest() == sha, 'installed helper modified'
