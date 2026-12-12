# First outing / tutorial guide check (development only)

`tutorial-guide-source-oracle.cjs` loads the **actual** `shared.js` with the original Three.js module and executes the untouched function bodies of `firstOuting` and `havenGuidance` from `public/_partB.js` in isolated VM contexts. The generated JSON is evidence outside the repository, not a hard-coded expectation. `TutorialGuideChecks.cs` compares all titles, text, action tabs, destinations, completion bits, species and guide points to that result against **all actual installed Core C# files**. It additionally accepts the repository's synthetic recorded welcome/match/world/ACK and accepted Station profiles through the real Game/Station parser. Unknown, malformed, disconnected, stale spawn, dead, overlay, new-world/loading and PvE visibility cases are negative controls. `tutorial-guide-wrongvariants.py` compiles three deliberately incorrect versions of the actual Core beside the same test; each must fail the intended assertion.

From repository root, with the pinned local toolchain and read-only Three.js dependency in `C`:

```sh
source /tmp/qub3-lead-env.sh
C="$C" node native/tests/TutorialGuideChecks/tutorial-guide-source-oracle.cjs /tmp/tutorial-guide-oracle.json
"$DOTNET" run --project native/tests/TutorialGuideChecks/TutorialGuideChecks.csproj -- /tmp/tutorial-guide-oracle.json native/fixtures/recorded-session.json
python3 native/tests/TutorialGuideChecks/tutorial-guide-wrongvariants.py
```

Genuine Unity C#9 / netstandard 2.1 reference compile of Core **and** Runtime is separately recorded in the handoff. Neither checker runs Unity Editor/player. No browser-built `_client.js` is edited. This suite does not establish playable tutorial or actual-player parity.
