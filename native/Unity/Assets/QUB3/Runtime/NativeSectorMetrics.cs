using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using Newtonsoft.Json;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;

namespace Qub3.UnityClient
{
    // Opt-in companion to NativeMetrics. No gameplay, network, or performance-budget authority.
    // Hooks and Finish must run on the Unity main thread. No input payloads/identities are retained.
    [DefaultExecutionOrder(32000)]
    public sealed class NativeSectorMetrics : MonoBehaviour
    {
        public const int MaxFrames = 72000;
        public const int MaxTransitions = 256;
        public const int MaxPhases = 1024;
        public const int MaxMemorySamples = 512;
        const double MemoryPeriodSeconds = 5;
        public static NativeSectorMetrics Active { get; private set; }

        readonly FrameTiming[] timings = new FrameTiming[1];
        List<FrameSample> frames;
        List<Transition> transitions;
        List<Phase> phases;
        List<MemorySample> memory;
        ProfilerRecorder mainThread, renderThread, gcAllocated;
        Transition current;
        long origin, firstInput, lastInput, inputCount;
        long droppedFrames, droppedTransitions, droppedPhases, droppedMemory;
        ulong lastFrameTimingStamp;
        bool capturing, finished, inputSubscribed, timingEnabled, memoryRequested;
        string sourceFingerprint, outputPath, startedUtc, inputKind;
        double nextMemory;
        int highestGeneration = -1, sessionEpoch;
        long? highestWorldEpoch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatic() { Active = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!OptedIn() || Active != null)
                return;
            var root = new GameObject("QUB3 Sector Metrics (opt-in)");
            DontDestroyOnLoad(root);
            root.AddComponent<NativeSectorMetrics>();
        }

        static bool OptedIn()
        {
            return Array.IndexOf(Environment.GetCommandLineArgs(), "--profile-native-sectors") >= 0;
        }

        void Awake()
        {
            if (!OptedIn() || (Active != null && Active != this))
            {
                enabled = false;
                return;
            }
            Active = this;
            origin = Stopwatch.GetTimestamp();
            startedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            frames = new List<FrameSample>(MaxFrames);
            transitions = new List<Transition>(MaxTransitions);
            phases = new List<Phase>(MaxPhases);
            memory = new List<MemorySample>(MaxMemorySamples);
            var args = Environment.GetCommandLineArgs();
            int sha = Array.IndexOf(args, "--native-sectors-source-sha256");
            if (sha >= 0 && sha + 1 < args.Length)
                SetSourceFingerprint(args[sha + 1]);
            mainThread = StartRecorder(ProfilerCategory.Internal, "Main Thread");
            renderThread = StartRecorder(ProfilerCategory.Internal, "Render Thread");
            gcAllocated = StartRecorder(ProfilerCategory.Memory, "GC Allocated In Frame");
            try { timingEnabled = FrameTimingManager.IsFeatureEnabled(); }
            catch (Exception) { timingEnabled = false; }
            InputSystem.onEvent += OnInputEvent;
            inputSubscribed = true;
            memoryRequested = true;
            capturing = true;
            UnityEngine.Debug.Log("Sector metrics enabled: bounded software capture; no hardware latency or benchmark claim.");
        }

        static ProfilerRecorder StartRecorder(ProfilerCategory category, string name)
        {
            try { return ProfilerRecorder.StartNew(category, name, 1); }
            catch (Exception) { return default; }
        }

        // Caller-supplied SHA-256 of the reviewed source manifest, not a guessed binary fingerprint.
        public void SetSourceFingerprint(string sha256)
        {
            if (finished || sha256 == null || sha256.Length != 64)
                return;
            foreach (char c in sha256)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                    return;
            sourceFingerprint = sha256.ToLowerInvariant();
        }

        static bool Label(string value, int maximum)
        {
            if (string.IsNullOrEmpty(value) || value.Length > maximum)
                return false;
            foreach (char c in value)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.' || c == ':'))
                    return false;
            return true;
        }

        // Session.Generation can restart when a new Session instance is created (e.g. sign-in).
        // Call once per replacement Session, not on each reconnect of that same Session.
        public bool BeginSession()
        {
            if (!capturing || sessionEpoch == int.MaxValue)
                return false;
            sessionEpoch++;
            highestGeneration = -1;
            highestWorldEpoch = null;
            current = null;
            ClearInput();
            memoryRequested = true;
            return true;
        }

