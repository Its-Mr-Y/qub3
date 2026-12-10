# Release consolidation review — December 10, 2026

Scope: independent review of PR #5 at 8511b3e and PR #6 at d8e9352, integrated on main 8a27e0c. Deployment is on hold. This review has not contacted production, staged files on a host, restarted a service, merged a PR or changed player data.

## Findings and fixes

| Source | Finding | Resolution and regression evidence |
| --- | --- | --- |
| Both | Separate packagers produce incompatible archive layouts and sidecars. | One pnpm release command delegates to tools/deploy/package.cjs. CI uses that same entry point and shipping consumes that exact archive/manifest/receipt format. |
| #5 | Default release skips most browser regression; successful remote CI is an instruction rather than an enforced gate. | Require clean fetched main, matching GitHub main and the latest successful push CI; always run the full default suite. Tests reject dirty/ahead/behind checkouts, stale main and failed/pending/wrong-ref CI. |
| #5 | Failure calls process.exit inside smoke(), bypassing finally and potentially leaving its temporary server and dependencies link alive. | Remove the duplicate smoke implementation. Unified verification throws and awaits process shutdown/cleanup. Real archive tests cover successful boot and rejection of malformed version metadata. |
| #5 | Malformed/unreadable metadata is reported as a development checkout; manifest paths are not validated. | Only a missing release.json means development. Invalid metadata returns HTTP 500. Safe relative paths, regular files and symlink rejection are tested; async scans share in-flight work and cache for 60 seconds. |
| #6 | Manual rollback stops the service before validating all backup files and does not require clean shutdown. | Validate all backup bytes before stopping; require inactive/PID 0/exit 0/success. Tests prove corrupt backups cause no service action and unclean stops do not replace code. |
| #6 | A root umask of 077 can create new runtime directories that the game service cannot traverse. | Explicit 0755 directory ownership and 0644 file modes. POSIX regression runs in Linux CI. |
| #6 | Restart validation compares the new systemd restart counter with the old counter, which an explicit stop/start resets. | Require zero new automatic restarts and a stable post-start PID; test historical-counter reset and process replacement. |
| #6 | Windows tar output uses CRLF; splitting only on LF misidentifies archive members. | Normalize line splitting; exercise actual Windows tar output. |
| #6 | Shipping does not require a successful smoke receipt, and does not compare embedded and external manifests. | Validate digest, exact members, embedded manifest and readiness receipt; publish receipt only after successful bundle boot. Tests cover tampering, extra/missing files, inconsistent metadata and incomplete preparation. |

The version endpoint checks only manifest-listed files on disk. It is not artifact signing and does not attest dependencies, extra unmanaged files or process memory. A valid manifest is trusted release metadata.

## Validation

- Frozen dependency install, production build and formatting/generated-output checks passed. Client build remains c16c2415f3; no generated client or gameplay changes.
- Hook regression and release/deployment safety tests passed locally. The Linux-only permissions case is skipped on Windows and passed in CI.
- A committed 54-file archive booted with real authentication; public routes/assets, WebSocket rejection and exact /api/version identity/integrity passed. A second real boot rejected malformed metadata.
- Node 20 and Node 24 CI passed for 014dba3: https://github.com/Its-Mr-Y/qub3/actions/runs/48586952505 . This is validation CI, not a deployment workflow.
- Full default local regression: running; final result will be recorded before completion.

## Remaining operational limits

Real SSH/systemd installation, occupied-server warning delivery and a production rehearsal remain untested and unauthorized here. No broadcast adapter or connection-drain mechanism is introduced. Dependency changes and runtime-file removals still require a separate procedure. Automatic code recovery never restores player data. A hard host interruption still needs operator inspection of private evidence/lock files.

## Concurrent work

PR #7 appeared during this review and independently consolidates deployment tooling, with a different scope (no version endpoint and additional protected runtime exclusions). This branch preserves the reviewed contributions from both #5 and #6, including the version endpoint. Publication into #7 and cross-chat coordination await the user's direction; this review does not authorize the other chat to deploy.
