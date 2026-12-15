# Tutorial timeout source/Core regression (source-only)

`Program.cs` runs the existing recorded-session/all-Core tutorial fixture plus
an original-server-shaped `left` timeout. It reads the *real* Session outbound
queue: an accepted tutorial must request Hub once, including the natural 900s
server timeout; explicit skip also requests Hub once. It checks no auto-Hub
from Hub, competitive Arena, an unnegotiated tutorial, a disconnected session,
a stale generation or a duplicate `left`. No Unity Editor/player or 900-second
socket run is implied.

From the repository root with local .NET 8 and prior project dependencies:

```sh
DOTNET=/home/freehand/.local/tools/dotnet8/dotnet
C="$PWD" QUB3_THREE="$PWD/node_modules/three" \
  /home/freehand/.local/tools/node-v24.12.0-linux-x64/bin/node \
  native/tests/TutorialGuideChecks/tutorial-guide-source-oracle.cjs /tmp/qub3-guide-original.json
"$DOTNET" run --project native/tests/TutorialTimeoutChecks/TutorialTimeoutChecks.csproj \
  -- native/fixtures/recorded-session.json /tmp/qub3-guide-original.json
```

Original b126512 fails the first normal-left assertion. The accepted source-only
followup passes 63 assertions. `TUT.min=0` remains server authority; these tests
do not claim original Node verifies five local lesson steps.
