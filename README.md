# QUB3

A browser-based voxel space game combining flight and combat with persistent mining, crafting, and fishing through gas clouds.

QUB3 is an actively developed prototype. This repository is being prepared for **developer review**: architecture, networking, performance, persistence, and maintainability. Useful feedback identifies a concrete risk or tradeoff and a small, testable next step.

## Start here

- [Developer setup](docs/development.md) — build, run locally, and use isolated tests.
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

For browser checks, install Chromium with `pnpm exec playwright install chromium`, or set `CHROME_PATH` to an installed browser. Run the full suite with `node test-support/run.cjs`.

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

## Unified GitHub candidate

**This branch prepares the next local QoL + Pulse Laser update.** It carries the
pending flight/graphics/controller changes and the continuous laser onto the
deployed base below. See [integration scope and fixes](docs/validation/qol-pulse-integration-2026-12-09.md).
It has not been deployed; the following release remains live.

The December 9 candidate builds as **65eeefa9da**. It combines the formatting, malformed-request crash fix, persistence extraction, and live-server sync branches, including the required Hub panorama/star assets. See [candidate status](docs/status.md) for scope and validation. A client build ID does not identify server-only changes; use the candidate commit and runtime hashes as well.

That baseline was deployed on December 9 at 8:24 p.m. America/New_York; see the [deployment record](docs/validation/github-unified-deployment-2026-12-09.md). QoL and Pulse Laser were excluded from that deployment and are combined locally on this branch. Mecha ship concepts remain deferred.

## Publication status

Private developer-review repository: [Its-Mr-Y/qub3](https://github.com/Its-Mr-Y/qub3). Public visibility and licensing remain undecided. Asset attribution and redistribution terms need the owner's confirmation before public publication. No deployment or production account data is needed for review.