        public bool MarkTransition(int generation, string matchId, string sector, long worldEpoch = -1)
        {
            if (!capturing || generation < 0 || generation < highestGeneration || worldEpoch < -1 || !Label(matchId, 96)
                || !(sector == "hub" || sector == "quarry" || sector == "haven" || sector == "abyss" || sector == "drift"
                    || sector == "foundry" || sector == "reach" || sector == "rim" || sector == "gravlab"))
                return false;
            // Game.WorldEpoch identifies each accepted world admission, even when MID is reused.
            // Once known, do not downgrade to legacy identity within the same real Session.
            if (highestWorldEpoch.HasValue && (worldEpoch < 0 || worldEpoch <= highestWorldEpoch.Value))
                return false;
            if (worldEpoch < 0)
                foreach (var previous in transitions)
                    if (previous.session_epoch == sessionEpoch && previous.generation == generation && previous.match_id == matchId && !previous.world_epoch.HasValue)
                        return false;
            highestGeneration = generation;
            if (worldEpoch >= 0)
                highestWorldEpoch = worldEpoch;
            ClearInput();
            if (transitions.Count >= MaxTransitions)
            {
                droppedTransitions++;
                current = null; // Never attribute new frames to an old retained transition.
                return false;
            }
            current = new Transition
            {
                index = transitions.Count,
                session_epoch = sessionEpoch,
                generation = generation,
                world_epoch = worldEpoch >= 0 ? (long?)worldEpoch : null,
                match_id = matchId,
                sector = sector,
                transition_s = Elapsed()
            };
            transitions.Add(current);
            memoryRequested = true;
            return true;
        }

        bool Matches(int generation, string matchId, long worldEpoch)
        {
            return capturing && worldEpoch >= -1 && current != null && current.generation == generation && current.match_id == matchId
                && (worldEpoch >= 0 ? current.world_epoch == worldEpoch : !current.world_epoch.HasValue);
        }

        public bool MarkDownloadStarted(int generation, string matchId, long worldEpoch = -1)
        {
            if (!Matches(generation, matchId, worldEpoch) || current.download_started_s.HasValue || current.download_complete_s.HasValue || current.mesh_ready_s.HasValue)
                return false;
            current.download_started_s = Elapsed();
            current.transition_to_download_ms = (current.download_started_s.Value - current.transition_s) * 1000;
            return true;
        }

        public bool MarkDownloadComplete(int generation, string matchId, long receivedBytes = -1, long worldEpoch = -1)
        {
            if (!Matches(generation, matchId, worldEpoch) || current.download_complete_s.HasValue || current.mesh_ready_s.HasValue)
                return false;
            current.download_complete_s = Elapsed();
            current.transition_to_download_complete_ms = (current.download_complete_s.Value - current.transition_s) * 1000;
            current.download_bytes = receivedBytes >= 0 ? (long?)receivedBytes : null;
            // Missing begin stays unknown rather than inventing a download duration.
            if (current.download_started_s.HasValue)
                current.download_ms = (current.download_complete_s.Value - current.download_started_s.Value) * 1000;
            memoryRequested = true;
            return true;
        }

        public bool MarkLoadingPhase(int generation, string matchId, string phase, long worldEpoch = -1)
        {
            if (!Matches(generation, matchId, worldEpoch) || !Label(phase, 64))
                return false;
            if (phases.Count >= MaxPhases)
            {
                droppedPhases++;
                return false;
            }
            phases.Add(new Phase { transition_index = current.index, phase = phase, elapsed_s = Elapsed() });
            return true;
        }

        // Mesh/view completion ONLY. This is not the first displayed frame or first interactive time.
        public bool MarkReady(int generation, string matchId, long worldEpoch = -1)
        {
            if (!Matches(generation, matchId, worldEpoch) || current.mesh_ready_s.HasValue)
                return false;
            current.mesh_ready_s = Elapsed();
            current.transition_to_mesh_ready_ms = (current.mesh_ready_s.Value - current.transition_s) * 1000;
            if (current.download_complete_s.HasValue)
                current.download_complete_to_mesh_ready_ms = (current.mesh_ready_s.Value - current.download_complete_s.Value) * 1000;
            memoryRequested = true;
            return true;
        }

