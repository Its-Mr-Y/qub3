# Authoritative profile fit ingress — current Core

Run from the repository root:

```sh
node tests/FitChecks/tools/fit-profile-oracle.cjs
dotnet run --project tests/FitChecks/FitChecks.csproj
```

The oracle verifies the fixture by default; `--write` requires deliberate source
review. It executes the original server's fit migration and `pubProf`, checks the
actual shared50-item CRAFT label/slot table, and distinguishes stored `profile.lo`
from effective `S.fitLo(profile.lo, profile.fit)` weapon choices.

The40 checks compile all current Core source with C#9/Newtonsoft.Json. Actual
`Game.Accept` and queued `Pump` exercise welcome/profile/cargo/name/tutorial/leave
receipts, reset/reconnect/pilot isolation, absent vs null slots, unverified IDs,
wrong or missing catalog fingerprints, detached copies and malformed consumed
values failing closed. The public consumer interface has no fit authoring method.

Synthetic frames/reflection are not a real socket or player. These tests grant no
rig/tool permissions and do not accept fitted UI or real fitted equipment. Real
player default-empty fit observations are a separate bounded receipt. See the
[skill-flight contract](../../native/parity/SKILL-FLIGHT-CONTRACT.md).
