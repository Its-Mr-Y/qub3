# Delivery and deployment

This is the repeatable path from reviewed `main` to the existing Linux/systemd service. Preparing an artifact does **not** deploy it. Every production installation or deliberate rollback requires the owner's approval of the exact commit. No production changes were made while adding this tooling.

The implementation follows the [December 9 deployment](validation/qol-pulse-deployment-2026-12-09.md): disk-backed staging, runtime hashes, dependency preservation, warning before restart, graceful save flush, allowlisted installation, public probes and code-only recovery. It does not change service configuration, install dependencies, migrate the database, or copy a development checkout over production.

## Files and trust boundaries

| File | Purpose |
| --- | --- |
| `pnpm release` (`tools/deploy/package.cjs`) | Require clean current `origin/main` and successful CI for that commit; check formatting/build, run the full default regression suite, archive committed runtime bytes and smoke-boot the actual archive |
| `.github/workflows/delivery.yml` | Prepare an artifact after successful main CI, or on manual dispatch; smoke-boot again on production Node 20; upload the archive, SHA-256 manifest, CI receipt and deployment tools |
| `tools/deploy/ship.cjs` | Verify main/CI again, check archive checksum and members, upload over verified SSH to disk-backed `/var/tmp`, inventory, then apply only with an exact approval SHA |
| `tools/deploy/install.cjs` | Host inventory, exclusive deployment lock, backups, install, verification, automatic code-only recovery and explicit rollback |
| `tools/deploy/smoke.cjs` | Health response, login/redirect, shared rules, current artwork/sky assets, malformed-cookie handling and unauthenticated `/ws` rejection |
| `tools/deploy/deploy.test.cjs` | Disposable filesystem/service fixtures for failure handling and data preservation; never contacts production |

Node 24, pinned pnpm and a local Chromium installation are needed for preparation; the target uses Node 20.19+ and systemd. `tar`, OpenSSH and Git are required on the operator machine. The shipping command runs on Windows or Linux. SSH must already reach the intended guest as an authorized root operator (a bastion/ProxyJump is configured in SSH, not embedded in scripts). Do not point it at the Proxmox host instead of the game guest.

Only use artifacts generated from this repository's trusted main CI or the package command. Keep the checksum sidecar with its archive. These are integrity checks, not a cryptographic artifact-signing system. Production credentials and SSH keys stay outside Git and outside GitHub Actions. The delivery workflow has read-only repository/Actions permissions and has no production SSH key or restart step.

## One-time host setup (requires separate operational authorization)

1. Inspect the intended guest and confirm the systemd unit, paths, service account, public hostname, Node version and installed dependencies. Do not infer a guest from an old ID alone.
2. Copy `tools/deploy/host.example.json` to `/etc/qub3-deploy.json`, owned by root and mode 0600. Adjust it to the actual service. The defaults describe the recorded deployment layout. `root`, `data`, `config`, `state` and `stage` must be distinct, non-nested absolute paths without symlinks. The unit must use graceful SIGTERM shutdown with enough time to flush and must use the configured external data path. The script requires a clean systemd exit before changing code.
3. Configure an SSH alias such as `qub3-production`, with the host key already verified. Make a private operator copy of `target.example.json` **outside the checkout**. It names the alias, host configuration file and deployment-state directory. No server address or key is needed in Git.
4. Configure and test `noticeCommand` before deploying with connected players. It is an argv array for an existing host-side broadcast adapter, without shell interpolation. It receives `QUB3_NOTICE_SECONDS` and `QUB3_NOTICE_PLAYERS`, must send the warning to all connected clients in chat/on screen, and must print only JSON such as `{"delivered":true,"recipients":2}` after verified delivery. Nonzero exit, malformed output or insufficient recipients aborts before stopping. Countdown is at least 60 seconds (default 90).

The current game's admin API has no broadcast operation, so this repository deliberately leaves `noticeCommand` empty. **Occupied-server rollout remains gated on implementing/testing that adapter or a separate reviewed admin broadcast endpoint.** An empty server can use this process; a player joining before its final occupancy check aborts it. Occupancy comes from `/api/ladder`'s connection count, not `/find`, which truncates at 50 pilots. There is no new admission gate: players can still reconnect during a warning window. Adding drain mode is a separate runtime follow-up.

Dependencies remain in place, including the production mailer. The installer checks installed package versions, `package.json` dependencies and the exact lockfile; dependency changes stop the rollout and need a separately reviewed dependency procedure. Files not in the runtime allowlist (downloads, unrelated media, operational data) remain untouched. Runtime file removals are not automated in this first version.

## Prepare and inspect

After merging through a PR and waiting for both CI jobs, use a clean checkout at current main:

```sh
pnpm install --frozen-lockfile
pnpm exec playwright install chromium
# Supply GITHUB_TOKEN privately with repository contents/Actions read access.
pnpm release
```

The output is `release/qub3-<40-character-commit>.tar.gz`, its `.json` checksum/runtime manifest, and `.ci.json` evidence. The archive contains allowlisted runtime files (including `release-info.cjs`) plus `release.json`; it excludes tests, tools, docs, saves, tester records, configuration and dependencies. Generated production output must match its sources. A disposable real server boot checks the actual packaged assets and authentication routes. It never creates a production player/account or sends email.

