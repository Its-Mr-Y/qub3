# Native settings and local engine audio — bounded parity contract

This adds native presentation/preferences, not gameplay authority. The Node server,
accounts, progression and live databases are unchanged; protocol remains native 1.2.
The full-feature checklist remains incomplete.

## Settings

`NativeSettings` saves only five camera/display preferences and four existing-format
audio preferences: `qub3.native.settings.{fullscreen,vsync,frameCap,fov,cockpit}` and
`qub3.native.soundtrack.{master,music,eng,bgMute}`. It stores no credentials, cookies,
pilot identity, authoritative inventory, currency or progression. Nonfinite/malformed
values have bounded defaults; cap values are 0/30/60/120/144/165/240, FOV 60–100,
volumes 0–1. Browser defaults are master .8, music .65, engine 1, mute-unfocused on,
FOV 70 and unlimited cap. On the **first launch** window mode and cap inherit the
existing Unity/command-line values until their rows are explicitly chosen; editing
music must not silently override a windowed launch. Reset chooses browser defaults.
On desktop, VSync overrides Unity targetFrameRate: the cap is effective with VSync off.

Pause → Settings is real IMGUI with keyboard/D-pad navigation, measured scroll
selection and Back/Reset. Open and close frames suppress flight axes/throttle/boost
and do not double-apply gear/engine keys. Controller sensitivity/deadzone/remapping,
mouse steering, quality presets, render scale, dynamic resolution, anti-aliasing,
resolution selection and full accessibility/UI parity are **not implemented**.

## Engine graph and ownership

The original `public/_partB.js` engineOn/engineUpd graph has two saw oscillators
(initial 48/48.7 Hz), a lowpass (initial 300 Hz, Web Audio default Q=1 **dB**), and
initial zero gain. Targets use actual predicted m/s, successful predicted boosting,
engine-off, match state and a read-only authoritative local-alive presentation bit:

- A/B = 40/40.7 + speed × .35 + (boosting ? 25 : 0) Hz;
- cutoff = 220 + speed × 5 + (boosting ? 500 : 0) Hz;
- gain = alive && !engineOff && inMatch ? .045 : 0;
- pitch/filter time constant .1 s; gain .15 s; immediate bus master × engine volume,
  zero when the background-mute policy applies.

`Game.LocalAlive` retains the local match alive flag, snapshot flags bit 1, and
local spawn/kill/removal/left/reset events; cloak does not hide the local pilot from
itself. This is **not** frame-by-frame parity with speculative browser killLocal,
its spawn grace period, or missing full native death/respawn presentation.

`EngineAudioVoice` is hosted on an owned child, separate from the original soundtrack
child. A looping silent carrier keeps real native callbacks active. The callback
reads one atomic immutable (DSP, parameters) pair; no Unity APIs, locks or managed
allocations occur in the normal DSP callback. Main-thread snapshots do allocate.
Device rebuild/disable can reset the DSP. Transport gaps instead target silence
without restarting the oscillator phases/filter; menus are not engine-off commands.
An already-running callback may finish one old block during teardown. Audio device
hot-swap/suspend/threading still requires hardware acceptance.

This native PolyBLEP saw / RBJ lowpass is an approximation of Web Audio wavetable
synthesis. The safety hard cap is **not** the browser's shared dynamics compressor.
No bit-exact PCM, perceptual equivalence, remote ship audio, weapon/UI/rope/whale SFX,
physical speakers, console audio or complete mixer parity is claimed.

## Repeatable checks

```sh
node --test native/tools/settings-audio.test.cjs
dotnet build native/tests/EngineChecks.csproj -t:Rebuild
dotnet native/tests/bin/Debug/net8.0/EngineChecks.dll native/fixtures/engine-audio-oracle.csv
dotnet build native/tests/SettingsChecks.csproj -t:Rebuild
dotnet native/tests/bin/Debug/net8.0/SettingsChecks.dll
dotnet build native/tests/AliveChecks.csproj -t:Rebuild
dotnet native/tests/bin/Debug/net8.0/AliveChecks.dll native/fixtures/recorded-session.json
```

Direct execution after an explicit rebuild avoids shared test-project incremental
apphost reuse. The engine oracle executes seven actual reviewed browser engineUpd
cases; three independent transfer-response fixtures distinguish Q=1 dB from Q=1
linear. DSP tests cover smoothing, immediate mute, nonfinite inputs, allocation,
mono/stereo PCM at 8/44.1/48/96/192 kHz. The settings oracle executes actual browser
defaults and checks original ranges with negative controls; the model test checks
all nine keys, malformed reload, clamps and Reset. Twelve actual-Core alive tests
include HP/flag disagreement, local cloak, kill victim index and generation reset.

Development-only `--native-engine-audio-smoke` signs into a disposable loopback
fixture and measures real voice callback PCM, carrier looping, fade/mute/mixer and
independent actual soundtrack playhead. Forced presentation probes are labelled
separately from the initial live-flight hookup; they do not move the ship or alter
server state. `--native-settings-smoke` uses virtual keyboard/pad events and actual
LastCommand/PlayerPrefs/IMGUI measurements, restoring only its nine fixture keys.
Do not combine smoke flags. Use isolated HOME/XDG_CONFIG_HOME/capture directories;
never run against a real account/live service. Null-sink PCM is not physical audio.
Real build/profile receipts are separate evidence, not inferred from source tests.
