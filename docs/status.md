# Unified GitHub candidate status

Recorded December 9, 2026. This describes the unified GitHub source candidate, not a new production deployment.

| Item | State |
| --- | --- |
| Candidate client build | `65eeefa9da` |
| Candidate content | All five branch tips inventoried for this merge: main, formatter, crash fix, store extraction, live-server sync |
| Latest independently verified live client | `282bd9bc25`; this task did not deploy or contact production |
| Included server fixes | Safe malformed-request handling and `store.js` persistence/change tracking |
| Included live-sync changes | Third Hub panorama, rotating stars, monitor tester filter; required image assets are now tracked |
| Renderer | Three.js r187 / WebGL 2; enhanced effects optional and initially off |
| WebGPU | Experimental debug builds only |
| Validation | See [candidate validation](validation/github-unified-2026-12-09.md); historical results below apply only to earlier snapshots |
| Local-only work excluded | QoL candidate `7da0ee84e5`, Pulse Laser beam, database-backend proposals and mecha concepts |
| GitHub repository | Private: [Its-Mr-Y/qub3](https://github.com/Its-Mr-Y/qub3); public publication/licensing undecided |

Use `main` as the consolidated GitHub candidate after publication. Old feature branch names remain historical pointers; their changes are contained in the candidate. No branch deletion is needed to use it.

The candidate includes real authentication and the disposable test runner. It excludes production databases, registries, credentials and deployment configuration. Fresh setup uses the pinned dependency install followed by `node build.cjs` and `node test-support/run.cjs`.

The new `hub-skybox` test uses real authentication/media routes with a synthetic account; it checks asset hashes, loading, rotation, both graphics modes, sector isolation and procedural fallback. The monitor test checks that assigned registered rows remain visible, unassigned/historical rows are hidden, and registered counts remain intact.

The candidate is not the separately prepared QoL release. That work still needs integration onto this reviewed source, a combined test run and a new package. Deployment/restart requires separate authorization.

See [historical validation](validation.md), [test organization](../tests/README.md), and [the review brief](review-brief.md) for earlier evidence and remaining hardware/playtest limits.
