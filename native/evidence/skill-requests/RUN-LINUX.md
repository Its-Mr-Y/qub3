# Run the bounded Linux skill-request development player

This is a local Unity Mono **Development** preview, not a production release,
Windows/console build, full ability implementation or approved redistribution.
Use synthetic accounts only. Full game parity is incomplete.

From reviewed checkout `C:/Users/defyd/.codex/worktrees/qub3-native-unity/qub3`
(`dev/native-skills-20261212`, source206a89f), Node24/dependencies installed:

```sh
node native/tools/local-server.cjs 18224 --station-fixture --collection-fixture
```

Wait for `DISPOSABLE NATIVE PREVIEW`. In another shell, run the executable under
`output/native-skills-20261212/runnable-linux/QUB3-Native`, or extract the
`QUB3-Native-Linux-skills-206a89f.tar.gz` archive and run:

```sh
./QUB3-Native-Linux/QUB3-Native --native-server http://127.0.0.1:18224 \
  --native-skills --profile-native -screen-width 1280 -screen-height 720 \
  -screen-fullscreen 0
```

Sign in with the **public disposable fixture only**:
`nativefixture` / `fixture-native-password`. No browser/Electron is involved.
Normal player requires an actual desktop, audio service and OpenGL driver;
reviewed automation used an isolated X11/PulseAudio null-sink with llvmpipe.
Do not use `-nographics` on a graphical player.

Fly with existing keyboard/controller controls. F/Y=Flares, R/D-pad Up=Repair,
C/D-pad Left=hull skill (fighter Overcharge in the normal fixture). Dock F/Y
opens services instead. On1.5, use menu **Reconnect**, not R. The three cards
show accepted server timers. Node owns all effects and progression. Ordinary
flight/Hub/earlier station features are retained, but full ability prediction,
icons/cockpit gauges, VFX/SFX and all16 hull acceptance are not complete.

Default without `--native-skills` stays1.2. `--native-sectors` requests1.3;
`--native-combat` requests1.4. Only explicit skills flags request1.5. Do not point
this loopback-only preview or the helper at production data. Ctrl+C stops the
helper and cleans only its own temporary synthetic server.

For development virtual-keyboard acceptance, use a fresh private capture folder
and isolated HOME/XDG_CONFIG_HOME so ordinary preferences cannot be touched:

```sh
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-skill-check \
  ./QUB3-Native-Linux/QUB3-Native --native-server http://127.0.0.1:18224 \
  --native-skills-smoke --profile-native -screen-width 1280 -screen-height 720 \
  -screen-fullscreen 0
```

That flag is development-only and signs into the disposable account. It is not
physical-device, pixel-perfect art, exhaustive wire or full game acceptance.
Build instructions are in `native/README.md`; Linux module is installed,
Windows module is absent. Asset licenses/public distribution need owner review;
console approval, SDK access, devkits and certification remain separate gates.
