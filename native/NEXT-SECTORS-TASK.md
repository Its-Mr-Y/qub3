# Next integration assignment: native sectors and traversal (NOT IMPLEMENTED)

Prepared for the support6.1 coordinator after the station checkpoint is backed up. Start a separate development worktree from the lead's exact station code commit, not8ebc867. You may delegate isolated source/test tasks. Preserve Node/accounts/progression, do not deploy/merge/main/store-upload or access player data. Read AGENTS/current reviewed source/native checklist and journal rules first. Coordinate Editor/player slots; do not touch lead services/processes.

## Ownership proposal

Support coordinator may own **native sector/world rendering + gate traversal** on its own branch. Lead retains station/NativeApp/CoreGame/network integration until an explicit handoff. Supply minimal reviewed patches for those shared files; don't replace them from an old base. First read exact server enter/leave/resume/gate rules and current browser world/cloud/terrain generation. No invented resume or overwritten outside-Hub pilot location. Source exports run offline; no JS interpreter/browser in Unity.

1. Derive versioned1.3 capability proposal for Haven/Drift/Black Rim, gates/world objects/clouds and exact server metadata. Do not merely remove Hub guards. Current1.2/old clients must stay compatible. Keep non-supported weapons/tools/fishing/skills masked until their own native implementations/parity tests exist.
2. Implement source-derived world/cloud/sector/gate rendering, panoramas and existing exact server geometry. Rebase every native presentation system consistently; preserve original voxel ships/materials/moving world. Cap chunks/counts/objects, pool reusable objects, release only unique resources. No terrain approximation that changes collision/prediction.
3. Port non-Hub movement/collision/ship-stat differences to Core with actual executed-browser fixtures, including gate transitions, load/skill handling, bounds, disconnect/ghost/resume/cargo-loss semantics. Outcomes remain authoritative, especially Black Rim loss. Do not advertise a visual flythrough as mining/combat/fishing.
4. Build and run a real Linux player on a NEW disposable server: Hub→Haven/Drift/Rim→Hub by ordinary commands/gates; same-pilot reconnect both before/after transitions with exact synthetic progression/inventory preservation where server rules preserve it. Explicitly test server-defined losses, not a promise of universal no-loss.
5. Record protocol traces, negative old-capability/out-of-order/stale-generation tests, movement/visual/browser references, real frame/CPU/GPU-availability/memory/loading/input-method measurements. Windows module absent, no console inference. Distinguish software-renderer data from target hardware.

Deliver actual source/assets/tests, exact commit, reproducible build instructions and runnable Linux build if available; review-ready evidence and remaining checklist gaps, failed attempts included. Capture after source freeze, then verify source/artifact hashes. Shared journal deposit required. Full original HUD/cockpit/combat/mining/fishing/social/ranked/settings remain separate unaccepted work, not boxes to mark complete because sector assets load.

**Status:** prepared assignment only; no sector capability/server guard expansion is authorized by this document without reviewed implementation/testing. Lead will identify accepted base commit in native/ASSISTANCE-20261211.md.
