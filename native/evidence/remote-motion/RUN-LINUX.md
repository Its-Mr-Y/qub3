# Run the local native remote-flight development preview

Source `2d9a30a6078f39136ef781eba8f39607e7e59382`, [draft40](https://github.com/Its-Mr-Y/qub3/pull/40),
**not merged/deployed or a complete port**. A licensed Unity6000.0.62f1 Linux
Editor built the actual Mono Development player. No browser/Electron runtime.
Windows support is not installed; macOS and consoles are not built/validated.

## Local artifact

Under the shared project output directory:

```text
output/native-remote-flight-20261212/
  QUB3-Native-Linux-remote-flight-2d9a30a.tar.gz
  runnable-linux/QUB3-Native
  extracted-package-check/QUB3-Native-Linux/QUB3-Native
```

Archive149,234,495 bytes; SHA-256:

```text
bd46694aa21fa9597617d9fa981064ba108ec9eec8b50f97ddd8f20ee8cad08a
```

[Package receipt](PACKAGE-RECEIPT.json) and [independent197-file readback](package-readback.json).
Only two `_s.debug` symbol files were omitted; both OFL font-license files are
included. This is a local debuggable preview, not a signed installer or approved
release/store/public-distribution artifact. Private asset publication/licensing
and release security still need owner review.

## Start a fresh disposable server

From this development checkout with Node24 and pinned dependencies:

```sh
pnpm install --frozen-lockfile
node native/tools/local-server.cjs 18092 --combat-fixture
```

Wait for `DISPOSABLE NATIVE PREVIEW`. It stages reviewed source and synthetic data
in its own new temporary directory, keeps real authentication enabled, binds game
and admin to loopback18092/18093, and never imports live saves or account data.
Occupied ports fail rather than stopping another process. Use the helper's
printed disposable credentials; never real pilot data. Stop that helper with
Ctrl+C after testing so its own temporary fixture is cleaned up.

Extract the archive, then in a second terminal:

```sh
cd QUB3-Native-Linux
./QUB3-Native --native-server http://127.0.0.1:18092 --native-skills
```

`--native-skills` explicitly negotiates1.5 flight/fire/skills and original sector
travel; default without opt-in flags remains1.2 Hub/services. Existing mappings
and menus are described in [native README](../../README.md). On1.5 R requests
Repair Kit, not reconnect; use the native menu for reconnect. Sign in, enter Hub,
fly using the native keyboard/mouse/controller input, use the original gates and
reconnect to the same synthetic pilot. No physical-peripheral acceptance is
implied by virtual-device automation.

## Rebuild locally

From the checkout root:

```sh
unity-editor -batchmode -nographics -quit -projectPath "$PWD/native/Unity" \
  -executeMethod Qub3.UnityClient.Editor.SoundtrackBuild.Linux -qub3Profile \
  -logFile /tmp/qub3-remote-build.log
```

The Editor preflights validate actual imported meshes, fonts, shader/resources,
WorldView actor/lifecycle fixtures and cockpit/layers before building. Do not
use `-nographics` for the graphical player. The real build is written to
`native/Unity/Builds/Linux/QUB3-Native` unless the documented build-dir override
is supplied.

## Optional development acceptance

Run only against a fresh disposable combat fixture with a **fresh** capture dir
and isolated HOME/preferences, display and audio sink. The normal interactive
Windows desktop must not be used for pointer-lock automation. Lead receipts use
private Xvfb/null-sink isolation on Linux, not physical devices.

```sh
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-remote-capture \
  ./QUB3-Native --native-server http://127.0.0.1:18092 \
  --native-combat-smoke --native-remote-check \
  --native-remote-output /tmp/qub3-remote-capture/remote-render.json --profile-native \
  -screen-width 1280 -screen-height 720 -screen-fullscreen 0
```

Require BOTH combat and remote receipts to finish/pass, zero remote failures,
nonempty remote IDs and at least ten distinct frames with rendered remotes in
Drift. Combat smoke alone owns ordinary flight, virtual input, authoritative shot
observation, ACK, reconnect and quit; passive observer does not override its exit
code. Missing/pending/failed observer output means failure regardless of process
code. No fabricated actors or position writes are used. Observed counters do not
prove unvisited paths. See [bounded report](REPORT.md), [runtime contract](../../parity/REMOTE-MOTION-CONTRACT.md)
and [offline original-source/Core commands](../../../tests/RemoteMotionChecks/README.md).
