# Actual Core pending input across own-spawn transitions

`Program.cs` compiles **all** installed Core (`Game`, `Session`, `Predictor`, `World`), accepts only synthetic original fixtures and current original-JS-exported strict metadata, never calls `Session.Run` or sends a packet on a network socket. The original browser exporter is invoked by `export-strict-worlds.cjs`; each exported voxel buffer and body pose must match original `native/fixtures/sector-movement.json` before any Core test. The generated JSON is disposable output, not a checked-in golden.

From repository root with installed read-only `node_modules`, pinned Node and cached .NET 8 dependencies:

```bash
node tests/RespawnBatchChecks/export-strict-worlds.cjs /tmp/qub3-respawn-strict-worlds.json
DOTNET_PROCESSOR_COUNT=1 python3 /path/to/lead/run-limited.py "$DOTNET" build tests/RespawnBatchChecks/RespawnBatchChecks.csproj -c Release -m:1 -p:UseSharedCompilation=false
DOTNET_PROCESSOR_COUNT=1 python3 /path/to/lead/run-limited.py "$DOTNET" tests/RespawnBatchChecks/bin/Release/net8.0/RespawnBatchChecks.dll "$PWD" /tmp/qub3-respawn-strict-worlds.json
```

The fixture exercises ordinary same-spawn queued-input + ACK, accepted own-spawn change with one unsent old command, delayed old-spawn ACK, two new sequence-ordered inputs, denied mining not becoming a gun shot, next-MID epoch and same-pilot reconnect. It checks only offline Core semantics, not live latency or player input. Does not alter original browser/Node/game authority.
