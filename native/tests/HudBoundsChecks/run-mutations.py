#!/usr/bin/env python3
"""Run unchanged positive bounds checks against scratch-only wrong production helpers."""
import hashlib
import os
from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[3]
source = root / 'native/Unity/Assets/QUB3/Runtime/HudCollisionLayout.cs'
project = root / 'native/tests/HudBoundsChecks/HudBoundsChecks.csproj'
if len(sys.argv) != 2:
    raise SystemExit('usage: run-mutations.py <own scratch output>')
out = Path(sys.argv[1]).resolve()
assert out != root and root not in out.parents
out.mkdir(parents=True, exist_ok=True)
original = source.read_bytes()
cases = [
    ('ordinary-hub-banner', 'cockpit || overlay || !warningOrDocked ||', 'cockpit || overlay ||', 'ordinary Hub gear strip suppressed'),
    ('overlay-banner', 'cockpit || overlay || !warningOrDocked ||', 'cockpit || !warningOrDocked ||', 'cockpit/overlay suppress warning'),
    ('cockpit-banner', 'cockpit || overlay || !warningOrDocked ||', 'overlay || !warningOrDocked ||', 'cockpit/overlay suppress warning'),
    ('gate-under-status', 'double.IsPositiveInfinity(top) ? y : Math.Max(18, top - 8 - 5)', 'y', 'Haven gate label clears status'),
    ('gate-wrong-clearance', 'Math.Max(18, top - 8 - 5)', 'Math.Max(18, top + 18)', 'Haven gate label clears status'),
]
for name, before, after, expected in cases:
    text = original.decode()
    assert text.count(before) == 1, (name, 'production preimage changed')
    variant = out / (name + '.cs')
    variant.write_text(text.replace(before, after, 1))
    result = subprocess.run([os.environ.get('DOTNET', 'dotnet'), 'run', '--project', str(project),
        '-p:HudBoundsSource=' + str(variant)], cwd=root, capture_output=True, text=True, timeout=90)
    log = result.stdout + result.stderr
    (out / (name + '.log')).write_text(log)
    assert result.returncode != 0 and expected in log and 'Unhandled exception' in log and 'error CS' not in log, (name, log[-1000:])
    print('REJECT scratch compiled production helper', name, expected)
assert hashlib.sha256(source.read_bytes()).digest() == hashlib.sha256(original).digest()
print('PASS five independently compiled production wrong helpers; unchanged positive checks; installed source unchanged')
