#!/usr/bin/env python3
"""Independent read-only AND gate; only for an externally started fresh fixture run."""
import json, sys
from pathlib import Path

if len(sys.argv) != 3:
    sys.exit('usage: verify_receipts.py FRESH_CAPTURE_DIR START_UNIX_EPOCH_SECONDS')
root = Path(sys.argv[1])
try:
    since = float(sys.argv[2])
    if since <= 0:
        raise ValueError('launch epoch required')
    def receipt(name):
        path = root / name
        if path.stat().st_mtime_ns / 1e9 < since:
            raise ValueError(name + ' is stale')
        return json.loads(path.read_text())
    combat = receipt('native-combat-smoke.json')
    audio = receipt('native-combat-audio-acceptance.json')
    assert combat.get('passed') is True and combat.get('ownBeam') is True
    assert combat.get('ownBolt') is True and combat.get('reconnected') is True
    assert audio.get('passed') is True
    assert audio.get('ownReceivedBeam', 0) > 0 and audio.get('ownReceivedBolt', 0) > 0
    for name in ('laser', 'kinetic'):
        row = audio[name]
        assert row['starts'] > 0 and row['callbackBlocks'] >= 1
        assert row['frames'] >= 64 and row['nonzeroFrames'] >= 16
        assert row['nonfiniteFrames'] == 0 and row['meanAbsFilterInput'] > 0.0000001
    print('PASS: independent combat smoke receipt AND isolated combat callback PCM receipt')
except (OSError, ValueError, KeyError, AssertionError, TypeError, json.JSONDecodeError) as e:
    sys.exit('FAIL: missing/stale/failed smoke or PCM receipt: ' + str(e))
