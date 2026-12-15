# Contributing to QUB3

Thanks for checking out QUB3! Start with [the README](README.md) and [Architecture & Source Map](docs/architecture.md) to get oriented.

## Guidelines

- **Keep changes focused**: Prefer small, self-contained PRs with clear before/after behavior.
- **Formatting**:
  - JavaScript / CommonJS / CSS: formatted with the repo's pinned Prettier config (`pnpm format`).
  - C# / HLSL: 4-space indentation, UTF-8, LF line endings (see `.editorconfig`).
- **Verification**: Run unit and MMO tests before opening a PR:
  ```sh
  node test-support/run.cjs --unit
  pnpm test:mmo
  ```
- **Local data only**: Never commit `.env` files, player saves (`qub3.json`), tester registries, credentials, or deployment records. Always test against synthetic local fixtures (`node native/tools/local-server.cjs`).
- **Shared physics (`shared.js`)**: If you modify `shared.js`, ensure Unity's `OriginalSectors` export receipts remain synchronized.
