# Current native validation continuation — December12

[Cockpit/account/collection build4 evidence](evidence/cockpit-collection/REPORT.md): original124-mesh cockpit/five native projections, actual signup-to-WebSocket, server-log-gated Journey previews,300s cockpit/reconnect, all45 voxel art models, all5 PCM tracks and extracted Linux package tested. Source `d3bde63`, draft PR31; still not full game/visual/hardware/Windows/console acceptance. Source-only checks are distinguished from actual player results in the report.

[Station services report](evidence/station-services/REPORT.md) supersedes the older blockers below for Linux Editor/player availability, Hub station transactions and default keyboard/controller mapping. Protocol1.2, source-derived service catalog, actual disposable economic transactions,156-frame recording and native screen/button/reconnect acceptance are now implemented/tested. Full feature/UI/art parity, real peripherals/hardware GPU/latency, Windows player and consoles are NOT accepted. The historical measurements and failed attempts below retain their original date/scope; do not read their old “no Linux build” wording as current status.

# Native validation — December 11, 2026

**Docking continuation:** [protocol 1.1, native docking and actual Linux soak evidence](evidence/hub-docking/REPORT.md). Full native feature parity remains incomplete.

**Previous addendum:** [real Linux Unity build and faithful-art results](evidence/faithful-linux/REPORT.md). The initial validation below is retained as historical evidence: its “no Unity installed/no Linux player” statements were true before the user supplied the licensed Linux Editor. Windows, hardware-performance and full-feature acceptance are still incomplete.

## Initial preview validation (superseded where noted)

## Delivery classification

**Partial implementation; playable Windows Unity milestone is blocked, not complete.** A real Windows x64 C# console checker was built and executed; this is **not the Unity game**. Unity Runtime/Editor source has been syntax-checked/formatted, but has not been imported/compiled by Unity, rendered, heard, controlled or profiled on physical hardware. No native game executable or desktop/console compatibility certification is claimed.

Development branch `dev/native-unity-slice-20261211`, reviewed source `2b67c77bc6be24b82cf0e39433f7974e25cbb277`. No main merge/deployment/store upload or live player-data access. Source/auth/store/browser formats and live player records were not migrated. Raw evidence below contains synthetic local test state only.

## Executed checks

| Check                                             | Actual result / evidence                                                                                                                                                                               |
| ------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `node tools/check.cjs`                            | PASS; pinned formatting and byte-identical generated browser build; [receipt](evidence/check.txt)                                                                                                      |
| Isolated `--unit`                                 | PASS **145 unit tests** plus creature-art, physics and world-routes groups; [results](evidence/unit-results.json)                                                                                      |
| Isolated real-auth `--suite=native-protocol`      | PASS: login/version/Hub/world/flight/stale inputs/authority/reconnect/progression/browser compatibility/logout; [receipt](evidence/protocol-run.txt)                                                   |
| Isolated real-auth `--suite=malformed-requests`   | PASS **3 tests**, invalid targets/cookies do not crash; [results](evidence/malformed-requests-results.json)                                                                                            |
| Current-source golden hashes / fixture sanitation | PASS `node native/tools/verify-fixtures.cjs`; no cookie/token/password/account store fields in the recorded session                                                                                    |
| Profiling summary reducer                         | PASS 1 synthetic test. It is **not** a game measurement                                                                                                                                                |
| C# Linux native core parity                       | PASS **14 scenarios × 600 = 8,400 steps / 280 checkpoints** against actual current-browser `applyCmd` (replay path), not a new JS approximation; [receipt](evidence/linux-core-parity.txt)             |
| C# Windows x64 core parity                        | PASS same 8,400 steps; [receipt](evidence/windows-core-parity.txt)                                                                                                                                     |
| C# recorded protocol decoding                     | PASS on Linux and Windows: **102 server frames / 60 inputs / ack 60**, actual sanitized local world and spawn/ack state; [receipt](evidence/windows-recorded-protocol.txt)                             |
| C# native HTTP/WebSocket live fixture on Windows  | PASS real existing account API → Hub (8 ships, 37 bodies) → 240 flight steps → forced socket abort → same pilot; [receipt](evidence/windows-core-live.txt)                                             |
| C# ack/replay/error handling                      | PASS ack pruning/rewind/replay, future/stale ack rejection, stale spawn rejection, 120-input cap/reset, incompatible welcome and changed-pilot refusal, interpolation math and live-endpoint guard     |
| Unity source syntax                               | CSharpier 0.30.6 parses/formats all 11 C# files. Not a Unity API/import/build test                                                                                                                     |
| Runtime packaging safety tests                    | **PASS 34/34 after code commit `5146a1c`**, including archive exclusion/real-auth bundle boot; initial pre-commit missing-module failures are retained below; [receipt](evidence/packaging-safety.txt) |

