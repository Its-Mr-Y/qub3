# Consolidated release pipeline decision

December 10, 2026. PR #7 consolidates PRs #5 and #6. The user explicitly put deployment on hold and authorized coordination of the two review chats. Earlier handoff authorization to deploy is superseded by that hold. No merge or deployment is part of this review.

Later checkpoint: the owner authorized merge/deployment/branch cleanup, and PR #7 merged as `7dc5049`. Exact-main delivery then failed Linux full regression without publishing an artifact. The owner renewed the deployment hold before any live staging, install or restart. See [the Linux validation follow-up](docs/validation/linux-release-validation-2026-12-10.md); the review evidence below describes its earlier checkpoint.

## Final implementation

- One pnpm release entry point delegates to tools/deploy/package.cjs; operator and delivery CI use the same committed-byte packager, archive layout, runtime manifest, archive checksum and readiness receipt. Full default regression is mandatory. Clean current main and successful latest push CI are checked before and after tests and again before shipping.
- PR #5's /api/version endpoint is retained, with asynchronous cached integrity checks, metadata/path validation and no public filenames. Local bundle boot and post-install probes require exact release identity and zero changed files.
- PR #6 supplies staging, exact-SHA approval, exclusive lock, clean shutdown, installation and code-only recovery. PR #7 retains its protected-file exclusions, full runtime backup, disk checks, service-user dependency probes, empty-server checks and optional explicitly inventoried Proxmox transport.
- Shipping rejects tampered archives, missing/extra members, links, inconsistent manifests and absent/mismatched successful boot receipts. Windows CRLF tar output is supported.
- Manual rollback validates backup bytes before stopping and requires clean shutdown. Code recovery never restores player data. New directories/files remain service-readable under the root-only deployment umask; restart checks use stable process identity and zero new automatic restarts.
- Existing test-only fixes for dynamic save-safety ports, engine-stealth reconciliation, controller highlights and authoritative boost samples are preserved. Gameplay/balance PR #8 remains separate.

## Protected and runtime scope

The installation archive excludes site.js, testers.js, soon.html, public/soon.html, public/monitor-app.js, steam.env, downloads, operational configuration/data and dependencies. The disposable smoke fixture supplies committed site.js/testers.js only to exercise authentication. The installer checks its own preserved copies and the monitor filter. Changes to these excluded code files would need a separate reviewed rollout procedure.

The only new game-server behavior is the public version endpoint and its release-info.cjs helper. Generated client bytes and gameplay rules are unchanged. The endpoint is an operational integrity check, not cryptographic attestation or a guarantee about unlisted files/process memory.

## Validation and hold

See docs/validation/release-consolidation-2026-12-10.md for findings, exact test evidence and remaining limits. Final integration passed all 31 default groups (59 runner jobs), 98 unit tests and 33 release/deployment checks in Node 20/24 CI. Source integrity was preserved with zero persistence findings. A real 50-file archive boot and malformed-version rejection passed. The delivery workflow produces artifacts only; no production credentials or deployment step are configured in Actions. Real host rollout, broadcast delivery and manual disaster recovery still require separate authorized operational validation. The current deployment hold must be explicitly lifted by the user before any staging/apply/restart.
