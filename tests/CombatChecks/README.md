# Combat protocol/presentation checks — offline only

This project compiles the **actual current native Core** plus CockpitReadoutModel,
using C#9 and Newtonsoft.Json. It is not a Unity/socket/rendering test.

From the checkout root, with Node24 and .NET8 installed:

```sh
DOTNET=dotnet bash tests/CombatChecks/run.sh
```

The runner verifies34 exact source/fragment pins before and after, executes
immutable original-browser weapon/clock/death oracles and geometry/mount checks,
and runs220 actual Core assertions:83 combat,35 death,29 client fire,
13 clock,20 received-frame/reconnect,40 weapon-readout/intent checks.
Fixtures contain synthetic non-authenticated state, not copied pilot data.
The new clock source oracle has8 frames; its C# harness makes13 assertions.

`native/tools/combat-input.test.cjs` separately executes the real Node input
handler with old-minor/security/target/actor-metadata negatives. Real authenticated
protocol coverage is `node test-support/run.cjs --suite=native-protocol`.
The native-core workflow runs these on Linux and Windows; this does **not**
represent a Windows Unity player or console test. CI must actually run before
calling it green.

Oracles and pins verify by default. `--write` is an explicit recording operation,
not a validation fix. Review changed source/preimages; do not auto-regenerate
fixtures to conceal a mismatch. Output bin/obj is isolated from native/tests.

Actual Linux acceptance and performance belong in
[native combat evidence](../../native/evidence/combat/REPORT.md). These checks
alone do not establish damage/death/respawn, all weapons, skills, targeting,
audio, enhanced VFX, network-latency compensation acceptance or full parity.
