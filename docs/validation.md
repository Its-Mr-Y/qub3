# Validation

## Test and tooling organization — December 9, 2026

The final verification ran in the isolated GitHub review checkout on Windows, Node v24.22.3, pnpm 11.25.0.

| Check | Result |
| --- | --- |
| Production build | Reproduced client `7be7b9d46d` from a disposable checkout of the staged Git tree |
| `node test-support/run.cjs --all` | 39/40 groups passed in the full run; fishing-browser passed on a focused rerun with identical source and assertions; source integrity passed in every completed run |
| Staged Git checkout | Build and all four `--unit` groups passed |
| Existing tests/fixtures | All 66 moved Git blobs unchanged |
| Runtime/build/assets | All 42 baseline files unchanged in this GitHub update |
| Staging safeguards | Three checks cover byte preservation, auth exclusion, runtime overwrite prevention and duplicate basenames |
| Asset tools | Synthetic model/audio inputs produced byte-identical outputs to the original helpers from an unrelated working directory |
| Image tool | Identical-image control passed from its new location |
| Documentation | Current relative links and Git whitespace checks passed |

[Machine-readable evidence](validation/test-layout-2026-12-09.json) contains suite results, runtime hashes and the test-source map. Test entries distinguish the bytes tested on disk from the Git blob identity; Git normalizes line endings in two pre-existing test files. [Test organization](../tests/README.md) explains how source paths map into disposable execution fixtures.

An earlier run in the shared development checkout completed 29 groups successfully before being stopped because another task changed rendering source there. Those unrelated edits were preserved and excluded from this GitHub update. The isolated full run and focused rerun above are the final evidence; the interrupted run is not counted as a successful full run.

The existing Three.js CommonJS deprecation warning remains. Optional rendering/network tests are local diagnostics, not certification of physical handhelds, VR or real international routing. No production service was accessed or deployed.

The full run was **not a clean pass**: the fishing browser scenario timed out after 10 seconds while waiting for gas towing. Its crafting and chain-render checks had passed. The focused rerun passed with identical runtime and test hashes; no timeout, assertion or gameplay code was changed. Both attempts are recorded in the evidence. This appears timing-sensitive and remains useful feedback for reviewers.

## Earlier review preparation

Before this folder reorganization, the snapshot independently installed the pinned dependencies, passed 25 default groups and completed the documented real-auth local quickstart (synthetic account, authenticated game, engine/audio/art requests). That preparation also removed duplicate test audio while retaining original assets and local release evidence.
