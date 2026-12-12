# Native opt-in target checks (offline)

Run from the repository root with Node 24, .NET 8 and the installed dependencies:

```
dotnet run --project tests/TargetChecks/TargetChecks.csproj -- /tmp/target-trace.json
node tests/TargetChecks/tools/original-oracle.cjs /tmp/target-trace.json
node tests/TargetChecks/tools/server-target-guard.cjs
python3 tests/TargetChecks/tools/run-mutations.py /tmp/target-mutants
```

The first runner compiles **all installed Core** (not copied shipping Game). It drives actual Session incoming frames, own spawn/MID readiness, canonical remote sampling, admitted prediction, outgoing command/tg fields and semantic unknown/overlay-related resets; emits 60 actual pre-/post-Step states and 512 narrow known-source weapon tuples. The second extracts and executes the **unchanged original** picker, target-only `playerCtl`, `shared.lockStep`, `shared.leadPt`, `srange` and `pspd` against those native states; pinned browser/shared source hashes fail on drift. The third executes the actual original Node `in.tg` branch and shared targetability, including nonnegative-safe-integer/capability and spoofed enemy-team/engine-off/cloak cases. Mutation runner compiles **scratch copies only** in its supplied disposable output path and requires each wrong variant to fail either Core assertions or original-source comparison. Never regenerate test fixtures or source pins automatically to turn failures green.

No Unity Editor, authenticated socket, combat outcome, physical display/device or player acceptance is performed. Real player visual/latency/target performance and all other gates in `native/parity/TARGETING-CONTRACT.md` remain open.
