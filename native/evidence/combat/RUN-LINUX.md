# Run the native combat development checkpoint

Source `18bc28740cd882668e3634221e406bf7b9160c10`, draft PR37, Unity6000.0.62f1,
Linux x64 Mono Development build2. Full game parity is incomplete.

Local archive (not uploaded to a store):
`C:/Users/defyd/OneDrive/Desktop/PROJECT QUB3/output/native-combat-20261212/QUB3-Native-Linux-combat-18bc287.tar.gz`

149,191,773 bytes; SHA256
`cd4f7a2739150b9a08c57d4596c73c8e0e24b4622cd88db919a9f84a288f253f`.
197 runtime files, with two debug-symbol files omitted and both OFL font licenses
retained. Build-manifest hashes link the original build and independent extraction.
Development/debug options are not a shipping/security-reviewed release.

From this development checkout with Node24/pnpm11.25.0 installed:

```sh
pnpm install --frozen-lockfile
# New temporary synthetic pilot with genuinely owned laser/kinetic equipment.
node native/tools/local-server.cjs 18190 --combat-fixture
# Another terminal: extract to a new folder and run the native player.
tar -xzf QUB3-Native-Linux-combat-18bc287.tar.gz
./QUB3-Native-Linux/QUB3-Native --native-server http://127.0.0.1:18190 \
  --native-combat -screen-width 1280 -screen-height 720 -screen-fullscreen 0
```

Fixture sign-in `nativefixture` / `fixture-native-password` is public disposable
local test data only. Wait for `DISPOSABLE NATIVE PREVIEW`. Helper owns an OS temp
directory; real authentication remains on, game/admin bind loopback. Occupied
ports fail; never stop unrelated processes or use live saves. Ctrl+C stops only
this helper and its staged server. No combat outcomes/HP/AI/physics are injected;
loadout is seeded offline before the real server boots.

Mouse steers the source cursor; W/S and wheel control throttle; Q rolls; Space
boosts; gamepad sticks/buttons use source-derived default mappings. Mouse0/RT
fires primary, Mouse2/LT secondary (trigger strictly>.35); Esc/Start opens the
menu. Normal Hub safety/protection still applies; fly through the actual Drift
gate before testing guns. Native1.4 is explicit; omitting `--native-combat`
requests default1.2, and `--native-sectors` alone requests1.3 with no firing.
Current nose-fire has no target/lead/lock assist. The HUD skill placeholders are
not functional abilities. See native README for camera, docking and controls.

For the real development smoke, use a new fixture and a private display/audio
sink, never the interactive desktop:

```sh
QUB3_NATIVE_CAPTURE_DIR=/absolute/new/capture-dir \
  ./QUB3-Native-Linux/QUB3-Native --native-server http://127.0.0.1:18190 \
  --native-combat-smoke --profile-native --profile-native-sectors \
  -screen-width 1280 -screen-height 720 -screen-fullscreen 0
```

This queues virtual InputSystem devices, checks15 input phases/server ACK, flies
normally Hub→Drift, sees own server laser/projectile events, reconnects and writes
JSON/screenshots. Virtual focus policy is smoke-only; normal focus braking is
retained. It does NOT test damage/death/all weapons or physical peripherals.

To rebuild instead, import native/Unity with the pinned licensed Linux Editor:

```sh
unity-editor -batchmode -nographics -quit -projectPath "$PWD/native/Unity" \
  -executeMethod Qub3.UnityClient.Editor.SoundtrackBuild.Linux -qub3Profile \
  -logFile /tmp/qub3-native-combat-build.log
```

Inspect a real successful build and its preflights before running
`native/Unity/Builds/Linux/QUB3-Native`. Do not run the player with `-nographics`.
Windows module is absent; macOS unverified. Desktop code/builds do not satisfy
Xbox/PlayStation/Nintendo access, NDA SDK/devkit/identity/testing/certification.
No main merge, live deployment, player migration or store upload is authorized.
