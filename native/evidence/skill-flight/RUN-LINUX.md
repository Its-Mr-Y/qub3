# Run the bounded Linux skill-flight development player

Local native Unity Mono **Development** preview; not a release, Windows/console
build, full ability/game implementation or approved public redistribution.
Use only disposable synthetic data. Node remains authoritative.

Source `e63754774dd845f4cca52651f69a7a45fa089c81`, branch
`dev/native-skill-flight-20261212`, draft PR39. From the reviewed checkout with
Node24/dependencies installed:

```sh
node native/tools/local-server.cjs 18294 --skill-hull-fixture interceptor
```

Wait for `DISPOSABLE NATIVE PREVIEW`. Do not import player saves. This opt-in
fixture selects one new synthetic pilot's owned/equipped hull offline; it does
not change health/protection/position/AI/cooldown/effect outcomes. Use another
exact original SHIPSKILL hull if needed. Default helper without that option
keeps original equipment; combat fixture combinations are rejected.

The actual runnable player is under
`output/native-skill-flight-20261212/runnable-linux/QUB3-Native`.
Extract `QUB3-Native-Linux-skill-flight-e637547.tar.gz` to another folder if desired:

```sh
tar -xzf QUB3-Native-Linux-skill-flight-e637547.tar.gz
./QUB3-Native-Linux/QUB3-Native --native-server http://127.0.0.1:18294 \
  --native-skills --profile-native -screen-width 1280 -screen-height 720 \
  -screen-fullscreen 0
```

Archive149208199 bytes, SHA256:
`2a1ac60bd40ce41be2b5fd42b01a4bd5cd75dee87412f40d683e03f9ad63a99c`.
Runtime includes197 files/two font-license texts; only two debug symbol files are
omitted. Package readback verifies all runtime bytes against the original build.
Actual extracted-player acceptance has a separate receipt; a hash alone does not
prove successful play.

Sign in with **public disposable fixture only**:
`nativefixture` / `fixture-native-password`. An actual Linux desktop/audio/OpenGL
driver is needed. Do not put `-nographics` on a graphical player. The Editor's
batch `-nographics` build option does not disable the built renderer.

Keyboard/controller flight controls are retained. F/Y=Flares, R/D-pad Up=Repair,
C/D-pad Left=hull skill; dock F/Y opens services instead. Use native menu
Reconnect on1.5, not R. Source-ordered ability movement is predicted locally;
received timers still display Node's accepted state. Scoped remote tether-owner
binding, every effect/hit/deployable/teleport, active-device/custom labels,
fitted UI and full game parity are incomplete.

Default remains1.2; `--native-sectors` requests1.3, `--native-combat` requests1.4;
only explicit skills flags request1.5. Loopback-only development endpoint guards
stay intact. Ctrl+C stops only the helper's own synthetic server and temporary
files. Never point this preview at the live service or player data.

For development virtual-keyboard acceptance, use a fresh private capture folder
and isolated HOME/XDG_CONFIG_HOME, and a new disposable server per hull:

```sh
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-skill-flight \
  ./QUB3-Native-Linux/QUB3-Native --native-server http://127.0.0.1:18294 \
  --native-skills-smoke --profile-native -screen-width 1280 -screen-height 720 \
  -screen-fullscreen 0
```

Add `--native-skills-cockpit` **to that smoke** to use a real V key edge and the
read-only canopy/five-texture observer after positive cooldowns. It does not
write gameplay/view state directly. These are not physical-device or pixel-aligned
browser tests. Reviewed automation used a private X11/PulseAudio null sink and
software llvmpipe; its FPS/CPU/input-sample metrics are not a hardware budget.

Build instructions: [native README](../../README.md).
Contract: [skill-flight/profile](../../parity/SKILL-FLIGHT-CONTRACT.md).
Windows build module is absent; Mac/module/hardware and each console's approval,
SDK/module/license/devkit/testing/certification remain separate open gates.
No main merge, live deployment, Steam/console submission or public release.
