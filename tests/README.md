# Test source layout

Run suites from the repository root with `node test-support/run.cjs`. The suite names and normal commands are unchanged.

| Folder | Contents |
| --- | --- |
| `unit/` | Rules, geometry, progression and deterministic checks |
| `integration/` | Server startup, save safety and protocol/integration checks |
| `browser/` | Playwright gameplay, authentication, interface and renderer checks |
| `performance/` | Graphics matrix, load, latency/jitter and pacing measurements |
| `protocol/` | WebSocket scenarios and the legacy protocol-suite driver |
| `fixtures/` | Synthetic helpers and fixture-only authentication |

Historical Python checks are retained under `tests/legacy/python/` in the local development archive, outside the GitHub review snapshot. They are not part of the supported runner.

## Commands

```sh
node test-support/run.cjs --unit
node test-support/run.cjs
node test-support/run.cjs --suite=cockpit
node test-support/run.cjs --suite=flight-qol
node test-support/run.cjs --suite=engine-stealth
node test-support/run.cjs --suite=pulse-beam
node test-support/run.cjs --suite=flight-shadows
node test-support/run.cjs --all
```

The default command runs the standard regression groups. `--all` also runs every registered optional suite, including graphics/load measurements and the experimental WebGPU checks. It can take considerably longer and needs a capable browser/GPU. It does not mean every retained historical script is a current release gate. The registered suite list is in `test-support/run.cjs`.

## Source folders versus execution fixtures

The existing suites assume that their working directory, imports and `__dirname` point to a disposable game root. Their source bytes and assertions were preserved during organization. `test-support/stage-tests.cjs` copies the grouped JavaScript tests into `.test-runs/run-*/source/` beside the staged runtime. This execution layout is deliberate; do not invoke a moved test directly from its source folder.

Each run writes `test-source-map.json`, linking a staged filename back to its source path and SHA-256. Use that map when a stack trace points into the disposable root. Test basenames must be unique across groups. Duplicate names and collisions with runtime files are rejected before any test input is copied.

`tests/fixtures/site-stub-for-tests.js` is excluded from general staging. The runner alone selects it for ordinary gameplay fixtures and restores real root `site.js` for authentication suites. Source/runtime integrity checks also cover the test inputs and runner support files.

When adding a suite, place its source in the appropriate folder and register it in `test-support/run.cjs`. The runner's arguments use the staged basename, not the grouped source path. Keep generated data in the disposable fixture. The staging safeguards have separate tests in `test-support/staging.test.cjs`.

## Software rendering in CI

Linux CI sets `QUB3_SOFTWARE_WEBGL=1` and runs `node test-support/check-browser.cjs` before the full suite. This explicitly opts the shared browser launcher into SwiftShader for trusted local fixtures, verifies WebGL 2 rendering, and leaves native developer launches unchanged. It is not a hardware performance or physical-device test. Use the same environment setting locally to reproduce CI rendering.

Selected gameplay fixtures use the existing low preset and 0.5 render scale in software mode. Dedicated renderer quality checks retain their explicit settings. Coasting uses acknowledged simulation time; CPU-only fishing-bite and cockpit-cooldown observation deadlines account for slower input-driven simulation. Native fixture settings and those deadlines are unchanged. Run the full native suite as well when validating renderer changes; a software pass does not certify hardware performance.