Golden provenance: shared rules SHA-256 and exact browser apply-function SHA-256 are stored in `fixtures/movement.json`. Validator refuses source drift until a deliberate reviewed re-record. Maximum observed C# position difference **7.46036036412459e-13 m**, velocity **2.5224267119483557e-13**, quaternion `abs(1-abs(dot))` **2.220446049250313e-16**. Scenarios cover free flight, turn/roll/strafe/lift, boost, reverse, gradual stop/brake, engine-off drift, neutral-stop, loaded mount handling, radial boundary and **verified nonzero collision corrections** for station ring/core/halo/support boxes/derelict voxels. This does not establish docking/skills/combat/fishing parity.

Final recorded Windows checker live run: **178.51891413909672 m** displacement, 643,834 received / 12,716 sent JSON payload bytes, 8,420 ms total smoke sequence including reconnect. These are a short checker scenario, **not** frame performance, network capacity, input latency or Unity loading measurements. Timing is not a frame budget. Linux core live smoke also passed during implementation.

## Toolchain and failed attempts

- Standard Windows Unity/Unity Hub install paths and installed-app registry: none found. No Linux `Unity`/`unity-editor` binary or Unity license file found in standard locations. No console SDK/module/devkit approval was available or inferred. No interactive pointer-lock/browser capture was performed.
- Windows .NET runtimes 8/9/10 were present; initially no .NET SDK. Installed SDK **8.0.428** into the session's isolated `work/native-toolchain/dotnet` (not system-wide). C# checker targets net8.0 with Newtonsoft.Json 13.0.3; Windows framework-dependent x64 executable uses the existing .NET 8 runtime.
- Node **24.24.0** under the session toolchain; repository dependencies are the existing pinned package versions. Linux Git fetch initially failed for lack of GitHub credentials; configured Windows Git fetch succeeded and confirmed `origin/main` at reviewed `2b67c77`. No credential was copied/printed.
- Initial C# compile found a shadowed pattern variable in `World.Read`; fixed, then rebuilt and parity passed. CSharpier caught multiline native UI string literals; fixed, then all sources parsed/formatted. This does not rule out Unity API/build errors.
- Initial local-server helper omitted `package.json`, so startup failed and the first C# connection was refused. Fixed staging, restarted only the disposable fixture and reran Linux/Windows smoke successfully. Helper clears inherited QUB3/mail/Steam config and never starts in the source checkout.
- Initial committed-runtime packaging tests ran before `native-protocol.cjs` existed in a commit: two failed on missing runtime file. Re-run after code commit `5146a1c` passed **34/34**. These are local safety tests and synthetic bundle boot, not a service deployment. Pre-commit regression also passed **1/1** ([receipt](evidence/hook-regression.txt)).
- Full browser regression, all-platform player tests, physical controller/audio/UI acceptance, Unity graphics/import/IL2CPP and soak/performance captures were **not** run. Main CI remains required; any draft PR is review only.

## Explicit missing acceptance evidence

There is no Windows Unity game binary/screenshot/manual playtest, no frame/CPU/GPU or game memory/load numbers, and no genuine input-to-photon result. See [profiling](PROFILING.md) for exact N/A status and a capture procedure. macOS/Linux Unity players are not built; Windows/Linux headless checker results are not graphics compatibility evidence. Xbox/PlayStation/Nintendo approvals, target selection, SDKs, devkits, identity/session integrations, hardware/performance testing and certification are tracked as blocked in [roadmap](ROADMAP.md). Unity installation/license and platform access are necessary next steps, not features that have already shipped.

## Branch backup and CI blocker

Code commit `5146a1c` was pushed only to development branch and opened as [draft PR #27](https://github.com/Its-Mr-Y/qub3/pull/27). GitHub native-core and existing CI jobs could not start because of an account billing/spending restriction; job step arrays were empty. [Exact blocker and run links](evidence/ci-blocked.txt). **CI is not passing and no merge is authorized.** Documentation/evidence follow-up commits remain on this same branch.
