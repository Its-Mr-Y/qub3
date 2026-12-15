#!/bin/bash
# Signs in over real TLS under Unity's OWN Mono with the actual Session.cs and accounts.js, then
# proves /ws arrives signed in. .NET 8 cannot show this: its CookieContainer treats wss as secure.
# Usage: run.sh <Unity Editor dir> <dotnet> <Newtonsoft.Json.dll from the Unity package> <dir with node_modules/ws>
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.." && pwd); here="$root/native/tests/SecureEndpointMono"
mono="$1/Data/MonoBleedingEdge"; api="$mono/lib/mono/unityjit-linux"; dotnet=$2; modules=$4
work=$(mktemp -d); trap 'kill $server 2>/dev/null || true; rm -rf "$work"' EXIT; server=
cp "$3" "$work/Newtonsoft.Json.dll"; cd "$work"
openssl req -x509 -newkey rsa:2048 -nodes -keyout k.pem -out c.pem -days 2 -subj /CN=localhost -addext subjectAltName=DNS:localhost 2>/dev/null
csc=$(ls -d "$(dirname "$(readlink -f "$dotnet")")"/sdk/*/Roslyn/bincore/csc.dll | tail -1)
"$dotnet" "$csc" -nologo -nostdlib -noconfig -langversion:9 -r:"$api/mscorlib.dll" -r:"$api/System.dll" -r:"$api/System.Core.dll" \
  -r:"$api/System.Net.Http.dll" -r:"$api/Facades/netstandard.dll" -r:Newtonsoft.Json.dll -out:check.exe \
  "$here/Program.cs" "$root/native/Unity/Assets/QUB3/Core/AccountApi.cs" "$root/native/Unity/Assets/QUB3/Core/Session.cs" \
  "$root/native/Unity/Assets/QUB3/Core/NativeFeedbackApi.cs" "$root/native/Unity/Assets/QUB3/Core/NativeFeedbackDraft.cs" </dev/null
node "$here/server.cjs" "$root" "$modules" > server.log 2>&1 </dev/null & server=$!
for _ in $(seq 100); do grep -q PORT= server.log && break; sleep .1; done
url="https://localhost:$(sed -n 's/PORT=//p' server.log)/"
export HOME="$work/home" MONO_PATH="$api:."; mkdir "$HOME" # private trust store, never the user's
if "$mono/bin/mono" check.exe "$url" </dev/null > untrusted.log; then echo "FAIL untrusted certificate accepted"; exit 1; fi
grep -q CERTIFICATE_VERIFY_FAILED untrusted.log
"$mono/bin/mono" "$mono/lib/mono/4.5/cert-sync.exe" --user c.pem </dev/null >/dev/null
"$mono/bin/mono" check.exe "$url" </dev/null | tee trusted.log
grep -q '"ok":true' trusted.log; grep -q 'cookie=true account=secureone' server.log
echo "PASS untrusted certificate refused; Secure session cookie reaches wss under Unity Mono"
