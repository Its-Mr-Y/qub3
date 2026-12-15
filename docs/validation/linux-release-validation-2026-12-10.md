# Linux release validation follow-up — December 10, 2026

PR #7 merged as `7dc5049e06df5026eba04921a4488e35b78d1fe3` under the owner's instruction to merge, deploy and remove redundant branches. Its tree matches reviewed head `2701008f675ac3f6627fefa786bf455fd173246c`. [Main CI](https://github.com/Its-Mr-Y/qub3/actions/runs/48592687043) passed Node 20/24. The earlier local full run passed all 31 groups, 59 runner jobs and 98 unit tests with unchanged source.

The first [exact-main delivery run](https://github.com/Its-Mr-Y/qub3/actions/runs/48592913981) failed after 28m8s. Linux browser failures included WebGL context creation, shader validation and subsequent UI timeouts. Fishing protocol also failed to land its required third fish in the fixed window. The packager stopped before creating a release artifact. Main CI alone was therefore insufficient evidence of release readiness.

The owner subsequently renewed the deployment hold in the coordinating chat. No live staging, installation or service restart occurred. The live client remains `c16c2415f3`, runtime commit `851aa12`. Balance PR #8 remains open, unmerged and undeployed.

## Follow-up implementation

All browser suites use a shared launch helper. `QUB3_SOFTWARE_WEBGL=1` explicitly selects ANGLE/SwiftShader and enables its WebGL support for the repository's trusted disposable fixtures. Normal developer launches retain their native rendering configuration. [Chromium documents this software-rendering opt-in](https://github.com/chromium/chromium/blob/main/docs/gpu/swiftshader.md?plain=1).

A real WebGL 2 preflight verifies a context, rendered pixel, zero GL errors and the selected software renderer before game tests run. PR CI now runs the full default regression, so browser failures block integration before release preparation. Main's delivery workflow independently repeats the full suite before publishing the exact artifact; main CI also runs Node 20/24 checks. Both workflows preserve runner summaries, per-job results and logs. Gameplay rules, outcome assertions, dependencies and original media files remain unchanged.

The braking fixture now holds its normal brake input until an authoritative zero-velocity sample arrives, instead of releasing on client prediction and allowing only 100 ms for confirmation. Its existing stopping/intermediate-speed assertions remain. Fishing retains its three-catch assertion and time budget; failure output now includes the final line/position/throttle state to diagnose the unreproduced timeout.

Initial local validation with pinned Chromium 151.0.7922.34 passed 30/31 groups (`run-HnDWu4`). After the brake correction, focused flight QoL passed (`run-WAx0Je`) and a full run passed all 31 groups, 59 jobs and 98 unit tests (`run-zGQj1a`, 595.8 seconds). These were **native-renderer runs**: the fixture environment sanitizer unintentionally removed the requested software-rendering setting. They are not SwiftShader evidence. Source integrity and formatting/generated-output checks passed.

The isolated fixture environment now preserves only the explicit software-rendering opt-in while continuing to remove production settings. Two unit tests cover this boundary. The launcher selects full pinned Chromium when no developer executable is configured, and CI runs actual game shaders with browser diagnostics before the full suite.

Once the setting reached the game suites, the GPU crash reproduced locally (`run-2clg4M`). The 10000×6000 Hub panorama was converted into an oversized cubemap; Linux logs recorded Vulkan allocation failure and context loss. The runtime now bounds its in-memory panorama height to 2048 while preserving aspect ratio and the original downloaded artwork. This reduces sky detail at very high resolution but avoids the oversized allocation. The real-asset Hub test verifies the resulting 3413×2048 texture, authentication, sector isolation and fallback behavior. Generated client build is `e40161db7f`.

The corrected game shader suite passed under explicit SwiftShader flags (`run-kY3nOu`). The subsequent full software run (`run-FqUlix`) passed 25/31 groups, with six browser timing failures; source remained unchanged. Linux also passed actual game shaders and Node 20/24 checks, but its full regression still failed. These are not all-green results.

Software fixtures now use Chromium's WebGL-only SwiftShader mode. Selected gameplay fixtures use the game's existing low preset at 0.5 render scale on CPU-only runs; native runs retain their original settings, and dedicated high/low shader and quality-matrix checks retain theirs. This is functional software coverage, not native GPU performance evidence. A fresh full native run is required alongside Linux validation.

Coasting measures 120 acknowledged simulation steps instead of two wall-clock seconds, preserving the velocity and distance thresholds and checking client velocity against server truth. Engine stealth waits for authoritative shutdown and cleared locks before sampling continued non-targeting. Startup waits for actual movement before releasing throttle. Misplaced Playwright timeout arguments are corrected. The CPU-only cockpit cooldown and fishing-bite fixtures have longer observation deadlines because input-driven simulation/tow exposure slows under software rendering; their original native deadlines remain. Fishing hooks before taking its screenshot, and maintains fixture tow throttle through reconciliation.

The protocol fishing fixture rounds its 60 Hz interval upward and bounds unacknowledged input commands, avoiding a growing queue of delayed hook presses. It cancels accidental empty-line retrieval using normal input. Its original three catches within 150 seconds, cargo, identity, XP and ledger-facing assertions remain.

Browser fishing releases the completed crafting client's renderer and observes every authoritative gas/tow update, avoiding a frame poll that can miss transient drag. Freecam/controller checks wait for their requested movement/input state before retaining the original assertions.

Focused local software follow-ups passed: coasting (`run-NrujeC`), living-world (`run-pI7anp`), cockpit (`run-iMh2zq`), engine stealth (`run-JHEtRS`), creature rendering with the original sample count (`run-0jLxIp`), startup (`run-nu130w`), protocol fishing (`run-Jh9p6j`, three catches in 72 seconds), flight QoL (`run-0miNJV`), controller overlay (`run-Lk75X5`), route flight (`run-QogioC`) and browser fishing (`run-HvCJmo`). Source remained unchanged in each run. Full native regression and Linux CI are running on the final fixture changes.

Current integration checks and subsequent exact-main preparation are tracked in [PR #9](https://github.com/Its-Mr-Y/qub3/pull/9). Successful Linux CI, fresh full native regression and exact-main preparation are required before release readiness; focused results alone are not a release receipt.

## Branch cleanup

Removed merged remote branches `codex/deployment-pipeline`, `codex/release-consolidation`, `codex/single-deploy-pipeline` and `feat/release-script`, after checking ancestry and guarding deletion by their exact tips. Clean redundant local branches were removed only after their frozen checkouts were retained detached. Dirty local work was preserved. The balance branch remains for the owner's review; the follow-up branch contains necessary new work.
