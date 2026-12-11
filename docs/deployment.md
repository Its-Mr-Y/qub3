# Single deployment pipeline

Every deployment uses `pnpm release` followed by `pnpm deploy stage` and `pnpm deploy apply`. No ad-hoc checkout copies, rsync, dependency installs, or service restarts are part of delivery. Automatic recovery and approved manual code rollback use the same installer. The GitHub delivery workflow only prepares artifacts; it has no production credentials or deployment step.

## What is protected

The archive and installer reject `site.js`, `testers.js`, `soon.html` (including `public/soon.html`), `steam.env`, downloads, and the entire `public/monitor-app.js`. Preserving the whole monitor script preserves its required expression:

```js
.filter(t => t.registered && !/^tester-\d+$/i.test(t.label))
```

The installer requires that expression in the live monitor script. It fingerprints protected files and downloads and refuses drift. `/etc/qub3` and `/var/lib/qub3` are read only to the installer; the service may continue its normal save writes. The service unit and `node_modules` are never replaced. Neither automatic nor manual rollback restores data, configuration, protected scripts, or dependencies.

The allowlist applies to packaging, staged manifests, destination paths, and rollback metadata. Hashing a forbidden path does not authorize it. Paths containing traversal, symlinks in managed destination components, and links/special files in shipped archives are refused. Existing unrelated files are retained; runtime removals are not automated.

## Prepare

Use a clean checkout at current `origin/main`, after both CI versions have passed. Node 24, pnpm 11.25.0, Git, tar and Chromium are required locally. Supply `GITHUB_TOKEN` privately with repository/Actions read access.

```sh
pnpm install --frozen-lockfile
pnpm exec playwright install chromium
pnpm release
```

Preparation fetches main, checks the clean exact commit and successful push CI, runs formatting/build checks, hook/deployment tests and the full default suite, then archives committed allowlisted bytes. It writes `release/qub3-COMMIT.tar.gz`, `.tar.gz.json` (SHA-256 archive digest and per-file manifest), and `.tar.gz.ci.json`. It extracts and boots the actual archive with disposable data and real authentication. Only this disposable fixture receives committed copies of the excluded `site.js` and `testers.js`; they never enter the installation archive. The host checks its own preserved copies through post-install probes. Delivery CI repeats the bundle boot on Node 20.

These checks establish integrity, not artifact signing. The original PR #5 archive layout is superseded by this single format. Both the operator command and GitHub workflow use the same packager. `--full` is accepted for compatibility; full default regression is always mandatory. Archives are published only after successful boot, and shipping requires a matching readiness receipt and embedded/external manifests.

`GET /api/version` returns `{build, commit, builtAt, unchanged, changedFiles}`. Missing metadata means development (`commit: null`); malformed/unsafe metadata returns HTTP 500. File reads are asynchronous and share a single in-flight scan, with results cached for 60 seconds. Missing/modified listed files and symlinks report drift without exposing paths. This checks manifest-listed disk files, not signatures, extra unmanaged files, dependencies or process memory. Protected host-owned files are excluded from the manifest and verified separately by the installer. The real bundle boot and post-install probes require the expected commit/build and zero changed files.

## Host prerequisites

Provisioning is separate, explicitly authorized operational work. Host setup is limited to the private deployment configuration and the existing verified SSH connection.

- Review `tools/deploy/host.example.json` and provision a root-owned mode-0600 `/etc/qub3-deploy.json`. Defaults: `/opt/qub3` runtime, `/var/lib/qub3` data, `/etc/qub3` configuration, `/var/lib/qub3-deploy` state. Paths must be distinct, non-nested and without symlinks. The service user must be `qub3` and match systemd's `User` property. The service must use the external data directory and flush gracefully on stop.
- Use Linux, systemd, Node 20.19+, `runuser`, `df`, tar and SHA-256 tools. The installer runs as root and explicitly drops privileges for dependency probes. Its Node executable must be accessible to `qub3` and match the service's runtime version.
- Keep the existing dependencies, including any mailer. Dependency version or lockfile changes abort deployment; this pipeline does not reinstall packages.
- Configure an already verified SSH alias and a private copy of `tools/deploy/target.example.json` outside Git. For direct guest SSH, omit `containerId`. For an existing Proxmox connection, set the explicitly inventoried `containerId` and an optional absolute `sshConfig` path in the private target JSON. The pipeline uses `pct exec`/`pct push` through that host and removes temporary host uploads; it does not provision a guest SSH key.
- If the guest reaches the site's TLS proxy through a private interface, set `publicProbeIPv4` in that private target to the verified proxy address. Only the installer resolves the public site's hostname through that interface. HTTPS and WebSocket probes still verify the site's certificate. Repeat the public smoke from outside the guest after deployment.
- Configure and test `noticeCommand` before an occupied-server release. It is an argv array receiving `QUB3_NOTICE_SECONDS` and `QUB3_NOTICE_PLAYERS` and must return verified JSON such as `{"delivered":true,"recipients":2}`. The countdown is 60-3600 seconds. The default is empty: occupied deployments fail closed until an adapter is provisioned. Players must leave after the warning: any remaining player or late join aborts before stopping. Occupancy is checked again after backup. There is no admission/drain gate, so the final check and stop are not atomic.

