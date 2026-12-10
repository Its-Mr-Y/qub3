# PR #1 crash fix validation — December 9, 2026

Merged `main` at `8fb43e54e474707321ea48bba71605f3962953fe` into the
malformed-request fix branch. Resolved the four formatting conflicts by
formatting the fix with the repository's pinned Prettier configuration.
Relative to main, runtime changes remain limited to safe cookie decoding,
request-target validation, and synchronous HTTP routing error handling.

Environment: Windows, Node 24.22.3, pnpm 11.25.0, installed Chrome.
All tests used the isolated runner and synthetic local data. No deployment.

| Check | Result |
| --- | --- |
| `pnpm install --frozen-lockfile` | Passed |
| `pnpm format:check` | Passed |
| `node build.cjs` | Passed; client remains `dfc094de6b`, generated files unchanged |
| `node test-support/run.cjs --suite=malformed-requests` | All 3 cases passed |
| Same suite with only server.js, accounts.js and site.js replaced by main's versions | All 3 cases failed: malformed cookie reset the connection; subsequent connections were refused |
| `node test-support/run.cjs` | 22/26 groups passed initially; 4 failures detailed below |
| Focused reruns of all 4 failed groups | All passed without source changes |

The initial social and cockpit failures were local port collisions (8180 and
8192). Living-world timed out waiting for the Rim warning, and fishing-browser
timed out looking for the sell-all control. Both passed fresh isolated reruns;
their initial failures are retained and are not presented as a clean full run.
Some rerun attempts stopped at port preflight while another local server held
8198 or 8196; no unrelated process was stopped.

All 26 default groups passed across the initial run and focused reruns. Source
integrity checks passed for every run. Optional `--all` suites were not run.

Local evidence under `.test-runs/` in the PR-resolution checkout:

| Run directory | Evidence |
| --- | --- |
| `run-dZrBZZ` | Focused crash-fix pass |
| `run-g6BiYO` | Expected failure against main's runtime files |
| `run-nxqx9e` | Full run, including original four failures |
| `run-p7QLhL` | Social rerun passed |
| `run-hrRVWj` | Cockpit rerun passed |
| `run-8eyU8N` | Living-world rerun passed |
| `run-TTZKGQ` | Fishing-browser rerun passed |

Each directory retains `summary.json` and per-suite logs. These local artifacts
are ignored by Git; this report records their outcomes for reviewers.