        double Elapsed() { return (Stopwatch.GetTimestamp() - origin) / (double)Stopwatch.Frequency; }

        void OnInputEvent(InputEventPtr inputEvent, InputDevice device)
        {
            if (!capturing || (!inputEvent.IsA<StateEvent>() && !inputEvent.IsA<DeltaStateEvent>()))
                return;
            // Managed dispatch time, NOT inputEvent.time (different clock) or physical switch time.
            long stamp = Stopwatch.GetTimestamp();
            if (inputCount == 0)
                firstInput = stamp;
            lastInput = stamp;
            if (inputCount < long.MaxValue)
                inputCount++;
            inputKind = device is Keyboard ? "keyboard" : device is Gamepad ? "gamepad" : device is Mouse ? "mouse" : "other";
        }

        void ClearInput() { firstInput = lastInput = inputCount = 0; inputKind = null; }

        static double? Positive(double value)
        {
            return value > 0 && !double.IsNaN(value) && !double.IsInfinity(value) ? (double?)value : null;
        }

        static double? RecorderMs(ProfilerRecorder recorder)
        {
            return recorder.Valid && recorder.Count > 0 ? Positive(recorder.LastValue / 1000000.0) : null;
        }

        void LateUpdate()
        {
            if (!capturing)
                return;
            long stamp = Stopwatch.GetTimestamp();
            double elapsed = (stamp - origin) / (double)Stopwatch.Frequency;
            if (frames.Count < MaxFrames)
            {
                var frame = new FrameSample
                {
                    elapsed_s = elapsed,
                    unity_frame = Time.frameCount,
                    session_epoch = sessionEpoch,
                    transition_index = current == null ? (int?)null : current.index,
                    frame_interval_ms = Positive(Time.unscaledDeltaTime * 1000.0),
                    main_thread_elapsed_ms = RecorderMs(mainThread),
                    render_thread_elapsed_ms = RecorderMs(renderThread),
                    gc_allocated_bytes = gcAllocated.Valid && gcAllocated.Count > 0 && gcAllocated.LastValue >= 0 ? (long?)gcAllocated.LastValue : null,
                    input_event_count = inputCount,
                    input_last_device_kind = inputKind,
                    input_first_dispatch_to_lateupdate_ms = inputCount == 0 ? (double?)null : (stamp - firstInput) * 1000.0 / Stopwatch.Frequency,
                    input_last_dispatch_to_lateupdate_ms = inputCount == 0 ? (double?)null : (stamp - lastInput) * 1000.0 / Stopwatch.Frequency
                };
                if (timingEnabled)
                {
                    try
                    {
                        // Unity FrameTiming results are delayed; timestamp labels prevent stale samples.
                        FrameTimingManager.CaptureFrameTimings();
                        if (FrameTimingManager.GetLatestTimings(1, timings) > 0
                            && timings[0].frameStartTimestamp != 0
                            && timings[0].frameStartTimestamp != lastFrameTimingStamp)
                        {
                            var timing = timings[0];
                            lastFrameTimingStamp = timing.frameStartTimestamp;
                            frame.timing_frame_start_timestamp = timing.frameStartTimestamp;
                            frame.cpu_frame_ms = Positive(timing.cpuFrameTime);
                            frame.gpu_frame_ms = Positive(timing.gpuFrameTime);
                            frame.present_wait_ms = Positive(timing.cpuMainThreadPresentWaitTime);
                        }
                    }
                    catch (Exception) { timingEnabled = false; }
                }
                frames.Add(frame);
            }
            else
                droppedFrames++;
            ClearInput();
            if (memoryRequested || elapsed >= nextMemory)
            {
                CaptureMemory(elapsed);
                memoryRequested = false;
                nextMemory = elapsed + MemoryPeriodSeconds;
            }
        }

        static long? Nonnegative(Func<long> read)
        {
            try { long value = read(); return value >= 0 ? (long?)value : null; }
            catch (Exception) { return null; }
        }

