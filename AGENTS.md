# Working in this repository

Rules for anyone changing QUB3, people and coding agents alike. `CLAUDE.md` points here.

## Where the code lives

- **`main` on GitHub is the source of truth.** Production runs a commit of `main`; `docs/status.md` records which one.
- **Never edit files on the production server.** A change that exists only on the server is a bug: copy it into a branch, open a pull request, merge it, then deploy from `main`.
- **Work that exists only on one machine is at risk.** Push unfinished work to a branch, as a draft pull request if it is not ready, so it is backed up and stays close to `main`.

## Making a change

1. Start a branch from an up-to-date `main` (`git fetch` first).
2. Keep each pull request to one purpose. Never mix reformatting with behavior changes.
3. Commit. The pre-commit hook runs `node tools/check.cjs --staged`. Fix what it reports; never bypass it with `--no-verify`. If the hook does not run, run `pnpm install`, which turns it on.
4. Before opening the pull request, run:
   - `pnpm check`: formatting, and the generated client matches its sources
   - `pnpm test:unit`
   - the focused suites for what you touched (table in `docs/development.md`), or `pnpm test` for everything
5. Open a pull request against `main`. CI runs the checks and unit tests on Node 20 and 24; a red check means do not merge.

## Code rules

- **Generated files:** never edit `public/_client.js` or `public/index.html` by hand. Edit the source fragments (`public/_*.js`, `public/_head.html`, `shared.js`, `fishvox.js`, `guidance.js`), run `node build.cjs`, and commit the sources and the rebuilt files together.
- **Formatting:** `pnpm format`. Prettier is pinned; do not change its settings in the same change as code.
- **Node version:** production runs Node 20. Do not use APIs newer than Node 20; CI tests both 20 and 24.
- **Saves:** all persistence goes through `store.js`. When code changes a pilot who may not be in play (match results, admin edits, offline pilots), call `save(tok)` with that pilot's token. Test runs fail on a missed mark.
- **Never commit** saves, tester registries, `.env` files, logs or credentials. `.gitignore` covers the usual paths; check `git status` before committing.

## Deploying

- Build every release with `pnpm release`. It refuses unless the checkout is clean and exactly `origin/main`, verifies successful CI, runs the checks and full default regression suite, bundles the runtime files with a `release.json` manifest into `release/`, and boots the bundle to confirm it. Do not repeat these steps by hand, and do not build releases from a working folder any other way.
- Deploy only a bundle from `pnpm release`, for a commit that has passed CI.
- After deploying, `/api/version` on the server must report that commit with `"unchanged": true`. `false` means files on the server differ from the release: find out why, and fix it through `main`.
- Deploying needs the owner's explicit go-ahead for that release.
- Record the deployed commit and build in `docs/status.md`.
- Follow `docs/deployment.md` for artifact preparation, staging, approval, verification and code-only rollback. Never restore player data as part of code rollback. The delivery workflow prepares artifacts only; it does not authorize or perform a deployment.

- Every deployment uses `pnpm release`, then `pnpm deploy stage` and `pnpm deploy apply` as documented. Do not substitute ad-hoc copying or service restarts.
