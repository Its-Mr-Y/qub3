#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Passive player evidence only. This component does not drive a frame, sample a new clock
    // for interpolation, or change any actor, input, snapshot, prediction or render state.
    [DefaultExecutionOrder(900)] // NativeApp.Update draws first; NativeCombatSmoke.LateUpdate (1000) may finish.
    public sealed class NativeRemoteAcceptance : MonoBehaviour
    {
        const double TimeoutSeconds = 265;
        const double PositionToleranceMeters = .20;
        const double RotationToleranceDegrees = .20;
        static readonly BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo ShipsField = Field("ships"), ActorsField = Field("boundActors"),
            ClockField = Field("remoteFrameSeconds"), ReadyField = Field("remoteFrameReady"),
            TrackedField = Field("trackedGame"), GenerationField = Field("remoteFrameGeneration"),
            MidField = Field("remoteFrameMid"), EpochField = Field("remoteFrameEpoch"),
            SpawnField = Field("remoteFrameSpawn");

        static FieldInfo Field(string name) => typeof(WorldView).GetField(name, PrivateInstance)
            ?? throw new MissingFieldException(typeof(WorldView).FullName, name);

        NativeApp app;
        string output;
        double began, lastDrawSeconds = double.NaN;
        DateTime startedUtc;
        int lastFrame = -1, framesWithRemote, remoteComparisons, driftFrames, failureCount, writes;
        int latestHiddenChecks, latestDeadChecks, latestUnknownChecks;
        double maxPositionError, maxQuaternionError;
        bool ended, sawDrift, sawExtrapolation, sawInterpolation, sawEarlyClamp;
        readonly HashSet<int> remoteIds = new HashSet<int>();
        readonly JArray samples = new JArray(), failures = new JArray();

        void Awake()
        {
            app = GetComponent<NativeApp>();
            began = Time.realtimeSinceStartupAsDouble; // deadline only; NEVER used for Game.TryRemotePose.
            startedUtc = DateTime.UtcNow;
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "--native-remote-output");
            if (flag < 0 || flag + 1 >= args.Length || args[flag + 1].StartsWith("--", StringComparison.Ordinal))
            {
                Debug.LogError("Native remote acceptance needs --native-remote-output <receipt.json>");
                enabled = false;
                return;
            }
            output = args[flag + 1];
            if (string.IsNullOrWhiteSpace(output))
            {
                Debug.LogError("Native remote acceptance needs a nonempty receipt path");
                enabled = false;
                return;
            }
            Write(false, "started; no render observations yet");
        }

        void Fail(string reason, int id = -1)
        {
            failureCount++;
            if (failures.Count < 64)
                failures.Add(new JObject { ["frame"] = Time.frameCount, ["id"] = id, ["reason"] = reason });
        }

        // Transform.rotation normalizes assigned wire quaternions. Quaternion.Angle
        // assumes unit inputs, so compare normalized directions, not raw wire magnitude.
        // Keep the strict angular tolerance: a genuinely wrong rotation must still fail.
        public static float RotationErrorDegrees(Quaternion rendered, Q4 expected)
        {
            Quaternion desired = WorldView.Rotation(expected);
            return Quaternion.Angle(rendered, desired.normalized);
        }

        static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        static string Branch(RemoteShip actor, double renderedServerMs)
        {
            // Diagnostic branch classification only; never used to generate the expected pose.
            // The sampler uses the newest contiguous known suffix in arrival order.
            int first = -1, last = -1;
            for (int i = 0; i < actor.Samples.Count; i++)
            {
                var s = actor.Samples[i];
                if (s.ServerMilliseconds.HasValue && s.Velocity.HasValue)
                {
                    if (first < 0) first = i;
                    last = i;
                }
                else first = last = -1;
            }
            if (last < 0) return "unknown";
            if (renderedServerMs >= actor.Samples[last].ServerMilliseconds.Value) return "extrapolation";
            if (renderedServerMs < actor.Samples[first].ServerMilliseconds.Value) return "early-clamp";
            return "interpolation";
        }

        void LateUpdate()
        {
            if (ended || app == null || app.View == null) return;
            try
            {
                var view = app.View;
                var game = app.CurrentGame;
                if (game != null && game.Sector == "drift" && game.Playing) sawDrift = true;
                // Draw can be skipped on loading/host failure. Never compare an old frame.
                if (game != null && (bool)ReadyField.GetValue(view)
                    && ReferenceEquals(TrackedField.GetValue(view), game)
                    && (int)GenerationField.GetValue(view) == game.Generation
                    && (int)MidField.GetValue(view) == game.MatchMid
                    && (long)EpochField.GetValue(view) == game.WorldEpoch
                    && (int)SpawnField.GetValue(view) == game.Predictor.Spawn)
                {
                    double stamp = (double)ClockField.GetValue(view);
                    if (lastFrame != Time.frameCount && stamp != lastDrawSeconds)
                    {
                        lastFrame = Time.frameCount;
                        lastDrawSeconds = stamp;
                        Observe(game, view, stamp);
                    }
                }
                // The combat smoke owns both reconnect and exit. Read its already-written receipt,
                // then seal ours BEFORE its delayed Quit. Never call Quit or affect smoke status.
                string dir = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
                string combat = string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, "native-combat-smoke.json");
                if (GetComponent<NativeCombatSmoke>() != null && combat != null && File.Exists(combat)
                    && File.GetLastWriteTimeUtc(combat) >= startedUtc)
                {
                    bool combatPassed = (bool?)JObject.Parse(File.ReadAllText(combat))["passed"] == true;
                    End(combatPassed ? "combat smoke receipt written" : "combat smoke failed", combatPassed);
                }
                else if (Time.realtimeSinceStartupAsDouble - began >= TimeoutSeconds)
                    End("observer deadline without combat completion", false);
                else if (driftFrames > 0 && ++writes % 30 == 0)
                    Write(false, "pending combat completion");
            }
            catch (Exception e)
            {
                Fail("observer: " + e.GetType().Name + ": " + e.Message);
                End("observer exception", false);
            }
        }

        void Observe(Game game, WorldView view, double stamp)
        {
            var rendered = (Dictionary<int, Transform>)ShipsField.GetValue(view);
            var bound = (Dictionary<int, RemoteShip>)ActorsField.GetValue(view);
            // Also check retained IDs absent from the current world. Destroy is deferred, not visibility.
            foreach (var entry in rendered)
            {
                if (entry.Key == game.You) continue;
                if (!game.Ships.TryGetValue(entry.Key, out var current) ||
                    !bound.TryGetValue(entry.Key, out var actor) || !ReferenceEquals(current, actor))
                {
                    if (entry.Value && entry.Value.gameObject.activeSelf)
                        Fail("detached/unknown actor still active", entry.Key);
                }
            }
            bool remoteThisFrame = false;
            foreach (var entry in game.Ships)
            {
                int id = entry.Key;
                if (id == game.You) continue;
                var actor = entry.Value;
                bool eligible = game.TryRemotePose(id, stamp, out var expected);
                bool hasMesh = rendered.TryGetValue(id, out var t) && t;
                bool active = hasMesh && t.gameObject.activeSelf;
                bool correctlyBound = bound.TryGetValue(id, out var attached) && ReferenceEquals(attached, actor);
                // Fail closed on the LATEST flags, not delayed sample.Alive.
                if (actor.Hidden || !actor.SnapshotFlags.HasValue || (actor.SnapshotFlags.Value & 1) == 0)
                {
                    if (game.Sector == "drift")
                    {
                        if (actor.Hidden) latestHiddenChecks++;
                        if (!actor.SnapshotFlags.HasValue) latestUnknownChecks++;
                        else if ((actor.SnapshotFlags.Value & 1) == 0) latestDeadChecks++;
                    }
                    if (active) Fail("latest hidden/dead/unknown remains active", id);
                }
                if (!eligible)
                {
                    if (active) Fail("ineligible remote remains active", id);
                    continue;
                }
                if (!hasMesh || !active || !correctlyBound)
                {
                    Fail("eligible remote missing, inactive or bound to previous actor", id);
                    continue;
                }
                Vector3 wanted = view.Relative(expected.P); // actual floating-origin conversion, including -Z
                                float positionError = Vector3.Distance(t.position, wanted);
                float angleError = RotationErrorDegrees(t.rotation, expected.Q);
                if (!Finite(positionError) || !Finite(angleError))
                    Fail("nonfinite rendered transform", id);
                else
                {
                    maxPositionError = Math.Max(maxPositionError, positionError);
                    maxQuaternionError = Math.Max(maxQuaternionError, angleError);
                    if (positionError > PositionToleranceMeters || angleError > RotationToleranceDegrees)
                        Fail("rendered pose differs from TryRemotePose", id);
                }
                remoteComparisons++;
                if (game.Sector != "drift") continue;
                remoteIds.Add(id);
                remoteThisFrame = true;
                string branch = expected.ServerMilliseconds.HasValue
                    ? Branch(actor, expected.ServerMilliseconds.Value) : "unknown";
                sawInterpolation |= branch == "interpolation";
                sawExtrapolation |= branch == "extrapolation";
                sawEarlyClamp |= branch == "early-clamp";
                if (samples.Count < 160)
                    samples.Add(new JObject
                    {
                        ["frame"] = Time.frameCount, ["generation"] = game.Generation,
                        ["mid"] = game.MatchMid, ["epoch"] = game.WorldEpoch,
                        ["id"] = id, ["npc"] = actor.Npc, ["branch"] = branch,
                        ["drawLocalSeconds"] = stamp,
                        ["observedServerMilliseconds"] = expected.ServerMilliseconds,
                        ["observedVelocity"] = expected.Velocity.HasValue
                            ? new JArray(expected.Velocity.Value.Array()) : null,
                        ["latestWireServerMilliseconds"] = actor.Samples.Count > 0
                            ? actor.Samples[actor.Samples.Count - 1].ServerMilliseconds : null,
                        ["latestWireReceived"] = actor.Samples.Count > 0
                            ? actor.Samples[actor.Samples.Count - 1].Received : 0,
                        ["latestWireVelocity"] = actor.Samples.Count > 0
                            && actor.Samples[actor.Samples.Count - 1].Velocity.HasValue
                            ? new JArray(actor.Samples[actor.Samples.Count - 1].Velocity.Value.Array()) : null,
                        ["positionErrorMeters"] = positionError, ["quaternionErrorDegrees"] = angleError,
                    });
            }
            if (game.Sector == "drift") driftFrames++;
            if (remoteThisFrame) framesWithRemote++;
        }

        void End(string reason, bool combatPassed)
        {
            if (ended) return;
            ended = true;
            if (!sawDrift) Fail("no actual Drift presentation");
            if (remoteIds.Count == 0) Fail("no eligible received remote actor rendered");
            if (framesWithRemote < 10) Fail("fewer than ten distinct frames with rendered remote actor");
            bool passed = combatPassed && failureCount == 0;
            Write(passed, reason);
            Debug.Log("QUB3 native remote rendering " + (passed ? "PASS" : "FAIL") + ": " + reason);
        }

        void Write(bool passed, string reason)
        {
            if (string.IsNullOrEmpty(output)) return;
            try
            {
                string parent = Path.GetDirectoryName(Path.GetFullPath(output));
                Directory.CreateDirectory(parent);
                var ids = new List<int>(remoteIds); ids.Sort();
                File.WriteAllText(output, new JObject
                {
                    ["passed"] = passed, ["finished"] = ended, ["reason"] = reason,
                    ["framesWithRemote"] = framesWithRemote, ["remoteComparisons"] = remoteComparisons,
                    ["driftFrames"] = driftFrames, ["remoteIds"] = new JArray(ids),
                    ["maxPositionErrorMeters"] = maxPositionError,
                    ["maxQuaternionErrorDegrees"] = maxQuaternionError,
                    ["observedInterpolation"] = sawInterpolation,
                    ["observedExtrapolation"] = sawExtrapolation,
                    ["observedEarlyClamp"] = sawEarlyClamp,
                    ["latestHiddenChecks"] = latestHiddenChecks,
                    ["latestDeadChecks"] = latestDeadChecks,
                    ["latestUnknownChecks"] = latestUnknownChecks,
                    ["failureCount"] = failureCount, ["failures"] = failures,
                    ["samples"] = samples, ["unity"] = Application.unityVersion,
                }.ToString());
            }
            catch (Exception e) { Debug.LogError("remote acceptance receipt write: " + e.Message); }
        }

        void OnApplicationQuit()
        {
            if (!ended) { End("player exited before combat completion", false); return; }
            // Smoke can append late Unity errors during its .75s screenshot/quit window.
            // Do not preserve an earlier PASS if its final own receipt now says FAIL.
            try
            {
                string dir = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
                string path = string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, "native-combat-smoke.json");
                if (path != null && File.Exists(path)
                    && (bool?)JObject.Parse(File.ReadAllText(path))["passed"] != true)
                {
                    Fail("combat smoke final receipt failed");
                    Write(false, "combat smoke final receipt failed");
                }
            }
            catch (Exception e) { Fail("combat receipt recheck: " + e.Message); Write(false, "combat receipt recheck failed"); }
        }
        void OnDestroy() { if (!ended) End("observer destroyed before combat completion", false); }
    }
}
#endif
