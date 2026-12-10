# Pipeline decision

Date: 2026-12-10. Worktree: `codex/single-deploy-pipeline`, based on supplied `origin/main` `8a27e0c` (recorded live build `c16c2415f3`). This pipeline supersedes #5 and #6. Implementation and validation are described below. The owner explicitly authorized completion, merge and deployment in the December 10 handoff chat.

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
5. `pnpm deploy apply ... COMMIT` requires the owner's explicit approval of that exact SHA, unchanged inventory/PID, and verified warning/countdown if occupied. A late join on an initially empty server aborts. An occupied server without a tested notice adapter is refused. After a verified warning, the server must become empty; occupancy is checked again after backup, immediately before stopping. It rechecks managed/protected hashes and disk headroom after the countdown, before backup or stop.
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

## Validation and publication

The resumed review passed formatting/generated-build checks, hook setup, and 21 deployment/bundle tests on Windows (one POSIX permissions test is reserved for Linux CI). Tests cover remaining players after warnings, joins during backup, Proxmox transport, protected files, disk space, dependency access, rollback and actual archive boot with real authentication.

The initial complete run passed 55 of 59 runner jobs. A second passed 57 of 59; engine-stealth failed because another local process held port 8368, and fishing-browser also needs its final rerun. The pinned-Chromium run passed 56 of 59 jobs, including fishing-browser; it exposed engine-stealth geometry/reconciliation timing, controller highlight timing and boost-sample timing in test fixtures. The fixtures now hold normal brake input and await the actual expected client/server state while preserving all assertions. All three corrected suites passed their focused reruns (six build/browser jobs), with source integrity preserved. Across the full run and corrected focused reruns, every default suite has passed. A fresh complete run is still required by release preparation after merge. These failures are retained in local logs rather than reported as clean passes. CI must pass on Node 20 and 24 before merge; release preparation independently requires a successful complete default run before any artifact is shipped.

The transport now supports an explicitly inventoried Proxmox container through the existing SSH connection, avoiding additional guest SSH credentials. No gameplay, private skin entitlement, save, or account changes are included. The repository remains private.

This replaces PRs #5 and #6 with one packager and installer. Deployment outcome, exact merge commit, backup and preservation evidence will be written to the requested CODEX-RESULTS-20261210.md handoff after execution.
