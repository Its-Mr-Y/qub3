# Original arena turret and phase checks (offline only)

Read [bounded source contract](../../native/parity/ARENA-TURRET-PHASE-CONTRACT.md).
From the isolated checkout after sourcing `/tmp/qub3-lead-env.sh` and changing
back to this checkout (the environment's `$C` points to the lead), set `OUT`
to **your own disposable output directory**:

```sh
node tests/ArenaTurretChecks/tools/original-turret-oracle.cjs "$OUT/turret-original.json"
"$DOTNET" run --project tests/ArenaTurretChecks/ArenaTurretChecks.csproj -- "$OUT/turret-original.json"
python3 tests/ArenaTurretChecks/tools/run-mutations.py "$OUT/turret-original.json" "$OUT/turret-mutations"
```

The oracle SHA-pins and **executes unmodified original** `shared.js`,
`_partA.js` and `_partB.js` turretMesh, turAdd/onTur, drawTurrets and
startMatch/onEvent over writers. The C#9 runner includes every currently
installed Core file and checks identity, malformed/stale, clock, unknown
owner, respawn, phase, end and no guessed zero/positions. Scratch wrong
Core/Game/notice-bridge variants compile and must fail their intended assertions. Separately compile
all installed Core **and** Runtime against genuine Unity 6 references with
C#9/netstandard2.1; none of these checks launch Unity or prove visual/player
acceptance. No live sessions, sockets or fixture files are used.
