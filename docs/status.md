# Review snapshot status

Recorded December 9, 2026; times are America/New_York.

| Item | State |
| --- | --- |
| Latest recorded deployed client | `7be7b9d46d`, 3:05 p.m.; menu update panel |
| Combined release underneath it | `1b0ff13878`, 2:55 p.m. |
| Renderer | Three.js r187 / WebGL 2; enhanced effects optional and initially off |
| WebGPU | Experimental debug builds only |
| Current organization | Tests and tooling grouped; all 40 registered suites pass; gameplay baseline unchanged |
| Gameplay patches today | Paused unless a glaring issue appears |
| GitHub repository | Private: [Its-Mr-Y/qub3](https://github.com/Its-Mr-Y/qub3); public publication/licensing undecided |

The combined release record reports 34 passing validation groups. The later menu change passed targeted menu and production checks. This organization pass did not access production.

The curated review copy includes real authentication and the disposable test runner. It excludes production databases, registries, deployment archives, internal logs, and existing Git history. It is a source snapshot, not a new gameplay version.

See [the review brief](review-brief.md) for evidence gaps. Local preparation records and manifests are retained outside the curated copy.

The curated copy independently installed pinned dependencies, rebuilt client `7be7b9d46d`, passed all 25 default regression groups, and completed a real-auth local quickstart smoke check. See [validation](validation.md).

The [test/tool organization](test-layout.md) retains the same gameplay baseline. All 40 groups passed across the full run and focused rerun; this verification supersedes the earlier 25-group preparation check for this review snapshot.
