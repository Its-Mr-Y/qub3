# Original project/license Journey — isolated source leaf

`original-oracle.cjs` extracts and executes **the reviewed browser's actual**
`public/_partB.js` `renderProjects()` function over six synthetic authoritative
profile states (empty, selected/count clamp, complete with one owned hull,
rewards unavailable, claimed hull, both license hulls already owned). It also
asserts the original `_partC.js` selected-key toggle expression. The committed
fixture `original-browser-cases.json` contains the original DOM button/key/
pressed/caption/reward/message outputs, not invented UI copy. All source catalog
names, requirements and destination/risk text come from the unchanged reviewed
`service-catalog.json`, exported from `shared.js`.

Run from repository root with the shared compiler-four limiter:

```sh
NODE=/path/to/node DOTNET=/path/to/dotnet
"$NODE" native/tests/BacklogProjectLicenseJourney/original-oracle.cjs > /tmp/qub3-original-projects.json
cmp /tmp/qub3-original-projects.json native/tests/BacklogProjectLicenseJourney/original-browser-cases.json
DOTNET_PROCESSOR_COUNT=1 python3 /path/to/run-limited.py "$DOTNET" run \
  --project native/tests/BacklogProjectLicenseJourney/BacklogProjectLicenseJourney.csproj \
  -p:UseSharedCompilation=false -- native/Unity/Assets/Resources/service-catalog.json \
  native/tests/BacklogProjectLicenseJourney/original-browser-cases.json
```

`ProjectLicensePresentation` is a read-only detached accepted-profile projection.
It presents the original three project cards, text, ordered source counter labels,
selected/completed states, actual null unpin intent, completed/done messages,
owned-hull filtered permanent license choices and **false-only** reward-disabled
state. Invalid/incomplete profile stays unavailable; no local counts, hulls or
rewards are granted or persisted. `NativeProjectLicenses` is a Journey IMGUI
callback adapter; proposed host wiring remains **unapplied**. The host must route
intents through existing `StationUI.Send`/authoritative `Game.Service` guards,
not direct transport. Server-side license eligibility/save remains authoritative.
No actual Editor import, player, Windows runtime, visuals or server acceptance is
claimed by the focused .NET compiler test.