        void CaptureMemory(double elapsed)
        {
            if (memory.Count >= MaxMemorySamples)
            {
                droppedMemory++;
                return;
            }
            var sample = new MemorySample
            {
                elapsed_s = elapsed,
                session_epoch = sessionEpoch,
                transition_index = current == null ? (int?)null : current.index,
                managed_heap_bytes = Nonnegative(() => GC.GetTotalMemory(false)),
                gc_gen0_collections = Nonnegative(() => GC.CollectionCount(0)),
                gc_gen1_collections = Nonnegative(() => GC.CollectionCount(1)),
                gc_gen2_collections = Nonnegative(() => GC.CollectionCount(2)),
                unity_allocated_bytes = Nonnegative(Profiler.GetTotalAllocatedMemoryLong),
                unity_reserved_bytes = Nonnegative(Profiler.GetTotalReservedMemoryLong),
                unity_unused_reserved_bytes = Nonnegative(Profiler.GetTotalUnusedReservedMemoryLong),
                process_working_set_bytes = Nonnegative(() =>
                {
                    using (var process = Process.GetCurrentProcess())
                    {
                        long bytes = process.WorkingSet64;
                        return bytes > 0 ? bytes : -1;
                    }
                })
            };
            long queryStart = Stopwatch.GetTimestamp();
            try
            {
                // Intentionally infrequent; queries allocate temporary arrays and can stall a frame.
                sample.loaded_mesh_count = Resources.FindObjectsOfTypeAll<Mesh>().Length;
                sample.loaded_material_count = Resources.FindObjectsOfTypeAll<Material>().Length;
                sample.loaded_texture_count = Resources.FindObjectsOfTypeAll<Texture>().Length;
                sample.loaded_gameobject_count = Resources.FindObjectsOfTypeAll<GameObject>().Length;
            }
            catch (Exception) { /* Unsupported counts remain null; never fabricate zero. */ }
            sample.resource_query_ms = (Stopwatch.GetTimestamp() - queryStart) * 1000.0 / Stopwatch.Frequency;
            memory.Add(sample);
        }

        static string Bounded(string text)
        {
            return text == null ? null : text.Substring(0, Math.Min(text.Length, 256));
        }

