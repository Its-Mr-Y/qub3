# QoL and Pulse Laser release — December 9, 2026

**Deployed build: c16c2415f3. Runtime commit: 851aa123595196fb5551406927bc37bae079c58e.**
Deployment completed at **9:23:05 p.m. America/New_York** (December 10,
02:23:05 UTC), replacing build `65eeefa9da`. The user explicitly instructed
deployment and requested a chat warning before the restart.

## Included changes

The release combines the pending flight/graphics/controller QoL changes,
continuous Pulse Laser and nine approved crafting illustrations. It preserves
the previously merged crash fix, persistence extraction, real authentication,
live skybox and monitor changes. [Full scope and integration fixes](qol-pulse-integration-2026-12-09.md).

## Verification

- The final exact candidate passed **31/31 default groups in one clean run**,
  including **98 unit tests** (`run-cVGWUW`). Source integrity was preserved and
  persistence verification found no issues. Earlier targeted graphics/network
  checks are documented in the integration record.
- Isolated tests on production **Node 20.19.2** passed unit, creature geometry,
  physics, world routes, save-safety and malformed requests. Its rebuild matched
  all **53 runtime file hashes** exactly.
- GitHub main was advanced to runtime commit `851aa12` before installation.
  All 53 live runtime files matched the release after deployment. Subsequent
  documentation commits do not change these runtime bytes.
- Public HTTPS health, login page/redirect, shared rules, Three.js, both sky
  assets and all 11 current crafting illustrations passed. Asset bytes matched
  the candidate. Malformed cookies did not crash the service; unauthenticated
  `/ws` connections were rejected with close code 4003.
- Service PID **26137** remained active with **zero automatic restarts**.
  All four sectors initialized. Startup logs contained the existing Three.js
  CommonJS deprecation warning and no application/save errors.

## Restart and data preservation

The warning reached **both connected pilots**, in chat and on screen, at
9:21:17 p.m. EST. The planned stop began at 9:22:53 p.m., more than 60 seconds
later. The warning helper was tested in an isolated Node 20 fixture and its
loopback inspector closed cleanly. There was no extra restart.

The old process flushed successfully on shutdown. The flushed database was
**byte-identical at startup**, preserving **26 pilots and 11 accounts**.
Tester registry, service configuration and existing dependencies were preserved.
No production test account or pilot was created. Players could reconnect after
the restart; production gameplay was not controlled by the verification tools.

Backup: `/opt/qub3.bak-pre-qol-pulse-20261210-022251`.
Remote staging/evidence: `/var/tmp/qub3-qol-pulse-851aa12`.
Local package/evidence: `release/qol-pulse-c16c2415f3/`.

Rollback restores only allowlisted runtime files from the backup and removes
new runtime files recorded in the manifest. **Never restore an old player
database as part of code rollback.** No rollback was needed.

## Limits and retained verification corrections

Human multiplayer balance and physical controller/handheld checks remain
unverified. Experimental WebGPU's existing Hub material/texture issue remains
separate and disabled in production; production WebGL passed.

Initial staging under RAM-backed `/tmp` caused memory pressure and slow copying.
The isolated runner was stopped and this task's staging moved to disk-backed
`/var/tmp`; tests then passed. The live process stayed up with unchanged PID and
restart count. The first warning fixture omitted `package.json`; the fixture
was corrected and rerun successfully. The first public probe requested obsolete
v1 tool artwork; current v2 routes and all nine new v1 images passed. These
corrections did not require runtime edits or another deployment.

[Machine-readable evidence](qol-pulse-deployment-2026-12-09.json).
