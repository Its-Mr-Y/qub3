# QoL and Pulse Laser integration — December 9, 2026

**Deployment follow-up:** this candidate was merged into GitHub main and deployed
at 9:23 p.m. EST on December 9. See [the release record](qol-pulse-deployment-2026-12-09.md).
The preparation details below preserve their original checkpoint status.

Client build: **c16c2415f3**. This is the next **local candidate**, based on deployed GitHub main `b3d6d91`
(runtime `c508786`, live build `65eeefa9da`). It has not been deployed or merged
into main. The old QoL archive is retained as historical evidence.

## Included scope

- Nearby flight shadows and ship self-shadowing, with quality-dependent budgets.
- Enhanced graphics enabled for unset/new profiles; explicit saved preferences
  remain respected. Video settings replace F8/comparison toggles.
- Detached Freecam, gradual brakes, 0.8-second exhausted-boost recovery,
  engine-off targeting protection, and controller bindings/prompts.
- Nine previously approved crafting illustrations, including Pulse Laser,
  with crafting-tier/equipment mappings and explicit public asset routes.
- Pulse Laser becomes a continuous beam: 850 m range, 17 damage per 0.1-second
  tick, 0.038 heat per tick. Crafted weapon multipliers, server aim/rate/heat
  checks and lag compensation remain in effect. Engineer turrets retain bolts
  and their previous 16.8 damage per shot. No player-data migration is required.

Sources: frozen QoL `7da0ee84e5` and Claude's 24-edit Pulse Laser handoff. Frozen
QoL runtime hashes were checked before integration. Only the intended feature
changes were carried onto current main; its authentication, malformed-request
handling and `store.js` persistence implementation remain present.

## Issues found and corrected

1. The old QoL archive predates the crash fix and store extraction. Installing
   its old server would undo reviewed changes. This candidate carries the
   feature delta onto current main and keeps store verification enabled.
2. The old build assembler assumes compact fragments and braces inside those
   fragments. The combined build retains main's formatting-safe assembler and
   checked patch anchors, adds Freecam in the correct order, and retains the
   required debug exports only in debug builds.
3. Three laser patch anchors used the older lock predicate. They were adapted
   to preserve engine-off lock rejection in both server and client rocket paths.
   Manual beam damage remains possible, as intended by the stealth design.
4. The prototype checked Barrier Walls in array order before other obstacles.
   A farther wall could take damage through a nearer wall, mine or turret. The
   beam now selects the nearest surface before applying any damage.
5. A turret could stop damage while the beam's reported/visible length continued
   behind it. Server ray lengths and client prediction now stop at turret,
   barrier, mine and beacon surfaces. The collision regressions failed on the
   imported prototype and pass with the fixes.
6. QoL's server-method test extraction assumed pre-Prettier source text. Its
   fixture now recognizes formatted classes and retains the turret damage
   constant. The runner combines the new feature tests with existing crash,
   persistence and authenticated-media coverage.

## Validation record

All **31 default groups passed across the full run and focused fixture reruns**,
including **98 unit tests**. Six additional groups passed: flight shadows,
seven-scene visual effects, heavy-effects load, production graphics/settings,
network review and production WebGPU rejection. That is **37 distinct passing
groups**, with zero persistence verification findings and unchanged runtime
hashes. Formatting and production build checks passed.

The experimental WebGPU suite failed and is recorded separately below; it is
not included in the passing total. This was a targeted selection, not `--all`.

Focused beam browser run `run-ZkbQ6Z` passed, including predicted and remote rendering,
engine-off manual damage, beam expiration and turret prediction. Both beam
screenshots were inspected. The source checkout was unchanged by the runner.

Full default run: `run-SNGTYV` (29/31 passed). The living-world test still expected
the boss to target an engine-off ship; its revised check verifies loss of target
and retaliation after engines restart (`run-8M296z`). The beam fixture let pilots
coast into each other while waiting for protection expiry, so a ship correctly
blocked the turret-prediction probe. Deterministic setup and an isolated probe
passed (`run-rGvVim`). Controller test formatting was normalized and its suite
rerun successfully (`run-i7xCaS`).

The final artwork follow-up changes only the station image mapping, nine image
assets and their explicit server route allowlist. It carries the approved artwork
from local `e8794c67c5`; all nine input hashes match its integration manifest.
On the resulting **c16c2415f3**, expanded station checks (`run-77k3VH`), production
client (`run-J82BMh`) and Pulse Laser browser checks (`run-AYJRtT`) passed again.
Station coverage includes asset loading, tiers, crafting/equipping and 1280/390/320
pixel layouts; desktop and narrow-screen screenshots were inspected. Formatting
passed again. The 37-group total counts distinct groups across these revisions,
not a claim that the full suite was rerun after this narrow artwork addition.

Additional passing evidence: `run-3Xj3Qn`, `run-tiPYmk`, `run-NQ80HX`,
`run-CewM5L`, `run-lt2de9`, `run-bW2L84`. Shadow screenshots were inspected.
Network scenarios use an ordered local WebSocket relay with delay/jitter/stalls
and CPU throttling; they are not physical-device or international-network results.

## Experimental WebGPU limitation

`run-7vMICh` failed: the Hub's rotating-star `ShaderMaterial` is unsupported by
the experimental renderer, and the 10000-pixel panorama exceeds its default
8192 texture limit on the tested adapter. The normal production renderer stays
on WebGL even when a WebGPU URL is requested; that production check passed.
WebGPU remains a separate experimental follow-up and is not enabled by this update.

The same failure was reproduced on exact unmodified main runtime bytes in
`.local-review/webgpu-baseline/.test-runs/run-8hMLLs`. Only its disposable auth
stub was extended to serve main's tracked sky images, so the experiment actually
loads the live assets. Both the unsupported material and texture-limit errors
appear on that baseline. This is not a QoL/laser regression.

[Machine-readable validation and runtime hashes](qol-pulse-integration-2026-12-09.json).
The local release folder is `release/qol-pulse-c16c2415f3/`. Its runtime archive
uses an explicit 53-file allowlist, including real authentication and `store.js`;
it contains no player saves, tester registry, credentials or test stubs. A future
installation must verify its current live baseline and preserve live data and
configuration. It must not reuse the old QoL deployment archive.

Earlier attempts remain under `.test-runs/`: `run-d35Vtx` exposed the formatted
class fixture issue; `run-rv5YHS` contains the two negative collision regressions.
The first two browser attempts (`run-r7VjfI`, `run-rXA89A`) fired during Black
Rim's ten-second spawn protection. The fixture was corrected to wait for actual
protection expiry; no gameplay protection rule was changed.

Human multiplayer balance/play-feel and physical controller/handheld checks
remain separate from automated validation. The handoff's historical lag and
balance measurements are not new measurements of this integrated candidate.

Database backend changes and mecha ships remain outside this update. Deployment
of this new candidate is not authorized by the earlier completed main release.
