# Tests and tooling organization

The GitHub source root now contains **20 tracked files**, down from 86. Runtime and build entry points remain in place.

- Existing test sources are grouped under `tests/unit`, `tests/integration`, `tests/browser`, `tests/performance`, `tests/protocol` and `tests/fixtures`.
- The runner retains their original disposable execution layout, rejects destination collisions, checks test bytes and writes a source-path map for debugging.
- Asset utilities are under `tools/assets`; image comparison is under `tools/review`.
- Historical Python tests, fixed-baseline packagers and deployment helpers remain in the local archive under `tests/legacy` and `tools/legacy`. They are excluded from this shared review repository.
- `node build.cjs`, `node test-support/run.cjs`, `--unit` and named `--suite` commands remain supported. `--all` adds every registered optional suite.

All 66 existing test/fixture Git blobs and all 42 baseline runtime/build/asset files are unchanged. [Validation](validation.md) records all 40 groups passing across the full run and focused rerun and the isolated build check. This commit does not include concurrent rendering work or a game deployment.
