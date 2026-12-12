# Installed native notice integration — offline checks

From the checkout root, with the repository's pinned Node and local .NET 8 SDK:

```sh
node tests/NoticeChecks/notice-original-oracle.cjs /tmp/qub3-notice-oracle.json
node tests/NoticeChecks/registration-original-oracle.cjs /tmp/qub3-registration-oracle.json
QUB3_REGISTRATION_ORACLE=/tmp/qub3-registration-oracle.json QUB3_NOTICE_ORACLE=/tmp/qub3-notice-oracle.json dotnet run --project tests/NoticeChecks/NoticeChecks.csproj
QUB3_NOTICE_OUTPUT=/tmp/your-private-notice-output python3 tests/NoticeChecks/mutations.py
QUB3_REGISTRATION_OUTPUT=/tmp/your-private-notice-output python3 tests/NoticeChecks/registration-mutations.py
node tests/CombatChecks/tools/pins.cjs
```

`mutations.py` expects `original-oracle.json` in `QUB3_NOTICE_OUTPUT` and the
`DOTNET` environment variable to point to the installed dotnet host. It compiles
scratch **wrong** variants only in disposable `/tmp`; no Game source is copied
into the positive tests. Restore from a local NuGet cache if offline. All positive
C# tests compile actual installed `Core/*.cs` plus actual
`Runtime/NativeSourceNoticeBridge.cs` and `SectorNavigation.cs`. A test-only
IMGUI boundary stub replaces **only** `ProposedSourceNoticeView`; the real view
and all Runtime sources receive a separate genuine Unity reference compile.

The source oracle extracts and **executes** original `_partB.js` note, center,
bignote, HUD prefix, death and 700ms arrival blocks under controlled DOM/clock
stubs. The callback is manually invoked twice in an ABA control; this does not
assert browser timers repeat. The 14 ordered writer steps and 8 arrival
plan/delivery steps are independently compared to installed C#. Actual Game
`Pump`/`Accept` checks cover repeated text, 1.2/sector-scope ownership, menu,
station, loss intent, missing/malformed and stale-generation notes, explicit
unknown death data, respawn and reset. Five compiled semantic wrong variants must
fail. These tests do not open Unity Editor, a network socket, player, real HUD,
GUI/font metrics or a live game. See
[native runtime contract](../../native/parity/NOTICE-RUNTIME-CONTRACT.md).

The registration oracle additionally executes original `server.js` enter/info/
sendStart/bcast and browser existing-ID add guard under isolated IO/ship stubs. It
replays match -> nw -> nw -> own e:add into installed Game/bridge (not a copied
shipping Game), proving exact-b5's first-accepted-own-m owner reference failure
before the fix. Negatives keep manual/unpublished replacement, retired reuse,
forged prior, stale transport/ABA, new spawn, malformed ID/spawn scope, death
and same-text publications from regaining a stale owner. No test claims actual
server/player frame timing or screen pixels.
