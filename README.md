# QUB3

A browser-based voxel space game combining flight and combat with persistent mining, crafting, and fishing through gas clouds.

QUB3 is an actively developed prototype. This repository is being prepared for **developer review**: architecture, networking, performance, persistence, and maintainability. Useful feedback identifies a concrete risk or tradeoff and a small, testable next step.

## Start here

- [Developer setup](docs/development.md) — build, run locally, and use isolated tests.
- [Delivery and deployment](docs/deployment.md) — prepare verified artifacts, stage, approve, install and recover without restoring player data.
- [Architecture and source map](docs/architecture.md) — where the important systems live.
- [Review brief](docs/review-brief.md) — focused questions for other developers.
- [Current status](docs/status.md) — recorded baseline and validation limits.
- [Snapshot validation](docs/validation.md) — fresh setup and regression results for this review copy.
- [Contributing](CONTRIBUTING.md) — how to submit useful technical feedback.
- [Asset inventory](docs/assets.md) — shipped assets, generated files, and provenance gaps.
- [Test folders](tests/README.md) and [tooling](tools/README.md) — organized checks and developer utilities.

## What is implemented

- Voxel ships, cockpit/chase views, keyboard/mouse and controller bindings.
- Multiplayer combat, bots, persistent sectors, mining, refining, crafting, and equipment progression.
- Server-controlled fishing with chain collisions, wrapping, catches, and a creature collection.
- Station navigation, docking guidance, and first-outing objectives.
- Accounts, tester access, persistent pilot data, and in-game feedback.
- WebGL rendering with enhanced graphics enabled for unset/new profiles and adjustable in Video settings. WebGPU remains an experimental debug-build option with known Hub sky-material/texture limitations.

## Build and test

Use Node **24 or newer** and **pnpm 11.25.0**, pinned in `package.json`.

```sh
pnpm install --frozen-lockfile
node build.cjs
node test-support/run.cjs --unit
```

For an interactive local server, follow [local setup](docs/development.md#run-locally). Real authentication remains enabled. Tests stage disposable fixtures and need no production access.

Install the browser test binaries with `pnpm exec playwright install chromium`. Windows tests use Playwright’s dedicated Chromium headless shell. On other platforms, `CHROME_PATH` can select an installed browser. Run the full suite with `node test-support/run.cjs`.

## Implementation at a glance

| Area | Implementation |
| --- | --- |
| Server | Node.js, HTTP, `ws`, authoritative simulation |
| Shared rules | JavaScript with Three.js math, consumed by server and client |
| Rendering | Three.js r187, WebGL 2 |
| Client assembly | Ordered source fragments assembled by `build.cjs` |
| Persistence | `store.js`: JSON save/ledger, pilot change tracking, flushed replacement and previous-save retention |
| Verification | Node tests and Playwright, staged by one isolated runner |

The code reflects rapid prototype growth: large modules, short identifiers, and shared client scope remain. Those are explicit review topics. JavaScript/CSS formatting uses the pinned Prettier configuration.

## Current release

**Live build c16c2415f3**, runtime commit `851aa12`, was deployed at **9:23 p.m.
America/New_York on December 9, 2026**. GitHub main contains the deployed runtime.
The release combines flight/graphics/controller QoL, continuous Pulse Laser and
nine crafting illustrations with the previously merged crash, persistence,
skybox and monitor improvements.

The final candidate passed all 31 default groups in one clean run, including 98
unit tests, plus isolated production Node 20 checks. Both connected players
received a restart warning; 26 pilots and 11 accounts were preserved exactly at
startup. [Deployment and verification](docs/validation/qol-pulse-deployment-2026-12-09.md).

Human balance and physical-device checks remain unverified. Experimental WebGPU
remains disabled in production. Database-backend changes and mecha concepts are
deferred. Earlier build `65eeefa9da` is retained in the release history.

## Publication status

Private developer-review repository: [Its-Mr-Y/qub3](https://github.com/Its-Mr-Y/qub3). Public visibility and licensing remain undecided. Asset attribution and redistribution terms need the owner's confirmation before public publication. No deployment or production account data is needed for review.

## Native client development preview

A separate [Unity native Hub preview](native/README.md) is under development. A real Linux Unity development player builds and has passed disposable-server flight,
Hub docking, station transactions and same-pilot reconnect. Windows Unity build support
is not installed; physical GPU/peripheral and full-game acceptance remain outstanding. This is not the Electron
launcher, a released native game, or a console compatibility claim.
