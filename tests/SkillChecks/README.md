# Skill request/presentation checks — actual Core, offline

```sh
dotnet run --project tests/SkillChecks/SkillChecks.csproj
```

Compiles every current native Core source with C#9 and Newtonsoft.Json. The33
assertions test real `Game.Step` admission/early returns, pending-edge lifecycle,
catch-up/Flush, 9/16-column serialization, capability masks and detached accepted
skill/fit presentation, legacy optional-timer retention and strict numeric skill ingestion. Reflection supplies synthetic connection/alive flags;
this is **not** authentication, a socket test, Unity, real input or authority.

Use `node test-support/run.cjs --suite=native-protocol` for actual authenticated
Node1.0–1.5/legacy integration and three server cooldowns. A built Linux player
with `--native-skills-smoke` exercises real virtual keyboard input, accepted
telemetry/ACK and ordinary same-pilot reconnect, not physical controllers.
See the [bounded contract](../../native/parity/SKILL-REQUEST-CONTRACT.md).

Keep bin/obj ignored. Do not regenerate original movement/browser goldens to
hide a regression. Full ability prediction, effects, combat, platforms and
feature parity require their separate tests.
