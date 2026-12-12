# Native damage, death and automatic Hub return checkpoint

This is a **development-only local acceptance observer**, not a gameplay-authority
change or full combat parity. `NativeDeathSmoke` drives ordinary movement commands
through `NativeApp`; it never calls receive, Step, Flush, damage, kill, respawn,
reconnect or server save APIs. Node remains authoritative. Default players do not
instantiate the component. Build a Linux development player as in `native/README.md`.
Windows build support is not installed in this environment.

```sh
node native/tools/local-server.cjs 18814
# Separate terminal; use a disposable HOME and capture directory:
QUB3_NATIVE_CAPTURE_DIR=/tmp/qub3-death-capture ./QUB3-Native \
  --native-server http://127.0.0.1:18814 --native-death-smoke \
  --native-death-timeout 600 --profile-native
```

Use only the helper's fresh one-human synthetic pilot, never a live service or
existing player data. The observer enters Hub, follows ordinary gate waypoints,
shows the actual current Black Rim cargo warning for at least one second and
**automatically activates its semantic accept action**. That is not human consent
or physical-device validation. It flies toward received visible hostile ships
using the same captured frame clock and canonical remote sampler as rendering;
then waits under ordinary danger. It fails on timeout if the server does not kill
the pilot. No invulnerability, teleport, fake packets or outcome injection.

The AND gate requires positive alive Rim state, received `s` health decrease,
received dead `s` and two decreasing server countdowns initially 4.5–6.5 seconds,
a `k` name matching a previously received visible hostile, a new automatic Hub
`match`, positive alive Hub state and normal subsequent command ACK, all on the
same pilot and transport generation. Kill text alone cannot satisfy death; a
reconnect cannot satisfy respawn. Automatic Hub return is **not** an `sp` in Rim.
Name matching cannot uniquely identify a bot or prove the lethal projectile.

## Actual Linux build1 evidence, December 12

External evidence: `output/native-death-acceptance-20261212/` in shared project
output. Actual Unity 6000.0.62f1 Mono development player, private virtual display,
OpenGL/llvmpipe software renderer, private audio null sink. Genuine C#9 reference
compilation and Linux build passed; not Windows, physical GPU/audio/controller or
console acceptance.

- First fixture attempt refused startup because the output-only trace helper
  failed to forward its explicit observer-output environment variable. No player
  launched. Helper-only correction retained; no game rules changed.
- Actual run2 passed natively in 196.857844 seconds. Independent verifier refused
  its incorrect assumption that `Date.now()` is monotonic: six actual server
  wall-clock backsteps, maximum 2127ms. This failure remains recorded. No root
  server clock change, gameplay guard relaxation or edited success receipt.
- Output-only outgoing observer added `process.hrtime.bigint()` and strict row
  sequence, followed by a **fresh** actual run3. Native PASS in 79.101786 seconds;
  independent PASS across 2366 actual outgoing trace rows. Server credited actor5
  **Vanta**, opposing team, humanConnected=false/no pilot token, finite bot
  skill; native received name agrees. This proves server credit, **not a specific
  lethal projectile or damage-call attribution**. Countdown5.97→0.02s, first dead
  snapshot to automatic Hub match5984.122268ms, resumed server ACK58; same pilot
  and generation1. Exactly one connected human. No raw auth/tokens recorded.
- All501 Unity inputs remained unchanged through both real runs and fresh
  controller/reconnect plus combat/remote preservation players. Import-generated
  trailing whitespace was normalized only after frozen readbacks.
- Independent verifier retained its positive and refused12 wrong variants:
  native failure, changed generation/source, extra human, credited human/pilot,
  wrong killer name, absent dead state, constant countdown, missing ACK,
  regressed monotonic time and sequence gap. These are verifier tests, not12
  additional gameplay runs.

Visually inspected actual run3 dead-countdown and automatic Hub-return PNGs:
legible bounded death panel and server killer/countdown; voxel actors and Hub
station return rendered. Existing lower gear banner crosses the ship and traffic
labels crowd the center. No pixel-aligned browser reference was captured.
**Screenshot receipt limitation:** nine captures requested, eight saved; `hub-ack`
and `final` were requested in one frame and the deferred capture saved only final.
Do not claim the missing `death-07-hub-ack.png` exists. Gameplay ACK is independently
recorded. A future capture queue should serialize same-frame requests.

Remaining: nonzero cargo loss/preservation and fitted-module scenarios, higher
spawn in-place respawn, human PvP/kill attribution, all weapon/ability outcomes,
full source UI/FX/sound parity, malformed/disconnect recovery across death, and
controlled hardware performance/input-to-photon measurements. This checkpoint
must not close the full feature checklist.
