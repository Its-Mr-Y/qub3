# Contributing technical feedback

Start with [the review brief](docs/review-brief.md) and [local setup](docs/development.md). Priorities are architecture, networking, persistence, performance, and test coverage.

Give the file/function, observation, reproduction/evidence, expected behavior, and smallest useful next step. Include Node/browser versions and relevant graphics/network conditions. Distinguish a demonstrated bug from a preference.

Keep proposed code changes narrow, explain behavior preserved, and run relevant isolated suites. Report what was tested and what was not. Do not hand-edit generated `public/index.html` or `_client.js`. Run `pnpm format` so diffs contain only your change.

Use synthetic local data. Exclude `.env`, saves, tester identities, session logs, credentials, and deployment records. Do not test against or deploy to production as part of review.

The private repository includes Developer review and Reproducible bug issue templates. See [test organization](tests/README.md) when adding a check. Licensing and acceptance terms remain an owner decision before publication or accepting contributions. Feedback does not authorize deployment.
