# QUB3 native Linux original-sector checkpoint — internal development only

Source `969b967738b23acb310bae5756cbcc90030432b3`, branch `dev/native-sector-traversal-20261212`, stacked draftPR34. Unity6000.0.62f1/Linux Mono Development build6. Not full parity, a repository release, shipping build, Windows/macOS or console acceptance. Development debugging is enabled; keep it on trusted local networks. No main merge/deploy/live data/store action authorized.

Archive `QUB3-Native-Linux-sectors-969b967.tar.gz`: **149167230B**, SHA256 `e70906002c039788418b44e7cf098e6b88dce6c550c2e7f477d15165d371dba1`.197runtimefiles, only `*_s.debug` sidecars omitted; independent original/copied/extracted hashes in `BUILD-MANIFEST.json` and `package-readback.json`. Both original OFL font licenses are included under StreamingAssets/FontLicenses. Game-wide redistribution rights/security remain separate; owner-development package, not authorized public release.

## Run on a disposable local server

From the source checkout with dependencies installed and Node24 available:

```sh
node native/tools/local-server.cjs 18110
# Wait for DISPOSABLE NATIVE PREVIEW. Use a different unused port if occupied.
./runnable-linux/QUB3-Native --native-server http://127.0.0.1:18110 \
  --native-sectors -screen-width 1280 -screen-height 720 -screen-fullscreen 0
```

Only loopback endpoints accepted. Synthetic fixture username `nativefixture`, password `fixture-native-password`. Never point at live service or import real accounts/saves. The helper stages current code/public in an OS temp directory, uses real local HTTP/cookie authentication with QUB3_TEST0, and cleans its own data on normal stop. Preserve other actors' processes. `--station-fixture --collection-fixture` seeds only its disposable synthetic pilot OFFLINE for station tests; use a fresh helper for each economy scenario.

Default client stays protocol1.2/Hub. `--native-sectors` explicitly selects1.3; fly through original gates to Haven/Drift/Rim. Native Rim warning requires explicit accept per encounter; leave/reapproach requires fresh consent. Decline closes/neutralizes controls; it is not invulnerability. Original NPCs attack; weapons/skills/combat/death UI remain missing. Latest strict Rim preservation test FAILED original NPC death after successful same-live-ship reconnect; do not call it a fully accepted sector route or universal cargo-preservation promise. Haven disconnect returns to Hub by original policy; Drift can resume same location; a still-alive Rim ghost moves under original server AI, so reconnect does not promise a stationary position.

## Current controls

W/S throttle (reverse-.45/250ms neutral hold), arrows yaw/pitch, A/D strafe, Space/Ctrl lift, Q/E roll, Shift boost, X brake, Y engine, N gear, V chase/cockpit, F docked services, Esc menu, R same-pilot reconnect. Pad leftY throttle/leftX strafe, right stick look, A/B lift/descend, LB/RB roll, L3 boost, X brake, View+D-pad up engine/down gear, R3 camera, Start menu, Y services. Arrow convenience/pad end-to-end commands are not complete original mouse/cursor/assist parity; a corrected source-oracle candidate is not integrated here.

Settings: keyboard arrows/D-pad navigate; left/right adjust; Enter/A activate; Escape/Start/B back. Nine allowlisted display/camera/audio preferences, no credentials/progression. First-run CLI window/cap retained until selected; Reset restores browser defaults. Native overlay open/close frames neutral. Physical controller/text input/audio acceptance remains outstanding.

## Build

```sh
node native/tools/verify-original-art.cjs
node native/tools/export-original-audio.cjs --verify
node native/tools/verify-native-fonts.cjs
node native/tools/verify-sector-parity.cjs
unity-editor -batchmode -nographics -quit -projectPath "$PWD/native/Unity" \
  -executeMethod Qub3.UnityClient.Editor.SoundtrackBuild.Linux -qub3Profile \
  -logFile /tmp/qub3-native-sector-build.log
```

Linux Editor6000.0.62f1 is licensed; Windows build module absent. macOS unverified. Console approval/SDK/module/devkit/hardware/certification not available/accepted. Actual build runs audio/font/art/cockpit/eight sector validators and required shader checks. A Unity build success message alone does not substitute for the shader gate. Do not pass `-nographics` to a graphical player.

Development flags, separately: `--native-account-ui-smoke`, `--native-settings-smoke`, `--native-engine-audio-smoke`, `--native-pad-smoke`, `--native-collection-smoke`, `--native-cockpit-smoke`, `--native-cockpit-soak`, `--native-audio-smoke`; sector automation `--native-sector-smoke --native-sector-route haven` (or drift/rim) `--native-sector-timeout 420`. Use fresh disposable economy fixtures, isolated HOME/XDG_CONFIG_HOME/QUB3_NATIVE_CAPTURE_DIR and an owned graphical/audio environment. Virtual-device/PCM null-sink checks do not prove physical input/audio.

`--profile-native` emits raw frame/CPU/main/memory/software-input CSV; GPU/render may be unavailable. Historical `world_ready_s` means full network world receipt and mesh-build scheduled, NOT full sector mesh/controls-ready or external cold-first-present. `--profile-native-sectors` adds explicit download/mesh-ready phases (not enabled for the accepted final8 captures). Frame captures on llvmpipe are software-renderer evidence only. Full report is `native/evidence/sector-traversal/REPORT.md`; CI blocked before execution by billing/spending limits, not green.
