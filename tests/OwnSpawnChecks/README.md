# Accepted own-spawn identity regression checks

From the checkout root, with Node24/dependencies and .NET8 installed:

```sh
node tests/OwnSpawnChecks/tools/original-oracle.cjs
dotnet build tests/OwnSpawnChecks/OwnSpawnCoreCompile.csproj
dotnet run --project tests/OwnSpawnChecks/OwnSpawnChecks.csproj
node tests/CombatChecks/tools/pins.cjs
```

Both projects compile **all actual installed `Core/*.cs`** directly. There is no
copied replacement Game, optional source root, target adapter, Unity mock,
network connection or authority override. C# language level is9; the executable
runs on .NET8 and the separate library checks netstandard2.1 compatibility. A
normal fresh restore obtains Newtonsoft.Json13.0.3 using ordinary NuGet sources.
Local offline verification used an external cache-only configuration, not a
repository config or requirement for a developer-specific package cache.

The default executable fails if the old own-spawn mismatch returns. Its controlled
104 scenarios cover minors2/3/4/5, twelve steering seeds each, higher own self-spawn
admission, stale/duplicate events, ordinary replay/ACK/input serialization,
remote identity preservation, dead-input refusal, metadata without resurrection,
respawn readiness, world replacement/admission, old generations, missing actor,
reset/re-add, and nine typed registration-corruption controls. An accepted spawn
preserves readiness in an already playing world; a spawn in a newly loading match
cannot grant input before both the world download and subsequent accepted self
state. These are current Core behavior checks, not an invented respawn pause. String actor ids
remain fatal on minors3–5 under the existing native strict parser; default1.2
retains its legacy string-id parse without promoting it to typed provenance.
String spawn registration
must not be silently promoted into typed provenance. Same-spawn ACKs deliberately
do not hot-repair an unrelated scope contradiction.

Explicit fixture `Connected`/generation setup, queued synthetic frames, an empty
Hub world and outgoing-queue reflection are offline test scaffolding, not real
login, socket, downloaded-world, server or player proof. The source oracle pins
and executes original `addShip`, `reconcile`, `onEvent` and `onSnap` with real
shared/Three math and inert art/UI. Its eight cases explicitly distinguish
browser higher-spawn/stale-event/negative-ACK behavior from existing native
admission. Replay is deliberately not exercised by that browser oracle. It never
loads the server or assembled client and has no fixture-record/write switch.

See [bounded contract](../../native/parity/OWN-SPAWN-CONTRACT.md). Real
Editor/import/build/player, ordinary death/reconnect/respawn/sector paths and
full targeting/game fidelity require separate lead acceptance. No new input,
protocol, capability, tool32, targeting or Node gameplay permission is provided.
