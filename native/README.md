# QUB3 native Unity Hub preview — development only

**Status: implemented Unity source plus a tested Windows-native C# networking/flight core; NOT a verified playable Unity build.** No Unity Editor/Hub or license is available on this workstation. Rendering, audio, physical input, Unity API compilation and real frame profiling remain unverified. `NativeChecks.exe` is a console checker, **not the game**. Do not distribute it as a playable vertical slice.

- Engine: Unity 6 LTS, project pinned to `6000.0.62f1`, built-in renderer, new Input System. There is no repository evidence to replace Unity with another engine. License/console terms require owner review.
- Source baseline: reviewed GitHub main `2b67c77bc6be24b82cf0e39433f7974e25cbb277`, fetched December 11 through the workstation's configured Windows Git credentials. Existing dirty development work and launcher were not changed.
- Branch: `dev/native-unity-slice-20261211`, [draft PR #27](https://github.com/Its-Mr-Y/qub3/pull/27) (do not merge; CI could not start due to account billing/spending restriction). Separate worktree `C:/Users/defyd/.codex/worktrees/qub3-native-unity/qub3`. Git worktree metadata was created under WSL; use WSL Git for this worktree.
- Node remains authoritative. No save/account migration, production access, main merge, deployment, Steam upload or console upload.
- Native connections are intentionally **loopback-only** in `Session.cs`; real auth uses the existing account login/logout API. Native server negotiation is disabled unless `QUB3_NATIVE=1`. Neither of these development guards should be removed as part of packaging.

## Run the disposable server

From the repository root with Node 24 and dependencies installed:

```powershell
pnpm install --frozen-lockfile
node native/tools/local-server.cjs
```

It stages source in a new OS temporary directory, clears inherited QUB3/mail/Steam configuration, binds game/admin to loopback ports **18080/18081**, initializes only synthetic data and creates:

- server `http://127.0.0.1:18080`
- user `nativefixture`
- password `fixture-native-password` (public, disposable fixture only)

Wait for `DISPOSABLE NATIVE PREVIEW` before connecting. Optional positional port selects a different game port; admin uses port + 1. Occupied ports fail rather than stopping any other process. Ctrl+C stops the helper's server and removes its own temporary files after process exit. Do not point this helper at production data or copy existing saves into it. A crash can leave its temporary directory; inspect/remove only that specific fixture directory after its processes have stopped.

## Build the Unity Windows player (blocked here)

1. Install Unity Hub and **Unity 6000.0.62f1** with Windows Build Support; activate an appropriate Unity license. This is a local game client, not the Electron launcher. Import `native/Unity`. Review Unity's generated package lock/settings and commit them after a real Editor import; they have not been fabricated here.
2. Unity resolves Input System `1.11.2`, Newtonsoft JSON `3.2.1` and built-in modules from `Packages/manifest.json`. No browser runtime is used.
3. Use **QUB3 → Build Windows native preview**. `Assets/QUB3/Editor/Build.cs` creates an empty bootstrap scene, includes the Standard shader, selects new Input System and builds a windowed Windows x64 Mono player. The bootstrap constructs native geometry/UI/audio at runtime. The first licensed import/build must validate API/package compatibility. This build script has not run here.
4. Equivalent batch command (PowerShell; adjust the installed editor location):

```powershell
$Unity = 'C:/Program Files/Unity/Hub/Editor/6000.0.62f1/Editor/Unity.exe'
& $Unity -batchmode -quit -projectPath "$PWD/native/Unity" `
  -executeMethod Qub3.UnityClient.Editor.Build.Windows -logFile "$PWD/native-unity-build.log"
if ($LASTEXITCODE -ne 0) { throw 'Unity build failed; inspect log' }
& './native/Unity/Builds/Windows/QUB3-Native.exe'
```

Sign in with the fixture account above. Expected acceptance path: native sign-in → Hub station/ship/traffic visible → W/S + arrow flight → R forces disconnect → same pilot returns to Hub. Reconnection does **not** promise the same Hub ship ID or position: the existing server removes/re-spawns Hub ships while retaining the account pilot and progression. Verify this visually before calling the slice playable.

For a development profiling player, add `-qub3Profile` to the build command and launch the player with `--profile-native`. See [profiling](PROFILING.md).

### Controls implemented in Unity source (not hardware-validated)

| Keyboard | Controller |
|---|---|
| W/S throttle (reverse minimum -0.35) | RT/LT adjust throttle |
| arrows pitch/yaw | right stick pitch/yaw |
| A/D strafe, Space/Left Ctrl lift | left stick strafe/lift |
| Q/E roll | LB/RB roll |
| Left Shift boost, X brake, Z neutral | A boost, X brake, Y neutral |
| O engine toggle | engine toggle not mapped yet |
| Esc flight menu, R reconnect | Start menu, Back reconnect |

Focus loss and opening the menu send neutral/brake commands; multiplayer simulation is never paused. Pad disconnection clears held throttle. The source implements a dead zone, native sign-in form, HUD, resume/reconnect/sign-out/quit controls and native procedural engine audio. Controller text entry, all-menu navigation, rebinding and accessibility remain incomplete. Current flight art is deliberately simplified; whale/cosmetics/audio soundtrack parity is not implemented.

## Executable checks (available without Unity)

.NET SDK 8 is sufficient for the checker. The Unity core files are compiled directly, not reimplemented for tests:

```powershell
node test-support/run.cjs --suite=native-protocol
node test-support/run.cjs --unit
node tools/check.cjs
# Golden fixture regeneration is deliberate, not part of parity validation:
# node native/tools/generate-parity.cjs

dotnet run --project native/tests/NativeChecks.csproj -- --parity native/fixtures/movement.json
dotnet run --project native/tests/NativeChecks.csproj -- --recorded native/fixtures/recorded-session.json
# with the disposable server already running:
dotnet run --project native/tests/NativeChecks.csproj -- --live http://127.0.0.1:18080

dotnet publish native/tests/NativeChecks.csproj -c Release -r win-x64 --self-contained false -o native/artifacts/NativeChecks-Windows
```

The framework-dependent Windows checker needs the .NET 8 runtime, already installed on this workstation. It validates a real native WebSocket/HTTP implementation, not rendering, audio, input or the Unity runtime. [Validation evidence](VALIDATION.md) keeps that distinction explicit.

## Source map

- `../native-protocol.cjs`, small opt-in additions to `../server.js`: version negotiation, authoritative flight metadata and chunked actual world geometry; browser wire behavior unchanged when not negotiated.
- `Unity/Assets/QUB3/Core`: right-handed double-precision flight, exact Hub solid collision prediction, rewind/replay, real cookie account transport and bounded reconnect.
- `Unity/Assets/QUB3/Runtime`: Unity renderer, keyboard/gamepad input, native IMGUI UI, AudioSource audio and frame capture.
- `Unity/Assets/QUB3/Editor/Build.cs`: Windows/macOS/Linux build entry points, **unexecuted** here.
- `fixtures`: sanitized synthetic local WebSocket recording and movement golden data from the current browser `applyCmd` function (source hashes included). No auth cookie, password, pilot bearer token or real player data is recorded.
- `tests/NativeChecks.csproj`: executable core parity, wire replay and live fixture smoke checks.
- `tools`: disposable server, golden recording and profile reduction tools.
- [Protocol contract](PROTOCOL.md) · [Remaining parity/platform work](ROADMAP.md) · [Measured/unmeasured results](VALIDATION.md).
