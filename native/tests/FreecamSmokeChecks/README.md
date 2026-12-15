# Development-only freecam player observer — source checks

This directory compiles the **installed actual Core** (C# 9, .NET 8). It tests the observer's pure configuration/scope/neutrality/dispatch guards and six separately compiled semantic mutations. The source boundary check asserts the runtime observer uses ordinary input, a post-start authenticated host, current world/ACK and camera draw, and never calls `Step`, modifies a pose, or invents a packet/outcome.

```sh
source /tmp/qub3-lead-env.sh
export C="$PWD" # reset inherited lead worktree path
"$DOTNET" run --project native/tests/FreecamSmokeChecks/FreecamSmokeChecks.csproj -p:NoIncremental=true
node native/tests/FreecamSmokeChecks/negative-guards.cjs
node native/tests/FreecamSmokeChecks/observer-source.cjs
node native/tools/freecam-host-contract.cjs
```

These checks **do not compile Unity Runtime or pass the native player**. The lead alone builds/runs a development Unity player against a new disposable Node instance on a non-18080 loopback port. Required player flags: `--native-server http://127.0.0.1:<unused-non18080-port> --native-sectors --native-freecam-smoke --profile-native`. Set `QUB3_NATIVE_CAPTURE_DIR` to a writable disposable output directory. A `native-freecam-smoke.json` with `passed: true`, phase checks, captures, zero Unity errors and `physicalInputAccepted: false` is necessary but not a claim of hardware or screenshot pixel approval. Read the HANDOFF/STATUS in the worker's output before running.
