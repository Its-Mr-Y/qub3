# Pipeline decision

Date: 2026-12-10. Worktree: `codex/single-deploy-pipeline`, based on supplied `origin/main` `8a27e0c` (recorded live build `c16c2415f3`). This pipeline supersedes #5 and #6. Implementation and local validation are described below; publication still depends on writable Git metadata.

## Decision and comparison

Keep PR #6 (`d8e9352`, `codex/deployment-pipeline`) as the implementation base, selectively copied onto current main. Adopt PR #5's convenient `pnpm release` command name as an alias for that one packager. There is no second release script or archive format.

| Concern | PR #5 (`8511b3e`) | PR #6 (`d8e9352`) | Final choice |
| --- | --- | --- | --- |
| Preparation | Clean fetched main; checks and selected suites, optional full suite | Clean fetched main, successful CI, full default suite, committed-byte archive | #6 |
| Identity | Per-file SHA-256 manifest and `/api/version`, refreshed at most once a minute | Per-file manifest, archive digest, CI evidence and host/runtime verification | #6; no server/API change |
| Delivery | Shipping explicitly left for later | SSH staging, exact-SHA approval, baseline/PID drift checks and exclusive lock | #6 |
| Recovery | No installer or rollback | Graceful stop/data snapshot, code-only automatic rollback and receipts | #6, strengthened |
| Protected files | Broad root/public inclusion | Allowlist still included site/testers/monitor/soon | Explicit exclusions in packaging, manifests, installation and rollback |
| Dependency access | Disposable bundle boot | Version/lockfile checks, but root-side access insufficient | Run `require('three')` as `qub3`, before stopping and again before starting |
| Disk/backup | No host installation step | State-directory managed-code backup and estimated space | Full runtime-tree sibling backup plus flushed data snapshot, `df -h /`, minimum 350 MiB and size-based headroom |

PR #5 is based on an older main. Its whole-tree diff includes unrelated later-main omissions; none were imported. Its `/api/version` is useful observability but is unnecessary for this deployment task and would add runtime scope. PR #6 already supplies the required manifest/hash approach and recovery structure. No gameplay, balance, Steamworks, durability/wear, generated client, protected script, or live-status changes were made.

## Final pipeline, step by step

1. `pnpm release` fetches main and requires a clean checkout at its exact commit plus successful GitHub push CI. It runs checks, hook/deployment fixtures and the full default suite. It creates one committed-byte archive, its archive/per-file SHA-256 manifest, and CI evidence; boots that archive in an isolated local fixture. GitHub delivery CI repeats the boot on Node 20 and only uploads artifacts.
2. `pnpm deploy stage` rechecks current main/CI, validates sidecar paths, verifies the archive digest and archive member allowlist, then stages through verified SSH. The host uses a deployment lock and records the service PID and runtime/protected hashes.
3. Preflight prints `df -h /` and checks free bytes on `/`, the runtime/backup and state filesystems. It refuses below the larger of 350 MiB or runtime + data + staged bytes + 64 MiB headroom. The check repeats immediately before backup.
4. It requires unchanged dependencies/lockfile, an active healthy service, and systemd `User=qub3`. From `/opt/qub3`, it executes `node -e "require('three')"` through `runuser -u qub3` (also `ws`, and the mailer when configured). Unreadable root-owned directories fail before stopping.
5. `pnpm deploy apply ... COMMIT` requires the owner's explicit approval of that exact SHA, unchanged inventory/PID, and verified warning/countdown if occupied. A late join on an initially empty server aborts. An occupied server without a tested notice adapter is refused. It rechecks managed/protected hashes and disk headroom after the countdown, before backup or stop.
6. It creates the private `/opt/qub3.bak-pre-<short-commit>-<timestamp>/runtime` backup of the full runtime tree, preserving symlinks, and verifies managed-file backup hashes. It stops gracefully, requires a clean exit, validates pilot/account IDs, and makes a hash-verified `data-flushed/` snapshot before installing anything.
7. It installs allowlisted files by temporary-file/atomic rename, with explicitly readable 0755 new directories and 0644 files. It installs the generated index last and release metadata afterward. It verifies all managed hashes and unchanged data/configuration/protected files.
8. It repeats the dependency probe as `qub3` from the installed runtime before starting. After start, HTTP/public authentication/assets/WebSocket smoke checks must pass. Repeated local health/status sampling requires active service, stable nonzero PID and zero automatic restarts; preserved pilot/account/tester state and runtime/configuration hashes are checked again.
9. On caught installation/start/health failure, it stops, verifies and restores only backed-up managed code, removes new managed files, probes dependencies as `qub3`, restarts and checks health/stability. It never restores player data. It records recovery success/failure and exits nonzero for the failed deployment.

