using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace Qub3.UnityClient
{
    // Development capture only. Software sample-to-end-of-frame is NOT hardware input-to-photon latency.
    public sealed class NativeMetrics : MonoBehaviour
    {
        StreamWriter writer;
        ProfilerRecorder mainThread,
            renderThread;
        readonly FrameTiming[] timings = new FrameTiming[1];
        long inputStamp,
            received,
            sent;
        double correction;

        void Awake()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--profile-native") < 0)
                return;
            mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            renderThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 1);
            var dir = Path.Combine(Application.persistentDataPath, "profiles");
            Directory.CreateDirectory(dir);
            writer = new StreamWriter(
                Path.Combine(dir, "native-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".csv")
            );
            writer.WriteLine(
                "# Unity "
                    + Application.unityVersion
                    + "; "
                    + SystemInfo.operatingSystem
                    + "; CPU="
                    + SystemInfo.processorType
                    + "; GPU="
                    + SystemInfo.graphicsDeviceName
            );
            writer.WriteLine(
                "elapsed_s,frame_ms,cpu_frame_ms,gpu_frame_ms,unity_allocated_bytes,process_working_set_bytes,received_bytes,sent_bytes,correction_m,sample_to_lateupdate_ms,main_thread_ms,render_thread_ms"
            );
            UnityEngine.Debug.Log(
                "Native metrics: " + dir + ". No console or hardware latency claim."
            );
        }

        public void MarkLogin()
        {
            if (writer != null)
                writer.WriteLine(
                    "# login_completed_s="
                        + Time.realtimeSinceStartupAsDouble.ToString(CultureInfo.InvariantCulture)
                );
        }

        public void MarkWorld()
        {
            if (writer != null)
                writer.WriteLine(
                    "# world_ready_s="
                        + Time.realtimeSinceStartupAsDouble.ToString(CultureInfo.InvariantCulture)
                );
        }

        public void InputSample(long stamp)
        {
            inputStamp = stamp;
        }

        public void SetNetwork(long r, long s, double c)
        {
            received = r;
            sent = s;
            correction = c;
        }

        void LateUpdate()
        {
            if (writer == null)
                return;
            FrameTimingManager.CaptureFrameTimings();
            uint n = FrameTimingManager.GetLatestTimings(1, timings);
            double cpu = n > 0 ? timings[0].cpuFrameTime : 0,
                gpu = n > 0 ? timings[0].gpuFrameTime : 0;
            double latency =
                inputStamp == 0
                    ? double.NaN
                    : (Stopwatch.GetTimestamp() - inputStamp) * 1000.0 / Stopwatch.Frequency;
            inputStamp = 0;
            long working = 0;
            try
            {
                using (var p = Process.GetCurrentProcess())
                    working = p.WorkingSet64;
            }
            catch (Exception) { }
            ;
            writer.WriteLine(
                string.Join(
                    ",",
                    Time.realtimeSinceStartupAsDouble.ToString("F6", CultureInfo.InvariantCulture),
                    (Time.unscaledDeltaTime * 1000).ToString("F4", CultureInfo.InvariantCulture),
                    cpu > 0 ? cpu.ToString("F4", CultureInfo.InvariantCulture) : "NA",
                    gpu > 0 ? gpu.ToString("F4", CultureInfo.InvariantCulture) : "NA",
                    Profiler.GetTotalAllocatedMemoryLong(),
                    working,
                    received,
                    sent,
                    correction.ToString("F6", CultureInfo.InvariantCulture),
                    double.IsNaN(latency)
                        ? "NA"
                        : latency.ToString("F4", CultureInfo.InvariantCulture),
                    mainThread.Valid && mainThread.LastValue > 0
                        ? (mainThread.LastValue / 1000000.0).ToString(
                            "F4",
                            CultureInfo.InvariantCulture
                        )
                        : "NA",
                    renderThread.Valid && renderThread.LastValue > 0
                        ? (renderThread.LastValue / 1000000.0).ToString(
                            "F4",
                            CultureInfo.InvariantCulture
                        )
                        : "NA"
                )
            );
            if (Time.frameCount % 120 == 0)
                writer.Flush();
        }

        void OnDestroy()
        {
            writer?.Dispose();
            mainThread.Dispose();
            renderThread.Dispose();
        }
    }
}
