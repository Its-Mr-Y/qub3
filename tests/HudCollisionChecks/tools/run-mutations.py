#!/usr/bin/env python3
"""Compile only scratch wrong variants of the genuine installed pure helper."""
import hashlib
import os
from pathlib import Path
import subprocess
import sys

root = Path(__file__).resolve().parents[3]
source = root / 'native/Unity/Assets/QUB3/Runtime/HudCollisionLayout.cs'
project = root / 'tests/HudCollisionChecks/HudCollisionChecks.csproj'
if len(sys.argv) != 3 or not Path(sys.argv[1]).is_file():
    raise SystemExit('usage: run-mutations.py <original browser trace> <own scratch dir>')
trace, out = Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve()
assert out != root and not root in out.parents
out.mkdir(parents=True, exist_ok=True)
original = source.read_bytes()
mutations = [
    ('wrong-card-right', 'logicalWidth - 276', 'logicalWidth - 200', 'original card right20,width256'),
    ('ignore-reservation', 'y = targetCard.Bottom + clearance;', 'y = 130;', 'target-card panel should relocate when required'),
    ('cover-center', 'if (x < center.Right + clearance)', 'if (false)', 'too-small viewport'),
    ('wrong-mobile-gate', 'width <= 760', 'width < 760', 'browser <=760px card must stay hidden'),
    ('invent-gate-rows', 'rows.GateRows < originalRows.GateRows', 'false', 'preserve rows after relocation'),
]
for name, before, after, expected in mutations:
    assert original.decode().count(before) == 1, (name, 'preimage changed')
    variant = out / (name + '.cs')
    contents = original.decode().replace(before, after, 1)
    if name == 'cover-center':
        assert contents.count('|| Overlap(rect, center)') == 1
        contents = contents.replace('|| Overlap(rect, center)', '|| false', 1)
    variant.write_text(contents)
    result = subprocess.run([os.environ.get('DOTNET', 'dotnet'), 'run', '--project', str(project),
        '-p:CollisionSource=' + str(variant), '--', str(trace)], cwd=root,
        capture_output=True, text=True, timeout=90)
    (out / (name + '.log')).write_text(result.stdout + result.stderr)
    if result.returncode == 0 or expected not in result.stdout + result.stderr:
        raise AssertionError(name + ': expected failure "' + expected + '": ' + (result.stdout + result.stderr)[-600:])
    print('REJECT', name, expected)
assert hashlib.sha256(original).digest() == hashlib.sha256(source.read_bytes()).digest()
print('PASS 5 compiled semantic wrong collision variants rejected; installed source unchanged')
