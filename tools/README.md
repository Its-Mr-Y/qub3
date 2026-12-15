# Tooling

The stable game/build entry points remain at the repository root: `server.js`, `build.cjs`, `build.py`, `testers.js` and `admin.js`. Ordinary builds need no asset regeneration.

## Portable tools included in the review repository

| Tool | Usage |
| --- | --- |
| Delivery and deployment | `pnpm release`; see [the full deployment process](../docs/deployment.md) for staging, approval, installation and rollback |
| Repository checks (formatting, generated build output) | `pnpm check`; the pre-commit hook runs `node tools/check.cjs --staged` |
| Build a release bundle from `origin/main` (checks, tests, bundle, boot test) | `pnpm release` (always full default regression); output in `release/` |
| Turn on the repository git hooks | `node tools/install-hooks.cjs` (runs automatically on `pnpm install`) |
| Garden Squadron conversion | `node tools/assets/build-garden.cjs <original-model-directory>` |
| Music preparation | `node tools/assets/prepare-music.cjs <menu.wav> <space.wav> [trim-seconds]` |
| Frozen-image comparison | `node tools/review/three-compare.cjs <before-directory> <after-directory>` |

Asset tools intentionally write the checked-in asset outputs under `public/`; use a disposable checkout when experimenting. Original input files are supplied explicitly. The image comparison writes `comparison.json` into the after directory and requires the installed Playwright browser.

## Local archive tools

The development archive additionally retains portable Ally packaging/review in `tools/review/`, and historical release preparation/verification in `tools/release/`. Those depend on retained local release evidence and are not part of the shared GitHub snapshot.

Older deployment scripts, fixed-baseline packagers and the account migration are retained under `tools/legacy/` locally. Their original bytes and historical assumptions are preserved. They are reference material, not commands for packaging or deploying the current checkout. This organization work does not run any release/deployment tool or authorize a deployment.
