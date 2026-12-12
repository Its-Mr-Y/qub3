# Native profiling and acceptance

## Actual status

**There are no Unity player captures yet.** No Editor/Hub/license was found in the standard Windows installs/registry or Linux tools. The Windows native C# checker has run, but it has no renderer and is not a frame, CPU/GPU rendering, loading or input-latency benchmark.

| Requested measurement | Current result |
|---|---|
| frame time p50/p95/p99, stalls | Not measured — Unity player unavailable |
| CPU frame/main/render time | Not measured — Unity player unavailable |
| GPU frame time | Not measured — Unity player/GPU capture unavailable |
| Unity/process memory | Not measured for game — no Unity player |
| launch/login/world/first interactive frame | Not measured for game; checker elapsed time is **not** game loading time |
| input-to-photon latency | Not measured — physical input/display capture required |
| network bytes and reconnect | Measured by core checker only; see validation, not a frame-performance claim |

No target FPS or budgets are claimed as achieved. Select reference hardware/display mode first; proposed 60 Hz/16.67 ms and memory/load budgets must be approved and validated against measurements rather than invented here.

## Capture procedure after a real build

1. Build both release-like and development-profile Windows x64 players on the pinned licensed Editor. Record Git SHA, Unity/package versions, build flags, graphics API, OS, CPU/GPU/driver, RAM, controller model/connection, display refresh/resolution/VSync, quality and server/tick/latency configuration. Retain binary hashes. Verify the player is native and contains no web page/Electron runtime.
2. Run **on physical target hardware**, not in the Editor, a headless browser, emulator or a headless core checker. Warm shaders separately; capture cold launch and first-run compilation separately from warm steady-state.
3. Add `-qub3Profile` when building and `--profile-native` when launching. Capture CSV is under `%USERPROFILE%/AppData/LocalLow/QUB3/QUB3 Native Preview/profiles` (Unity `Application.persistentDataPath`). NativeMetrics records raw frame interval, `FrameTimingManager` CPU/GPU frame data, Unity allocated bytes, process working set, network bytes and correction magnitude. Unsupported timing returns `NA`, never a fabricated zero. Capture overhead is not zero: compare against the non-profile build with PresentMon/PIX/ProfilerRecorder as appropriate.
4. `login_completed_s` and `world_ready_s` comments record player-relative stage times. These are **not** a complete cold-start/first-interactive measurement. Add an external process launch timestamp, first present and input acceptance markers, then report cold/warm load distributions over at least 20 launches.
5. Run 60 s warm-up then >=5 minutes per Hub idle, Hub crowded, full-speed/boost turning/braking and reconnect scenario. Later repeat combat/station/fishing after those features exist; current slice cannot benchmark them. Collect Unity main/render-thread/GC markers and platform GPU capture/PresentMon, not only average FPS. Keep raw trace, percentile summary and stalls >33/50/100 ms. Track memory at boot, world-ready, steady-state, after 10 reconnects and after scene teardown (leak check).
6. Reduce actual CSV with `node native/tools/summarize-profile.cjs <capture.csv>`. It computes p50/p95/p99, maxima and available sample counts. This tool has synthetic unit checks only until a real capture exists. Do not pass invented/sample rows off as game measurements.
7. `sample_to_lateupdate_ms` is software input-sampling-to-LateUpdate scheduling time, **not input latency**. Measure true button/motion-to-visible-pixel latency with a high-speed camera or hardware trigger + photodiode on the physical display; report method, sample count/p50/p95, wired/wireless device and display mode. Include controller/keyboard event-to-simulation-to-render software stamps separately. VSync/frame queue and input device transport are not captured by the software counter.
8. GPU/memory/load/input budgets must be met on Windows before claiming a playable performance milestone. Repeat native API builds on macOS/Metal and Linux/Vulkan with real peripherals. Each console requires approved SDK/devkit capture tools and hardware, platform policies and certification; desktop data cannot substitute.
