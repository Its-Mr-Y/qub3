# Unified GitHub candidate — December 9, 2026

Client build: **65eeefa9da**. This records source-candidate validation. The user
subsequently authorized deployment; see the [completed deployment](github-unified-deployment-2026-12-09.md).
It combines the following five GitHub branch tips. The merge retains their
history; the old feature branch references need not be deleted.

| Branch | Inventoried tip |
| --- | --- |
| `main` | `07d0c72d120dd09c9785f36ddfc7e6d7f2f01f85` |
| `chore/prettier-format` | `87204583e1424de1ffb0a84829db808dbe1c5d41` |
| `fix/malformed-request-crash` | `d8140da552d9bb31cf167e3b710c88da966c6fc4` |
| `refactor/store-extraction` | `29b3d35a7b4f192ea8847ad468f0d68e7d2cf33f` |
| `sync/live-server-20261210` | `05e18776d612d98cf80ff12bb5fdb6b5c98f3228` |

The formatter, crash fix and persistence extraction were already contained in
main. The live-sync branch merged cleanly. Its two referenced media files were
missing from GitHub; the canonical panorama and star image are now tracked,
with SHA-256 hashes in [the asset inventory](../assets.md). Generated production
files reproduce the sync branch's client build.

## Validation

Environment: Windows, Node 24.22.3, pnpm 11.25.0, pinned Prettier 3.10.2 and
Playwright with installed Chrome. Tests use disposable local fixtures.

- `pnpm install --frozen-lockfile` passed.
- `pnpm format:check` passed.
- `node build.cjs` passed, producing `65eeefa9da`.
- **27/27 default regression groups passed in one final run**, including all
  **82 unit tests**, with zero store verification findings and unchanged source.
  Final run: `run-GZxtrQ`; see [machine-readable evidence](github-unified-2026-12-09.json).
- `git diff --cached --check` passed.

The new `hub-skybox` test exercises real authentication/media HTTP routes with
synthetic account data. It checks exact image hashes, image loading, rotating
stars, both graphics modes, Hub-only visibility and procedural fallback when
the images cannot load. Original and enhanced screenshots were inspected.
The monitor test checks that unassigned and historical tester rows are hidden
while registered counts remain correct. The renderer fixture now supplies the
tracked image bytes because its deliberately minimal auth stub has no media
routes; real serving is tested independently by `hub-skybox`.

The existing malformed-request suite checks the crash fix, and persistence
verification remains enabled for every test server. No production service,
configuration, player records, accounts or tester registry were changed.

## Earlier attempts retained

- `run-t52zsS`: the first new skybox fixture timed out because its synthetic
  account lacked a matching tester registry. The fixture was corrected;
  `run-28kfMS` passed with real authentication.
- `run-P2J84A`: 26 of 27 default groups passed, including all 82 unit tests.
  The final renderer group reported 404s for the two sky images because its
  auth stub has no media routes. No runtime fix was required. Source integrity
  passed. The fixture correction is described above.

Local raw evidence is under the candidate checkout's ignored `.test-runs/`
directory. Failed attempts are retained rather than overwritten.

## Scope limits

The optional `--all` suites were not run for this consolidation. Automated
desktop checks do not establish controller/handheld/VR compatibility or
replace multiplayer playtesting. The local-only QoL candidate `7da0ee84e5`
and separate Pulse Laser prototype are not GitHub branches and are not part
of this candidate. Integrate and validate those separately if selected.

No deployment or server restart was performed during the validation described
above; the separately recorded deployment followed afterward. A source checkout requires
dependency installation and deliberate runtime configuration; it contains
no production data or credentials.
