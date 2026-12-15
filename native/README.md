# QUB3 Native Client & Launchers

The native client lives in `native/Unity/` (**Unity `6000.0.62f1`**, Built-in Render Pipeline, New Input System) and targets **Windows x64** and **Universal macOS (`arm64` + `x86_64`)**.

## Directory Layout

- `native/Unity/` — Unity 6000 project (`Assets/QUB3/Core`, `Assets/QUB3/Runtime`, `Assets/QUB3/Shaders`, `Assets/QUB3/Editor`)
- `native/Launcher/` — Self-updating Windows launcher (`.NET 4.8` WinForms, `Program.cs`, `build-launcher.ps1`)
- `native/tools/` — Disposable local fixture server (`local-server.cjs`) and offline asset/metadata validators

## Running Against a Disposable Local Server

Start an isolated local server with synthetic fixture data (no production data or credentials required):

```sh
node native/tools/local-server.cjs
```

- Server URL: `http://127.0.0.1:18080`
- Fixture user: `nativefixture` / `fixture-native-password`

Then launch the Unity Editor or built player with `--native-server http://127.0.0.1:18080`.

## Validation & Offline Checks

```sh
# Verify Unity .meta integrity
node native/tools/verify-unity-metadata.cjs

# Verify original art, audio, and font exports
node native/tools/verify-original-art.cjs
node native/tools/export-original-audio.cjs --verify
node native/tools/verify-native-fonts.cjs
```

## Building Players & Launchers

- **Windows x64 Player**: `Unity.exe -batchmode -nographics -quit -projectPath native/Unity -executeMethod Qub3.UnityClient.Editor.Build.Windows`
- **Universal macOS Player**: `Unity -batchmode -nographics -quit -projectPath native/Unity -executeMethod Qub3.UnityClient.Editor.Build.MacOS`
- **Windows Launcher**: `powershell -File native/Launcher/build-launcher.ps1`

## Launchers & OTA Updates

Both desktop launchers check the live release manifests (`native-latest.yml` / `mac-latest.yml`), verify SHA-256 checksums, atomically swap the game directory with rollback on error, and pull release notes from `launcher-news.yml`.