## Stage and apply

These commands describe future, explicitly authorized operations; running tests does not authorize them.

```sh
pnpm deploy stage release/qub3-COMMIT.tar.gz /private/target.json
# Inspect inventory/evidence and obtain the owner's approval for this exact SHA.
pnpm deploy apply release/qub3-COMMIT.tar.gz /private/target.json COMMIT
```

1. Shipping rechecks current main, successful CI, archive digest, readiness receipt, matching embedded/sidecar manifests and exact allowed archive members. It validates the sidecar manifest's paths before using them to authorize archive directories. It uploads to a fresh `/var/tmp/qub3-COMMIT` directory through strict host-key-verified SSH. Staging never stops the service.
2. The host takes an exclusive lock, verifies manifest hashes and production client flags, checks dependency versions and lockfile equality, prints `df -h /`, and checks available filesystem bytes. Required space is the larger of **350 MiB** and runtime size + data size + staged size + 64 MiB headroom. It checks `/`, the runtime/backup filesystem and state filesystem. It repeats this immediately before backup.
3. From `/opt/qub3`, it runs the equivalent of `runuser -u qub3 -- node -e "require('three')"` (also `ws`, and the mailer when configured). A root-only dependency directory fails before the service is stopped. It checks local HTTP health and active service status, then saves baseline hashes, protected-file hashes and PID.
4. Apply requires the approved exact SHA and unchanged baseline/PID. It checks occupancy, verifies any warning/countdown, requires an empty server, and checks managed and protected runtime drift again before backup. It checks occupancy again immediately before stopping.
5. It creates `/opt/qub3.bak-pre-<short-commit>-<timestamp>/runtime`, a private full runtime-tree copy (symlinks preserved), and verifies managed backup hashes. Unmanaged files are available for manual disaster investigation, but are never restored by code rollback. External symlink targets are not copied.
6. It stops the service, requires inactive/PID 0/exit 0/success, checks preserved pilot/account IDs, and makes a hash-verified `data-flushed/` snapshot under the backup. No candidate bytes are installed before both backups succeed.
7. It copies only manifest-managed files through exclusive temporary files and atomic renames; `index.html` is last, followed by metadata. New runtime directories are explicitly 0755 and files 0644, with runtime ownership, even under root's 0077 umask. It verifies hashes and unchanged data/configuration/protected files.
8. It repeats the dependency probes **as qub3 from the live runtime directory before starting**. Then it starts the service and probes HTTP health, public login/auth redirects/assets, malformed-cookie handling and unauthenticated WebSocket rejection. Health/status sampling checks active state, successful exit status, stable nonzero PID and zero automatic restarts across five seconds. It rechecks runtime/configuration/protected hashes and pilot/account/tester preservation.
9. Any caught stop/install/start/health/verification failure attempts automatic code-only rollback: stop, verify and restore backed-up managed files, remove newly introduced managed files, repeat service-user dependency checks, start, and verify local HTTP/service stability. Newer data is retained. Recovery success or failure is recorded in `receipt.json` and reported; failed deployment still exits nonzero.

## Recovery and evidence

Keep the backup root-only. It contains `runtime/`, `rollback.json`, `data-flushed/`, `data-hashes.json` and `receipt.json`. Never commit production snapshots or unredacted operational evidence. After an authorized successful deployment, record the actual commit/build in `docs/status.md` through the normal repository review process. This change leaves that status untouched.

For separately approved manual code rollback on the service guest:

```sh
node /var/tmp/qub3-COMMIT/tools/install.cjs rollback /etc/qub3-deploy.json /opt/qub3.bak-pre-SHORTSHA-TIMESTAMP COMMIT
```

The approved SHA identifies the failed release being rolled back. Backup hashes and allowlisted paths are validated before service operations. The command warns connected players, requires an empty server and a clean stop/flush, restores managed code only, probes dependencies as the service user, starts and checks health/stability. Repeat public smoke checks after manual recovery.

A machine crash/SIGKILL can interrupt the process outside JavaScript recovery. The lock and receipt remain: inspect them and confirm the lock PID is no longer running before removing only that lock and choosing recovery. Corrupt/missing backups require operator attention. No automatic backup deletion or retention pruning is performed.

## Local verification

```sh
pnpm check
pnpm test:unit
pnpm test
pnpm test:deploy
node --test tools/check.test.cjs
```

Deployment fixtures use temporary local directories and injected service/HTTP behavior; they do not run SSH, systemd or production probes. The bundle smoke launches only a disposable localhost server. CI runs deployment tests on Node 20 and 24. The save-safety integration fixture selects available ports for each subprocess and waits for its output to close, avoiding port reuse collisions during release validation. See [the review and validation](validation/release-consolidation-2026-12-10.md) and `../PIPELINE-DECISION.md` for this worktree's actual results and publication status; passing fixture tests alone is not a successful host rollout.