The Actions delivery workflow runs the same process and repeats the bundle boot on Node 20. It only works after these files are merged to main. A newer main commit invalidates an older candidate for shipping; prepare again. Full browser regression failures block artifact publication rather than being silently skipped.

`pnpm release` is the single entry point for operator and CI preparation. `--full` remains accepted for compatibility; the full default regression suite is always required. Both use the same flat archive layout, SHA-256 sidecar and readiness receipt. An archive is published only after its real server boot passes. Shipping requires the receipt to match the archive digest and rechecks current main/CI. There is no production bypass flag.

`GET /api/version` reports `{build, commit, builtAt, unchanged, changedFiles}`. A missing manifest identifies a development checkout (`commit: null`); malformed or unsafe metadata returns HTTP 500. File reads are asynchronous, scans share one in-flight request, and results are cached for 60 seconds. Changed/missing files or symlinks report drift without exposing paths. This verifies files listed in the manifest, not a signature, extra unmanaged files, dependencies, or process memory. Bundle and post-install probes require the exact commit/build and zero changed files.

## Stage, then obtain release approval

```sh
node tools/deploy/ship.cjs stage release/qub3-COMMIT.tar.gz /private/target.json
```

This rechecks current main and CI, checks the archive digest and allowed members, creates a fresh `/var/tmp/qub3-COMMIT` directory and uploads the bundle/tools. Existing staging directories are refused to preserve prior evidence. The host checks all staged hashes, production-client flags, dependencies, disk space and service health; it writes `/var/lib/qub3-deploy/baseline-COMMIT.json`. No service stop or runtime write occurs during this step. `QUB3_DEPLOY_STAGE` selects that candidate's source directory without editing the service config.

Inspect the exact commit, scope, CI/full regression/bundle-smoke results, live baseline, dependency compatibility and outstanding playtest limits. Obtain the owner's explicit approval for that release. Review does not imply deployment authorization.

## Apply the approved release

```sh
node tools/deploy/ship.cjs apply release/qub3-COMMIT.tar.gz /private/target.json COMMIT
```

The host obtains an exclusive deployment lock and reruns preflight. Live runtime hashes and process identity must still match the staged inventory. If occupied, it requires confirmed warning delivery and waits the configured countdown. It checks for drift again, backs up only the managed runtime files, and records which candidate files did not previously exist.

It gracefully stops the service, requires inactive/PID 0/exit 0/success, and checks that the flushed database still contains the existing pilot/account IDs. It backs up the flushed data for disaster recovery, but **never restores that data during code rollback**. It copies candidate runtime files through temporary files and atomic renames while stopped, preserving service ownership; `index.html` is installed last, followed by release metadata. It verifies every installed hash and unchanged data/configuration before starting.

Post-start checks cover public health/authentication/assets, WebSocket rejection, preserved pilot/account IDs and tester registry, configuration/runtime hashes, active service and no additional automatic restarts. The local build ID is corroborated by the complete runtime manifest; it is not treated as a server identity by itself. The script never logs into a production player account.

## Recovery, evidence and cleanup

Any caught install/start/verification failure stops the service and restores only backed-up runtime files, removes candidate files that did not exist before, then starts the old code and checks health. Newer player data remains in place. Failed recovery is reported explicitly and needs operator attention.

If interrupted by a host crash or SIGKILL, a lock/evidence directory remains. Verify the recorded PID is no longer a deployment process before removing only `deployment.lock`. Inspect `receipt.json` and `rollback.json`; never rerun an interrupted installation blindly. For an approved manual rollback on the guest:

```sh
node /var/tmp/qub3-COMMIT/tools/install.cjs rollback /etc/qub3-deploy.json /var/lib/qub3-deploy/backup-TIMESTAMP-COMMIT COMMIT
```

Rollback validates every backup hash before stopping the running service, then requires the same clean shutdown as installation. It warns connected players through the same adapter. It does not restore saves, accounts, sessions, tester records, ledger, configuration, dependencies or downloads. Verify public probes again after a manual recovery. Missing/corrupt backups are a stop condition, not permission to restore a stale database.

The backup contains `receipt.json`, `rollback.json`, runtime files, `data-hashes.json` and a private `data-flushed/` copy. Keep these root-only; never commit the data backup, baseline or production receipts without reviewing/redacting them. Record the successful commit/build, time, verification, backup path and limitations in `docs/status.md` and a new `docs/validation/` report through a documentation PR. The script does not automatically claim a release in Git.

Retain the prior good runtime backup and the current evidence. Storage retention is manual in this first CD iteration; no broad `rm`, `rsync --delete`, dependency reinstall or production-data pruning is part of deployment.

## Verification of this change

Run `node --test tools/deploy/deploy.test.cjs`, `node tools/check.cjs` and `node test-support/run.cjs --unit`. Both CI runtime versions run the failure tests. The local review also packaged current main and smoke-booted the resulting 53-file archive with real authentication and disposable data. No production service/SSH execution, real systemd rollout, notice adapter or GitHub delivery artifact run was performed during implementation. Those operational prerequisites remain explicit before first use. See [the consolidation review](validation/release-consolidation-2026-12-10.md) for subsequent integration evidence.
