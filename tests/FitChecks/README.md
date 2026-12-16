# Authoritative profile fit ingress — current Core

Run from the repository root:

```sh
node tests/FitChecks/tools/fit-profile-oracle.cjs
dotnet run --project tests/FitChecks/FitChecks.csproj
```

The oracle executes the current server's fit migration and `pubProf`, checks
all current slotted CRAFT names/slots against both service-catalog.json and the
compiled native label table, and distinguishes stored `profile.lo` from effective
`S.fitLo(profile.lo, profile.fit)` weapon choices. Catalog equality is structural,
not a fixed item count or a shared.js fingerprint gate. The historical synthetic
fit-profile.json is replayed as input: its slots, normalized/public fit, labels,
and mounted weapon result must remain valid. Full profile equality remains
checked with the reviewed current `toolRarities: {}` extension. Current catalog
hash/recipes are independently derived from shared.js, not accepted by changing
a historical pin. The historical fixture is never rewritten.

The99 checks compile all current Core source with C#9/Newtonsoft.Json. Actual
`Game.Accept` and queued `Pump` exercise welcome/profile/cargo/name/tutorial/leave
receipts, reset/reconnect/pilot isolation, absent vs null slots, unverified IDs,
wrong or missing catalog fingerprints preserving services, missing service
capabilities, account-bound rename receipts, stale generations, unsolicited
tutorial receipts, detached copies and malformed consumed
values failing closed. The rename fixture uses the actual connected Session
generation and negotiated account-naming capability, without starting a socket. The public consumer interface has no fit authoring method.

The 25 newly covered tiered gun labels each have an actual C# display check and
wrong-slot rejection. The Node oracle checks all 80 current names/slots exactly;
`node --test tests/FitChecks/tools/fit-catalog.test.cjs` additionally mutates copied
compiled labels/slots to verify that either mismatch is rejected without changing
candidate Core or historical fixtures.

Synthetic frames/reflection are not a real socket or player. These tests grant no
rig/tool permissions and do not accept fitted UI or real fitted equipment. Real
player default-empty fit observations are a separate bounded receipt. See the
[skill-flight contract](../../native/parity/SKILL-FLIGHT-CONTRACT.md).
