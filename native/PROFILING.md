# Native profiling and acceptance

## Docking continuation

[Docking report](evidence/hub-docking/REPORT.md) adds an actual **300-second secured-on-deck Linux development-player soak**, 23,880 frames, with normal-command approach, server-confirmed takeoff and same-pilot reconnect. [Raw CSV, gzip](evidence/hub-docking/pre-shadow-soak.csv.gz) and [summary](evidence/hub-docking/pre-shadow-soak-summary.json) are preserved. This capture predates the directional-shadow correction; do not present it as the final shadow-enabled build performance. It is software llvmpipe, not hardware GPU evidence. Frame interval p50/p95/p99 **12.515 / 18.349 / 22.379 ms**; peak Unity allocated **103,839,225 B**, process working set **703,950,848 B**. GPU/render-thread timing and input latency were unavailable; automated approach bypasses hardware sampling. The **final shadow-enabled** 300-second soak passed with 10,307 frames: p50/p95/p99 **29.846 / 37.953 / 43.975 ms**, peak Unity/process **104,391,169 / 725,524,480 B**, GPU/render-thread NA. [Final summary](evidence/hub-docking/profile-summary.json), [raw gzip](evidence/hub-docking/profile.csv.gz). Shadow cost on llvmpipe is substantial; this is not a hardware-budget pass or an isolated A/B comparison. Extracted package keyboard-event acceptance also passed; its separate software sample→LateUpdate p50/p95 **0.339 / 0.474 ms** is not physical input latency. See details and loading markers in the report.

## Earlier actual Linux development capture

Actual player CSV: [raw](evidence/faithful-linux/profile.csv), [summary](evidence/faithful-linux/profile-summary.json). Unity 6000.0.62f1, Mono development build, 1280×720 window, VSync 1, OpenGLCore, Linux/WSL display, i9-13900F, **llvmpipe LLVM 20.1.2 software GPU**. This is a short 788-frame acceptance capture including load/reconnect, **not representative desktop-GPU performance or a five-minute soak**.

| Measurement | Actual result |
|---|---|
| Frame interval p50 / p95 / p99 | **13.017 / 17.035 / 33.477 ms**; worst **2621.139 ms** during startup/load |
| FrameTiming CPU p50 / p95 / p99 | **13.010 / 17.028 / 23.658 ms**, 784 available samples |
| Main Thread recorder p50 / p95 / p99 | **13.014 / 17.026 / 23.656 ms**, 787 samples; includes waiting, not isolated busy CPU work |
| Render thread / GPU time | **Unavailable (NA)** from this configuration; no invented zeros or hardware-GPU claim |
| Unity allocated / process working set peak | **103,539,039 / 662,876,160 bytes** (~98.7 / 632.2 MiB) |
| Player-relative login / first world-ready | **2.966 / 4.661 s**; reconnect world-ready 13.695 s. Does not include externally measured process-start-to-first-present |
| Software input-sample → LateUpdate p50 / p95 | **0.586 / 0.989 ms**, 503 samples; NOT input-to-photon latency |
| Physical input latency | **Not measured**; hardware trigger/camera/display measurement still required |

No performance budget is accepted as met. CPU frame/Main Thread values include scheduling/waits and must not be equated with useful CPU execution. The capture includes cold stalls and reconnect work. Release-like build comparison, hardware GPU captures, longer scenarios, audio/peripheral acceptance, cold/warm launch distributions and leak/soak tests remain outstanding. Earlier preview's “no player captures” status is superseded by these files, not by synthetic checker timings.

## Capture procedure after a real build

1. Build both release-like and development-profile Windows x64 players on the pinned licensed Editor. Record Git SHA, Unity/package versions, build flags, graphics API, OS, CPU/GPU/driver, RAM, controller model/connection, display refresh/resolution/VSync, quality and server/tick/latency configuration. Retain binary hashes. Verify the player is native and contains no web page/Electron runtime.
2. Run **on physical target hardware**, not in the Editor, a headless browser, emulator or a headless core checker. Warm shaders separately; capture cold launch and first-run compilation separately from warm steady-state.
3. Add `-qub3Profile` when building and `--profile-native` when launching. Capture CSV is under `%USERPROFILE%/AppData/LocalLow/QUB3/QUB3 Native Preview/profiles` (Unity `Application.persistentDataPath`). NativeMetrics records raw frame interval, `FrameTimingManager` CPU/GPU frame data, Unity allocated bytes, process working set, network bytes and correction magnitude. Unsupported timing returns `NA`, never a fabricated zero. Capture overhead is not zero: compare against the non-profile build with PresentMon/PIX/ProfilerRecorder as appropriate.
4. `login_completed_s` and `world_ready_s` comments record player-relative stage times. These are **not** a complete cold-start/first-interactive measurement. Add an external process launch timestamp, first present and input acceptance markers, then report cold/warm load distributions over at least 20 launches.
5. Run 60 s warm-up then >=5 minutes per Hub idle, Hub crowded, full-speed/boost turning/braking and reconnect scenario. Later repeat combat/station/fishing after those features exist; current slice cannot benchmark them. Collect Unity main/render-thread/GC markers and platform GPU capture/PresentMon, not only average FPS. Keep raw trace, percentile summary and stalls >33/50/100 ms. Track memory at boot, world-ready, steady-state, after 10 reconnects and after scene teardown (leak check).
6. Reduce actual CSV with `node native/tools/summarize-profile.cjs <capture.csv>`. It computes p50/p95/p99, maxima and available sample counts. The reducer has a synthetic unit check and has now reduced the actual Linux capture linked above. Do not pass invented/sample rows off as game measurements.
7. `sample_to_lateupdate_ms` is software input-sampling-to-LateUpdate scheduling time, **not input latency**. Measure true button/motion-to-visible-pixel latency with a high-speed camera or hardware trigger + photodiode on the physical display; report method, sample count/p50/p95, wired/wireless device and display mode. Include controller/keyboard event-to-simulation-to-render software stamps separately. VSync/frame queue and input device transport are not captured by the software counter.
8. GPU/memory/load/input budgets must be met on Windows before claiming a playable performance milestone. Repeat native API builds on macOS/Metal and Linux/Vulkan with real peripherals. Each console requires approved SDK/devkit capture tools and hardware, platform policies and certification; desktop data cannot substitute.
