# Tutorial malformed-frame hardening (source-only)

Runs the same original recorded-session/all-Core tutorial, then refuses three
source-impossible tutorial match practice phases, three contradictory/malformed
optional `e.mid` local-kill readouts, and three malformed full completion profiles
with invalid/missing/true `tutOffer`. Original Node emits `practice:true`, event
batches without MID, and full `tutOffer:false`; this test does **not** change
original event transport/combat, create server progress, or claim server checks
five lesson steps (`TUT.min=0`). Source-only, no Unity Editor/player.

From the repository root, generate the original guide JSON as documented in
`../TutorialTimeoutChecks/README.md`, then run:

```sh
/home/freehand/.local/tools/dotnet8/dotnet run --project native/tests/TutorialMalformedChecks/TutorialMalformedChecks.csproj \
  -- native/fixtures/recorded-session.json /tmp/qub3-guide-original.json
```