        public string Finish()
        {
            if (finished)
                return outputPath;
            if (!capturing)
                return null;
            capturing = false;
            finished = true;
            double ended = Elapsed();
            CaptureMemory(ended);
            long pendingInput = inputCount;
            ClearInput();
            StopCapture();
            string temporary = null;
            try
            {
                var dir = Path.Combine(Application.persistentDataPath, "profiles");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "native-sectors-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N") + ".json");
                temporary = path + ".tmp";
                using (var file = new StreamWriter(temporary, false, new System.Text.UTF8Encoding(false)))
                using (var writer = new JsonTextWriter(file))
                {
                    var serializer = JsonSerializer.Create(new JsonSerializerSettings
                    {
                        Culture = CultureInfo.InvariantCulture,
                        Formatting = Formatting.None,
                        NullValueHandling = NullValueHandling.Include,
                        TypeNameHandling = TypeNameHandling.None
                    });
                    serializer.Serialize(writer, new
                    {
                        schema = "qub3-native-sector-metrics/1",
                        source_fingerprint_sha256 = sourceFingerprint,
                        source_fingerprint_origin = "caller-supplied-source-manifest-not-verified-binary",
                        started_utc = startedUtc,
                        duration_s = ended,
                        unity_version = Bounded(Application.unityVersion),
                        development_build = UnityEngine.Debug.isDebugBuild,
                        platform = Application.platform.ToString(),
                        os = Bounded(SystemInfo.operatingSystem),
                        cpu = Bounded(SystemInfo.processorType),
                        gpu = Bounded(SystemInfo.graphicsDeviceName),
                        graphics_api = SystemInfo.graphicsDeviceType.ToString(),
                        graphics_driver = Bounded(SystemInfo.graphicsDeviceVersion),
                        system_memory_mb = SystemInfo.systemMemorySize > 0 ? (int?)SystemInfo.systemMemorySize : null,
                        graphics_memory_mb = SystemInfo.graphicsMemorySize > 0 ? (int?)SystemInfo.graphicsMemorySize : null,
                        screen_width_at_finish = Screen.width,
                        screen_height_at_finish = Screen.height,
                        vsync_at_finish = QualitySettings.vSyncCount,
                        target_framerate_at_finish = Application.targetFrameRate,
                        caveats = new[]
                        {
                            "No benchmark acceptance or physical hardware claim. Software renderers must be identified from GPU metadata.",
                            "Frame interval is unscaledDeltaTime, not isolated useful CPU work. Main/render thread elapsed times include scheduling and waits.",
                            "FrameTimingManager is delayed; raw frame-start timestamps label available unique results, not the enclosing LateUpdate frame. Zero/nonfinite timing is null (unavailable or unresolvable).",
                            "Input StateEvent/DeltaStateEvent managed dispatch to LateUpdate only; first/last event per frame. Includes synthetic events and idle state events. Not physical input, simulation acceptance, present, or input-to-photon latency.",
                            "Transitions/download/mesh-ready are explicit caller hooks. Missing markers remain null; ready is not first present or interactive. No hooks means no measured transitions.",
                            "GC counters are process-lifetime totals; managed heap is GC.GetTotalMemory(false), not a precise live-object size. Unity memory is not OS process memory.",
                            "Resource counts include all loaded Mesh/Material/Texture/GameObject resources, not sector ownership or leak proof. Periodic queries allocate arrays and can stall frames; capture itself adds overhead.",
                            "Frames, phases, transitions and memory snapshots retain first N entries; dropped counts report truncation. Pending input at finish has no LateUpdate latency sample. Abrupt process termination cannot emit a report."
                        },
                        limits = new { frames = MaxFrames, transitions = MaxTransitions, phases = MaxPhases, memory_samples = MaxMemorySamples, memory_period_s = MemoryPeriodSeconds },
                        dropped = new { frames = droppedFrames, transitions = droppedTransitions, phases = droppedPhases, memory_samples = droppedMemory, input_events_without_lateupdate_at_finish = pendingInput },
                        transitions,
                        phases,
                        memory_samples = memory,
                        frames
                    });
                }
                File.Move(temporary, path);
                outputPath = path;
                UnityEngine.Debug.Log("Sector metrics written: " + path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException || ex is NotSupportedException || ex is JsonException)
            {
                UnityEngine.Debug.LogWarning("Sector metrics could not be written (" + ex.GetType().Name + "). No measurement file claimed.");
                if (temporary != null)
                {
                    try { if (File.Exists(temporary)) File.Delete(temporary); }
                    catch (Exception) { }
                }
            }
            finally
            {
                // Explicit Finish may occur long before quit; release our bounded capture buffers.
                frames = null;
                transitions = null;
                phases = null;
                memory = null;
                current = null;
            }
            return outputPath;
        }

        void StopCapture()
        {
            if (inputSubscribed)
            {
                InputSystem.onEvent -= OnInputEvent;
                inputSubscribed = false;
            }
            mainThread.Dispose();
            renderThread.Dispose();
            gcAllocated.Dispose();
            if (Active == this)
                Active = null;
        }

        void OnApplicationQuit() { Finish(); }
        void OnDisable() { if (capturing) Finish(); }
        void OnDestroy() { if (capturing) Finish(); }

        [Serializable]
        sealed class Transition
        {
            public int index, session_epoch, generation;
            public long? world_epoch;
            public string match_id, sector;
            public double transition_s;
            public double? download_started_s, transition_to_download_ms, download_complete_s, transition_to_download_complete_ms, download_ms, mesh_ready_s, transition_to_mesh_ready_ms, download_complete_to_mesh_ready_ms;
            public long? download_bytes;
        }

        [Serializable]
        struct Phase
        {
            public int transition_index;
            public string phase;
            public double elapsed_s;
        }

        [Serializable]
        struct FrameSample
        {
            public double elapsed_s;
            public int unity_frame, session_epoch;
            public int? transition_index;
            public ulong? timing_frame_start_timestamp;
            public double? frame_interval_ms, cpu_frame_ms, gpu_frame_ms, main_thread_elapsed_ms, render_thread_elapsed_ms, present_wait_ms;
            public long? gc_allocated_bytes;
            public long input_event_count;
            public string input_last_device_kind;
            public double? input_first_dispatch_to_lateupdate_ms, input_last_dispatch_to_lateupdate_ms;
        }

        [Serializable]
        sealed class MemorySample
        {
            public double elapsed_s, resource_query_ms;
            public int session_epoch;
            public int? transition_index;
            public long? managed_heap_bytes, gc_gen0_collections, gc_gen1_collections, gc_gen2_collections;
            public long? unity_allocated_bytes, unity_reserved_bytes, unity_unused_reserved_bytes, process_working_set_bytes;
            public int? loaded_mesh_count, loaded_material_count, loaded_texture_count, loaded_gameobject_count;
        }
    }
}
