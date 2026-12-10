# Linux release validation follow-up — December 10, 2026

PR #7 merged as `7dc5049e06df5026eba04921a4488e35b78d1fe3` under the owner's instruction to merge, deploy and remove redundant branches. Its tree matches reviewed head `2701008f675ac3f6627fefa786bf455fd173246c`. [Main CI](https://github.com/Its-Mr-Y/qub3/actions/runs/48592687043) passed Node 20/24. The earlier local full run passed all 31 groups, 59 runner jobs and 98 unit tests with unchanged source.

The first [exact-main delivery run](https://github.com/Its-Mr-Y/qub3/actions/runs/48592913981) failed after 28m8s. Linux browser failures included WebGL context creation, shader validation and subsequent UI timeouts. Fishing protocol also failed to land its required third fish in the fixed window. The packager stopped before creating a release artifact. Main CI alone was therefore insufficient evidence of release readiness.

The owner subsequently renewed the deployment hold in the coordinating chat. No live staging, installation or service restart occurred. The live client remains `c16c2415f3`, runtime commit `851aa12`. Balance PR #8 remains open, unmerged and undeployed.

## Follow-up implementation

All browser suites use a shared launch helper. `QUB3_SOFTWARE_WEBGL=1` explicitly selects ANGLE/SwiftShader and enables its WebGL support for the repository's trusted disposable fixtures. Normal developer launches retain their native rendering configuration. [Chromium documents this software-rendering opt-in](https://github.com/chromium/chromium/blob/main/docs/gpu/swiftshader.md?plain=1).

A real WebGL 2 preflight verifies a context, rendered pixel, zero GL errors and the selected software renderer before game tests run. PR/main CI now runs the full default regression, so browser failures block integration before release preparation. Delivery retains its independent full-suite requirement. Both workflows preserve runner summaries, per-job results and logs. No gameplay, assertions, production dependencies or runtime assets change in this follow-up.

The braking fixture now holds its normal brake input until an authoritative zero-velocity sample arrives, instead of releasing on client prediction and allowing only 100 ms for confirmation. Its existing stopping/intermediate-speed assertions remain. Fishing retains its three-catch assertion and time budget; failure output now includes the final line/position/throttle state to diagnose the unreproduced timeout.

Initial local validation with pinned Chromium 151.0.7922.34 and explicit SwiftShader passed 30/31 groups (`run-HnDWu4`). After the brake correction, focused flight QoL passed (`run-WAx0Je`) and the final full run passed all 31 groups, 59 jobs and 98 unit tests (`run-zGQj1a`, 595.8 seconds). Source integrity and formatting/generated-output checks passed.

PR #9's first Linux full run still reported additional-context failures despite passing the small WebGL preflight. Linux had selected Playwright's separate headless shell, unlike the passing local full Chromium run. The follow-up explicitly selects the full pinned Chromium when no developer executable is configured, and runs the actual game shader suite with browser diagnostics before the full suite. Current integration checks and subsequent exact-main preparation are tracked in [PR #9](https://github.com/Its-Mr-Y/qub3/pull/9). Successful Linux CI and exact-main preparation are required before release readiness; local results alone are not a release receipt.

## Branch cleanup

Removed merged remote branches `codex/deployment-pipeline`, `codex/release-consolidation`, `codex/single-deploy-pipeline` and `feat/release-script`, after checking ancestry and guarding deletion by their exact tips. Clean redundant local branches were removed only after their frozen checkouts were retained detached. Dirty local work was preserved. The balance branch remains for the owner's review; the follow-up branch contains necessary new work.
