#!/usr/bin/env bash
# Portable offline-only Core check. Set QUB3_SOURCE when running outside a repository.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
repo=${QUB3_SOURCE:-$(cd "$here/../.." && pwd)}
[ -f "$repo/native/Unity/Assets/QUB3/Core/Game.cs" ] || { echo 'Set QUB3_SOURCE to the checkout root' >&2; exit 2; }
export QUB3_SOURCE="$repo"
DOTNET=${DOTNET:-dotnet}
NODE=${NODE:-node}
"$NODE" "$here/tools/pins.cjs"
"$NODE" "$here/tools/oracle.cjs"
"$NODE" "$here/tools/geometry.cjs"
"$NODE" "$here/tools/clock-oracle.cjs"
"$NODE" --test "$here/tools/death-browser.cjs"
Qub3Source="$repo" "$DOTNET" run --project "$here/CombatChecks.csproj" --nologo -v:q \
  -p:RestoreIgnoreFailedSources=true
# Catch writes to read-only source while compiling/running (concurrent lead edits fail closed).
"$NODE" "$here/tools/pins.cjs"
echo 'PASS portable combat source pins, immutable browser oracles, and actual Core C# checks'
