# Native original soundtrack — tested development checkpoint, 2026-12-12

Branch `dev/native-faithful-audio-20261212`, based on lead docking checkpoint `8ebc867`. This is an internal owner-development contribution, **not a merge, deployment, public media license, Windows build or full-game-port completion**.

## Integration

Cherry-pick the soundtrack commit onto the lead development branch. All additions are new files; **no NativeApp, Core Game, protocol/server, browser source or existing build entry point was changed**. `NativeSoundtrack` attaches itself to the existing `NativeApp` after scene load, reads the real current `Game`, and owns one dedicated child `AudioSource`. `NativeApp.CurrentGame`, `Game.Session.Connected`, `Game.Playing`, server-confirmed `Game.Docked`, local HP and gear are the only gameplay inputs. The current native client accepts Hub only; no invented sector mappings/fades were added.

The original five tracked local media files are byte-identical in `Resources/OriginalAudio`: Enigma, Stalled, Fling, Adrift, Docked. Import is **Streaming / PCM / stereo / preserve sample rate / no preload / background load**. PCM avoids another lossy MP3 encoding but increases artifact size and does not claim bit-perfect preservation of 24-bit source WAVs. Only one active imported clip is retained; header lookup uses synchronous `Resources.Load` (not an invented asynchronous loader).

```sh
# Node 24 and pinned repo dependencies, from repository root:
node native/tools/export-original-audio.cjs --verify
# Do not use --export during verification; it is the deliberate regeneration path.
unity-editor -batchmode -nographics -quit -projectPath "$PWD/native/Unity" \
  -executeMethod Qub3.UnityClient.Editor.SoundtrackBuild.Linux -qub3Profile \
  -logFile /tmp/qub3-soundtrack-build.log
```

`SoundtrackBuild.Linux/Windows/Mac` validates exact original bytes/imports then calls the existing visual/build pipeline. Only Linux was executed. The original `Build` entry points still exist; use the soundtrack wrapper to retain its audio validation gate. No NativeApp hookup is required for playback.

**Lead station-overlay integration:** current compact top-right music panel can overlap the newer station screen. In the lead's protocol1.2 checkout only, add `if (app.Services != null && app.Services.Open) return;` in `NativeSoundtrack.OnGUI` after its initialization guard. `NativeApp.Services` is public in the lead station branch but absent in this tested1.1 base; do not apply that adapter to this older base. The separate local `integration-station-overlay.patch` is supplied for review, not counted as part of this tested artifact. This preserves music playback while station UI owns presentation. Broader settings/controller UI integration remains lead-owned.

Native soundtrack-only PlayerPrefs use `qub3.native.soundtrack.*`; browser/account settings are not migrated and the music “master” does not claim to govern procedural engine/SFX. User pointer/key gestures start/retry music without consuming native flight input. Defaults are `.8 * .65`; focus/hidden/zero-volume pause/resume, shuffle queue, Next disabling and flight-track seek restore mirror the reviewed browser selector. No account/cookie data is stored here.

## Actual evidence

- Pinned Unity **6000.0.62f1** imported all five exact files, validated real `AudioClip` stereo44.1kHz metadata, source SHA256 and streaming settings. [Import receipt](original-audio-import-result.json).
- Serialized development player build exited **0**, existing visual/gear checks passed. Artifact ~305 MiB, local only. [Artifact manifest](development-package-manifest.json). [195-file tested source manifest](tested-source-manifest.json), independently checked after build and both runs: [unchanged:true, zero changed files](frozen-source-check.json). Only ProjectSettings trailing whitespace is normalized in the source receipt; no semantic settings change was made.
- **Actual Linux player**, Xvfb isolated display, explicit ALSA/Pulse null sink, all five real streaming clips: passive isolated `OnAudioFilterRead` nonzero samples **and** advancing real playheads; **7.259s**, zero Unity errors, runner exit0. [Full result](audio-player-result.json), [isolation/routing](audio-isolation-result.json). This is decoded output, not physical speaker/microphone proof.
- The same player passed confirmed-Hub docking predicates/Next block/flight seek restoration, volume multiply, lost-focus+hidden+zero-volume pause/resume, normal circular playlist, real WAV completion→next track, actual one-shot load failure and explicit SAME-track gesture retry with real PCM, selector stale play-start rejection, and cleanup. The stale-token assertion is a pure selector check, **not an asynchronous Unity clip-load test**.
- **Disposable loopback server18120/18121, real Game LiveContext, no synthetic context override:** flight Enigma `10.261315s`→server-confirmed Docked loop/Next disabled→normal takeoff Enigma `10.303991s`, 976,926 nonzero soundtrack samples. [Real-context result](live-docking-audio-result.json).
- Existing normal-command approach/virtual keyboard-G docking smoke also passed same-pilot reconnect, generations1→2, distance399m, zero rendering errors. [Regression receipt](docking-regression-result.json). Synthetic fixture/helper was shut down and temporary state removed; no production service/player data touched.
- Reviewed model/source differential:54 assertions; actual original JS oracle reproduced the previous19-event trace. Asset verifier negative controls rejected changed Fling bytes, missing Adrift and source drift in temporary fixtures. Verification does not regenerate assets.

## Failures and boundaries retained

First Unity compile caught obsolete `AudioImporter.preloadAudioData`; corrected to `defaultSampleSettings.preloadAudioData`. A later attempted nonpublic `normalize` API was rejected by actual Editor compilation and removed; stereo remains unchanged (`forceToMono:false`, normalize-if-mono flag inert). Graphical Editor attempt did not enter successful playback; it stopped at licensing/startup and was terminated only in this owned project. Batch import/build and the real player were subsequently successful, with no licensing configuration/shared process changes.

A worker wrote an extra smoke case after the first freeze; the first build is therefore **not source attestation**. A subsequent serialized build verified195 files before/after and is the artifact tested here. The initial player failed the strict PCM/playhead gate, rather than falsely passing titles. Dedicated virtual display focus plus an explicit silent ALSA sink configuration resolved the unavailable-output path; because both environment changes were made, neither alone is asserted as the unique cause. First failed attempts/raw logs remain in `PROJECT QUB3/output/unity-port-assist-20261212` outside Git evidence.

Still unvalidated: physical keyboard/controller/speakers, Windows/macOS codecs/builds, console/Steam, target-hardware performance, graphical whale/render parity, native shared settings/menu accessibility and full game modes/sectors. Original media redistribution requires owner provenance/rights confirmation before public builds. No live/API-version or production manifest comparison was attempted because no deployment was authorized.

## Opt-in checks

Development player: `--native-audio-smoke` runs synthetic audio-only context checks without auth/server. `--native-docking-smoke --native-audio-live-check --native-server http://127.0.0.1:<fresh-port>` runs real-context music alongside existing disposable docking acceptance; the audio observer scopes/restores local music prefs only and never overrides Game/commands. Set `QUB3_NATIVE_CAPTURE_DIR` per run. Do not use player `-nographics` for PCM/render acceptance. All override/fault-injection/smoke components compile out of non-development players.
