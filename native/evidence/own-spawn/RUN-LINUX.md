# Run the native own-spawn development preview

Source`2ae2ab0a22f991977680dabb5349cc9a37279e13`,
[draft43](https://github.com/Its-Mr-Y/qub3/pull/43), not merged/deployed/full parity.
Actual Unity6000.0.62f1 Linux Mono Development player, not browser/Electron.
Windows build module absent; macOS and consoles not built/accepted.

## Local artifact

Under the shared project output directory:

```text
output/native-own-spawn-20261212/
  QUB3-Native-Linux-own-spawn-2ae2ab0.tar.gz
  runnable-linux/QUB3-Native
  extracted-package-check/QUB3-Native-Linux/QUB3-Native
```

Archive149,233,080 bytes, SHA-256:

```text
e5267e200258939825e3631364542876c4d1aea790999eeabea157ba0cb233bd
```

All197 runtime files compare byte-for-byte with the original build and independent
extraction; two OFL font licenses included. Only two `_s.debug` symbol files omitted.
This is a local debuggable preview, not an installer, signed release or approved
store/public-distribution artifact. Publication/asset rights require owner review.

From this development checkout, with Node24 and pinned dependencies:

```sh
pnpm install --frozen-lockfile
node native/tools/local-server.cjs 18092 --combat-fixture
```

Wait for `DISPOSABLE NATIVE PREVIEW`. Uses real existing authentication against
new synthetic fixture data, loopback18092/18093 only. Does not import live saves.
Occupied ports fail rather than killing another service. Use the printed disposable
credentials, never real accounts. Stop this helper with Ctrl+C after testing.

Extract, then in a separate terminal:

```sh
cd QUB3-Native-Linux
./QUB3-Native --native-server http://127.0.0.1:18092 --native-skills
```

`--native-skills` explicitly requests1.5 fire/skills/sectors. `--native-combat`
requests1.4 fire/sectors without skill requests. Default is1.2 Hub/services.
Existing native sign-in/flight/controller/menu flows remain;1.5 R means Repair Kit,
so use the menu to reconnect. Fly Hub/Drift using original gates and reconnect to
the same synthetic pilot. Sound is received-server-confirmed and dry approximate,
not full WebAudio/speaker acceptance; [contract](../../parity/COMBAT-AUDIO-CONTRACT.md).

## Rebuild and optional automated acceptance

```sh
unity-editor -batchmode -nographics -quit -projectPath "$PWD/native/Unity" \
  -executeMethod Qub3.UnityClient.Editor.SoundtrackBuild.Linux -qub3Profile \
  -logFile /tmp/qub3-combat-audio-build.log
```

Preflights include real actor/cockpit/font/input/shader/lifecycle and preceding-draw
position checks. Do not use `-nographics` for the graphical player.

For development automation use a **fresh** capture directory and isolated HOME/
preferences/display/audio. Never use the normal interactive Windows desktop for
pointer-lock automation. Record UNIX launch epoch immediately before starting:

```sh
started=$(date +%s.%N)
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-audio-fresh \
  ./QUB3-Native --native-server http://127.0.0.1:18092 \
  --native-combat-smoke --native-combat-audio-acceptance --profile-native \
  -screen-width 1280 -screen-height 720 -screen-fullscreen 0
# Require player exit0 as well as this independent verifier (from the checkout):
python3 native/tools/verify-combat-audio-receipts.py /tmp/qub3-audio-fresh "$started"
```

A missing/stale/failed PCM receipt fails regardless of combat smoke exit0. Source
callbacks are not Play() counts, generated DSP buffers, combined engine/music PCM,
post-gain mute or speaker evidence. Normal smoke alone drives flight/fire/ACK/
reconnect/exit. Actual ten-player, extracted-package, profiling and remaining-gate
results belong to [REPORT](REPORT.md); hardware/console/full-parity gates stay open.

This checkpoint retains an original strictPCM pass and an extracted strictPCM refusal;
full audio reliability is not accepted. Known small-window HUD overlap/tiny text
and unfinished source UI/gameplay/visual parity remain. See REPORT, not the
functional player's exit code, for independent failed acceptance gates.
