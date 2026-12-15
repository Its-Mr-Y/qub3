# Skill-aware flight checks — current Core, original browser oracle

Run from the repository root:

```sh
node tests/SkillFlightChecks/tools/skill-flight-oracle.cjs
dotnet run --project tests/SkillFlightChecks/SkillFlightChecks.csproj
```

The recorder verifies its checked-in fixture by default. `--write` is an explicit
review operation, not a way to fix a failed parity test. SHA-256 guards pin the
reviewed original `shared.js` and generated browser client. The oracle executes
original `applyCmd`, `fly`, collision, weapon cooldown and `skillTick`, not a
JavaScript rewrite of the C# implementation.

The C# runner links **all actual current Core files**, with C#9 and Newtonsoft.Json.
It compares 442 original flight frames, including all16 hull mappings, skill and
brake/boost/engine/gear/stop ordering, timer expiry, Recall and two pending-command
replays. Seven deliberately wrong masks/orderings must diverge. Optional state
retention and deep-clone controls are separate checks.

**Six additional tether-owner frames remain explicitly unaccepted**: current
runtime has no scoped remote-owner pose binding. Unknown owner is never the world
origin. A known stationary-owner pure case is not moving-owner runtime acceptance.
No fake owner metadata, server effects, heals, damage or teleports are generated.
These are offline source/Core tests, not authentication, a socket, Unity, physical
input, graphical ability effects or full gameplay parity. See the
[skill-flight contract](../../native/parity/SKILL-FLIGHT-CONTRACT.md).
