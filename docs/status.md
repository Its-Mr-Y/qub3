# Current QUB3 release status

Recorded December 9, 2026. The combined QoL update was deployed at **9:23 p.m.
America/New_York** after explicit authorization and a chat/on-screen warning.

| Item | State |
| --- | --- |
| Live build | `c16c2415f3`, runtime commit `851aa123595196fb5551406927bc37bae079c58e` on GitHub main |
| Included update | Flight/graphics/controller QoL, Freecam, continuous Pulse Laser, nine crafting illustrations |
| Preserved baseline | Malformed-request crash fix, store extraction, real auth, third Hub panorama, rotating stars and monitor filtering |
| Validation | 31/31 default groups in one final clean run, 98 unit tests; production Node 20 checks and 53 runtime hashes passed |
| Data | 26 pilots and 11 accounts byte-identical at startup; tester registry/configuration preserved |
| Renderer | WebGL 2; enhanced graphics default on for unset/new profiles, saved preferences respected |
| Remaining limits | Human balance and physical-device playtesting; experimental WebGPU remains disabled |
| Deferred | Database-backend proposals and mecha concepts |
| Evidence | [Deployment record](validation/qol-pulse-deployment-2026-12-09.md), [integration details](validation/qol-pulse-integration-2026-12-09.md) |

Use `main` as the consolidated GitHub source. PR #4's agent rules and CI were merged after fixing partial-staging checks and passing both Node 20/24 jobs. Release tooling from PRs #5 and #6 was consolidated in PR #7 and merged as `7dc5049e06df5026eba04921a4488e35b78d1fe3` on December 10 under explicit authorization. Its Node 20/24 CI passed, but the first exact-main delivery run failed full Linux regression and published no release artifact. A follow-up configures software WebGL explicitly and brings full regression into PR CI. Deployment is on hold under the owner's subsequent instruction; no staging, install or restart occurred. Production remains at the runtime recorded above, and balance PR #8 remains open for review.

Four merged remote release branches were pruned with ancestry and exact-tip checks. Historical clean worktrees were preserved detached; dirty local work and the unmerged balance branch were retained. [Release preparation follow-up](validation/linux-release-validation-2026-12-10.md).

The candidate includes real authentication and the disposable test runner. It excludes production databases, registries, credentials and deployment configuration. Fresh setup uses the pinned dependency install followed by `node build.cjs` and `node test-support/run.cjs`.

The new `hub-skybox` test uses real authentication/media routes with a synthetic account; it checks asset hashes, loading, rotation, both graphics modes, sector isolation and procedural fallback. The monitor test checks that assigned registered rows remain visible, unassigned/historical rows are hidden, and registered counts remain intact.

The QoL, Pulse Laser and approved artwork integration is now deployed. Historical validation records describe their own checkpoints; use the deployment record above for the current runtime.

See [historical validation](validation.md), [test organization](../tests/README.md), and [the review brief](review-brief.md) for earlier evidence and remaining hardware/playtest limits.
