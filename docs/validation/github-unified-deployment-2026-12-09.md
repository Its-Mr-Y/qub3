# Unified GitHub release — deployed December 9, 2026

**Live build: 65eeefa9da. Runtime commit: c508786c14d5acab2fea8a42e584fdef95d96924.**
Deployment completed at **8:24:57 p.m. America/New_York** (December 10,
01:24:57 UTC), replacing client build `282bd9bc25`.

The user explicitly authorized deployment after all GitHub branches were merged
into main and verified. This release includes digera's formatter, crash fix and
persistence extraction plus Claude's `sync/live-server-20261210` changes and the
missing sky assets. Local-only QoL and Pulse Laser work remain excluded.

## Validation and live checks

- All 27 default groups and 82 unit tests passed in the final local run;
  [candidate evidence](github-unified-2026-12-09.md) retains earlier failed attempts.
- On production Node 20.19.2, isolated unit/geometry/physics/routes, save-safety
  and malformed-request suites passed with unchanged source and zero persistence
  verification findings. The production rebuild reproduced every candidate hash.
- Live baseline comparison found only the known skybox and monitor differences
  from the original GitHub snapshot; both matched the merged source after pinned
  formatting. No unreviewed live changes were overwritten.
- All installed and protected runtime hashes matched after installation.
- Public HTTPS health, login redirect, login page, shared code and engine checks
  passed. Both sky images served the exact expected bytes. A malformed cookie
  did not crash the service. Unauthenticated `/ws` connections closed with 4003.
- Service remained active, PID 25279, with zero automatic restarts. All sectors
  initialized; logs contained the existing Three.js CommonJS deprecation warning
  and no application, save or permission errors.

The live smoke checks did not log in as a player or create production test data.
Authenticated gameplay and graphics were exercised in disposable local fixtures.
Optional full graphics/load suites and physical device checks were not rerun.

## Data preservation and rollback

Thirty changed/new runtime files were installed. Existing dependencies were
verified and preserved: Three.js 0.187.0, ws 8.18.0 and the provisioned mail
transport. Production configuration, service definition, downloads and unrelated
media were preserved. Authentication code includes the reviewed crash fix;
authentication records were not replaced with development fixtures.

No pilots were connected at either pre-restart check, so no notice was sent.
The service was stopped once, its final flushed data backed up, and restarted
once. The database was **byte-identical at startup**, preserving **25 pilots and
10 accounts**. Tester registry and configuration hashes were unchanged.

Backup: `/opt/qub3.bak-pre-unified-20261210-012444`.
Staging and isolated Node 20 evidence: `/tmp/qub3-unified-c508786`.
Local release/evidence: `release/unified-c508786/` in the candidate checkout.

Code rollback uses the backup's runtime files and manifest, removing only files
marked new. Never restore old player data as part of a code rollback. No rollback
was needed. The deployment helper includes this code-only recovery path.

The first preflight stopped before mutation because its WebGPU assertion expected
pre-formatting whitespace; that assertion was corrected. The first public
WebSocket probe used `/` and got 400; the correct game endpoint `/ws` passed.
These were verification-helper corrections, not game changes.

[Machine-readable deployment and public verification](github-unified-deployment-2026-12-09.json).
This authorization is fulfilled. Subsequent documentation updates do not alter
the deployed runtime; any future gameplay release needs its own authorization.