Protected files are excluded even if a staged directory contains them. Forged manifest or rollback entries are rejected. The entire `public/monitor-app.js` stays unchanged, and preflight requires `.filter(t => t.registered && !/^tester-\d+$/i.test(t.label))`. `site.js`, `testers.js`, `soon.html`, `steam.env`, `/opt/qub3/downloads`, `/etc/qub3`, `/var/lib/qub3`, dependencies and the systemd unit are never overwritten by installation or code recovery. The service's normal save writes are distinct from installer writes.

The full runtime backup includes protected files for disaster inspection, but recovery deliberately never copies them back. External symlink targets are not included. No backup pruning is automated. Hard interruption (host crash/SIGKILL) requires receipt/lock inspection and approved recovery. The pipeline does not provision dependencies or a notification adapter.

## How to run

After this change is validated, committed, reviewed, merged to main and passes CI, prepare from a clean current-main checkout:

```sh
pnpm install --frozen-lockfile
pnpm exec playwright install chromium
# GITHUB_TOKEN supplied privately for read-only main/CI verification
pnpm release
```

For a future, explicitly authorized release, configure the private host/SSH target described in [docs/deployment.md](docs/deployment.md), then:

```sh
pnpm deploy stage release/qub3-COMMIT.tar.gz /private/target.json
# Inspect evidence and obtain approval for this exact commit.
pnpm deploy apply release/qub3-COMMIT.tar.gz /private/target.json COMMIT
```

Do not use ad-hoc copying, deployment from a branch, or a second script. Approved manual code rollback is documented in `docs/deployment.md`. `AGENTS.md` now requires this pipeline for every deployment. No deployment commands above were run during this task.

## Local validation (in progress)

Windows, Node 24.22.3, pnpm 11.25.0. Missing pinned packages were installed in an ignored local dependency workspace, then only missing package links were added to the existing `node_modules`. The original directory was retained. Chromium was installed under `.local-review/browsers`. Local script invocations set `pnpm_config_verify_deps_before_run=false` to prevent pnpm from proposing wholesale replacement of the copied modules directory; all checks and test bodies execute normally.

- `pnpm check`: passed formatting and generated-build checks.
- `pnpm test:unit`: 5 runner jobs passed, 0 failed; 100 Node tests passed, 0 failed, plus physics/world-route assertions.
- `pnpm test:deploy`: 19 passed, 0 failed, 1 skipped (POSIX permissions test on Windows; enabled in Linux CI).
- `node --test tools/check.test.cjs`: 1 passed, 0 failed.
- `pnpm test`: second complete run in progress, following isolated successful reruns of the initial four failures. Final counts will replace this note.

The first full run completed with 55 runner jobs passed and 4 failed. Save-safety hit reused localhost ports; its fixture now selects available ports per subprocess and waits for output closure. The engine-stealth, pulse-beam, and controller-overlay browser checks failed in that run, then each passed unchanged in an isolated rerun. No gameplay assertions were weakened and no game/balance code was changed.

The deployment tests cover protected files on successful installation and failed-health recovery; forged manifest, sidecar and rollback paths; the required monitor filter; disk headroom before backup and after countdown; exact service-user dependency command/cwd; failed dependency probes before restart; HTTP and restart-loop recovery; recovery-failure receipts; and preservation of newer data. The actual archive is also inspected for protected-file exclusion and booted locally with real authentication and matching public assets.

## Publication status

The requested push/PR update authorizes publishing this branch and opening a PR that supersedes #5 and #6, with this document as the PR body. The current session nevertheless marks `.git` read-only: fetch cannot write `FETCH_HEAD`, staging cannot create `index.lock`, and hook setup cannot update Git configuration. `gh auth status` cannot read its existing sign-in configuration under this sandbox. No commit, push, or PR has been created. These permission restrictions cannot be repaired by changing repository code.

No server connection, deployment, service restart, merge, PR closure, gameplay, balance, or gear durability change was performed.

Generated by Claude Code / Codex
