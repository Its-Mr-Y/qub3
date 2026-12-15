# Native supplemental HUD bounds

Run from the checkout with SDK8 (`DOTNET`); the test host is net8, while the pure
production helpers are also checked by the genuine Unity C#9/netstandard2.1 build.

```sh
"$DOTNET" run --project native/tests/HudBoundsChecks/HudBoundsChecks.csproj
python3 native/tests/HudBoundsChecks/run-mutations.py /tmp/qub3-own-hud-bounds-mutants
```

Positive tests compile the installed helper and check 640x360, 1280x720 and
1920x1080 logical geometry. Ordinary Hub flight hides the extra native gear
banner; docked guidance and engines-off warnings remain. Only gate label text
and its background move above native status/skill/weapon panels; the world
marker, edge arrow and unobstructed center projection remain unchanged. Existing
social/settings overlay ownership is checked separately from pure geometry.

The mutation runner compiles five scratch-only **production-helper replacements**
and runs the unchanged positive assertions against each: always-on banner,
overlay/cockpit bypass, unrelocated gate label and wrong clearance. A compiler
failure is not a semantic refusal. Installed helper hashes must remain unchanged.
Earlier worker `--wrong-*` switches only supplied wrong expected results; those
are not production mutations and were removed rather than counted as such.

Source mapping: browser `_partB.js` `engineHUD`, `drawHUD`/`labelSlot`, and
`_head.html` landing-hint/status/abilities/cockpit rules. Measured representative
notice heights are test inputs, not browser font/pixel measurements. Existing
source-backed `HudCollisionChecks` and `ProjectedCuesChecks` remain independent.
These tests do not execute Unity rendering, inspect screenshots, establish
browser pixel parity, or accept every panel/physical display configuration.
