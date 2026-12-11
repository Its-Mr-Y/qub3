# Developer setup

## Requirements

- Node 24 and pnpm 11.25.0 (see `package.json`). Production runs Node 20.19, so code must keep working there; CI tests both.
- A WebGL 2 browser for interactive play.
- Install Playwright Chromium for browser tests. The Windows launcher uses the headless shell and simulates pointer-lock acquisition, release and events in each test page. Chromium can clip the physical mouse when a natively locked viewport resizes, even in headless shell. Linux CI covers native browser pointer lock. On other platforms, set `CHROME_PATH` to override the pinned Chromium executable.

From the repository root:

```sh
pnpm install --frozen-lockfile
node build.cjs
```

`build.cjs` is the canonical assembler. `build.py` delegates to it. It writes `public/_client.js` and `public/index.html`; edit their source fragments instead. Generated files are included so the test runner's source-integrity check has a baseline.

## Formatting

JavaScript and CSS are formatted with Prettier (pinned in `package.json`, settings in `.prettierrc.json`). Run `pnpm format` before committing.

`pnpm check` verifies formatting and that the generated client matches its sources (it rebuilds and compares). `pnpm install` also turns on the pre-commit hook in `.githooks/`, which runs the same checks on the files being committed. CI (`.github/workflows/ci.yml`) runs `pnpm check` and the unit tests on every pull request, on Node 20 and 24. See [AGENTS.md](../AGENTS.md) for the full workflow.

Generated files (`public/_client.js`, `public/index.html`, `public/_garden.js`) and HTML are excluded; see `.prettierignore`. Rebuild with `node build.cjs` after formatting client fragments.

The staged check refuses partial staging of checked files and build inputs before rebuilding. Stage the intended complete files or set those other edits aside first. Unrelated unstaged work is left alone. Hook regression tests run with `node --test tools/check.test.cjs`.

The build and a few browser tests patch the assembled client by exact text (for example the debug `window.__q3` hook). Each patch must match exactly once, so if a formatting or source change moves a target, the build or test fails loudly; update the target string rather than the formatting.

## Run locally

Copy `.env.example` to `.env`. It selects localhost ports 8080/8081, isolated data under `data/local-review`, and a clearly local-only tester password. Node loads this file only with `--env-file=.env`; `pnpm start` alone does not load it.

PowerShell:

```powershell
Copy-Item .env.example .env
New-Item -ItemType Directory -Force data/local-review | Out-Null
node --env-file=.env testers.js init
node --env-file=.env server.js
```

macOS/Linux:

```sh
cp .env.example .env
mkdir -p data/local-review
node --env-file=.env testers.js init
node --env-file=.env server.js
```

Open `http://127.0.0.1:8080/play/`, enter the tester password from `.env`, then create a local game account. This account and its saves belong only to this checkout. Ctrl+C stops the server. Do not copy production saves or registries into it.

Root `site.js` is real authentication. `tests/fixtures/site-stub-for-tests.js` belongs only in disposable fixtures. Email credentials are unnecessary; mail is disabled in the example environment. Steam integration and production download packages are not needed. Optional mail transport is separately provisioned in production.

## Releases

`pnpm release` requires a clean checkout matching current `origin/main` and successful CI for that exact commit. It runs formatting/build checks, release safety tests and the full default regression suite, then packages committed runtime files and boots the actual archive with disposable data. `--full` is a compatibility alias; there is no reduced release-test mode.

Output: `release/qub3-<commit>.tar.gz`, `.tar.gz.json` (runtime hashes/archive digest), and `.tar.gz.ci.json` (CI and successful boot receipt). The shipping tools consume this same format. See [deployment](deployment.md) for prerequisites, staging and separately authorized installation.

`GET /api/version` reports `{build, commit, builtAt, unchanged, changedFiles}`. No manifest means development (`commit: null`); invalid metadata returns HTTP 500. Integrity checks cover listed files and are cached for 60 seconds.

## Tests

```sh
node test-support/run.cjs --unit
pnpm exec playwright install chromium
node test-support/run.cjs
```

The runner creates `.test-runs/run-*/source`, copies source/assets, links installed dependencies, clears inherited game/mail configuration, and uses synthetic data. A lock prevents overlapping runs. Occupied ports cause failure without stopping unrelated processes. Logs and `summary.json` are retained; `.test-runs/latest.json` points to the latest run. The final summary checks source integrity.

Every server a suite starts runs with `QUB3_STORE_VERIFY=1`: each save re-checks every pilot and compares the assembled file with a plain `JSON.stringify`. A pilot changed without `save(tok)` while not in play is recorded in the run's `store-verify.log`, and the suite fails.

| Concern | Focused command |
| --- | --- |
| Save failure behavior | `node test-support/run.cjs --suite=save-safety` |
| Store (saves, change tracking, ledger) | `node test-support/run.cjs --unit` (`store.test.cjs`) |
| Fishing chain protocol | `node test-support/run.cjs --suite=fishing-rope` |
| Authentication/chat | `node test-support/run.cjs --suite=chat-access` |
| First outing | `node test-support/run.cjs --suite=onboarding` |
| Cockpit | `node test-support/run.cjs --suite=cockpit` |
| Graphics configurations | `node test-support/run.cjs --suite=graphics-matrix` |
| Delayed connections | `node test-support/run.cjs --suite=network-review` |

The authoritative suite list is in `test-support/run.cjs`; optional suites are not all included in the default command. Use `node test-support/run.cjs --all` to include every registered optional suite. See [the test folder guide](../tests/README.md) for the source layout and fixture mapping. Run moved suites through the runner: it stages their original root-relative execution layout and records `test-source-map.json`.

## Experiments and limits

Production builds omit `window.__q3`. Debug builds expose instrumentation and belong in disposable fixtures. WebGPU additionally requires `--experimental-webgpu`; normal builds use WebGL even with an old WebGPU URL parameter.

Headless frame samples and simulated latency are diagnostics, not certification of physical devices, international routing, or an unassisted new-player journey. Windows is the environment used for this preparation; the shell instructions do not imply fresh macOS/Linux certification.
