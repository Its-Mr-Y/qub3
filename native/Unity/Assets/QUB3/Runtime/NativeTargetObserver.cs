#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.ProposedTargetAdapter;
using Qub3.TargetProposal;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Passive development diagnostic, NOT an acceptance meter or server target/hit oracle.
    // The existing player/smoke owns sign-in, input, networking, recovery and process exit.
    [DefaultExecutionOrder(900)]
    public sealed class NativeTargetObserver : MonoBehaviour
    {
        const int MaxEvents = 64, MaxScreenshots = 2;
        NativeApp app;
        string directory, receipt, pendingScreenshot, runId;
        int screenshotRequests, lastScreenshotFrame = -1, lastObservedFrame = -1;
        int screenshotGeneration = int.MinValue, screenshotMid = int.MinValue,
            screenshotSpawn = int.MinValue, screenshotSelected = int.MinValue;
        long screenshotWorldEpoch = long.MinValue;
        int priorGeneration = int.MinValue, priorMid = int.MinValue, priorSpawn = int.MinValue,
            priorSelected = int.MinValue, priorLocked = int.MinValue;
        long priorWorldEpoch = long.MinValue;
        double lastScreenshotSeconds = double.NegativeInfinity;
        bool sawAnySelection, ended;
        readonly JArray events = new JArray(), artifacts = new JArray();

        void Awake()
        {
            app = GetComponent<NativeApp>();
            directory = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(directory))
            {
                Debug.LogWarning("--native-target-check needs QUB3_NATIVE_CAPTURE_DIR; observer disabled");
                enabled = false;
                return;
            }
            try
            {
                directory = Path.GetFullPath(directory);
                Directory.CreateDirectory(directory);
                runId = Guid.NewGuid().ToString("N").Substring(0, 8); // no prior-run screenshot attribution
                receipt = Path.Combine(directory, "native-target-check.json");
                Add("observer-start", null, 0, 0, 0, null);
                Write();
            }
            catch (Exception error)
            {
                Debug.LogWarning("Passive target receipt disabled: " + error.GetType().Name);
                enabled = false;
            }
        }

        void LateUpdate()
        {
            try { Observe(); }
            catch (Exception error)
            {
                Debug.LogWarning("Passive target observer stopped: " + error.GetType().Name);
                enabled = false; // Never make the owner's smoke fail from observer I/O.
            }
        }

        void Observe()
        {
            if (ended || Time.frameCount == lastObservedFrame) return;
            lastObservedFrame = Time.frameCount;
            var game = app?.CurrentGame;
            // No old-frame lock/id can survive an overlay, reconnect, or unknown frame.
            AdvisoryResult frame = app?.TargetFrame;
            int selected = frame != null && frame.FrameKnown ? frame.SelectedId : 0;
            int locked = frame != null && frame.FrameKnown ? frame.LockedId : 0;
            bool scopeChanged = game != null && (game.Generation != priorGeneration
                || game.WorldEpoch != priorWorldEpoch || game.MatchMid != priorMid
                || game.Predictor.Spawn != priorSpawn);
            bool changed = scopeChanged || selected != priorSelected || locked != priorLocked;
            if (game != null && changed)
            {
                priorGeneration = game.Generation; priorWorldEpoch = game.WorldEpoch;
                priorMid = game.MatchMid; priorSpawn = game.Predictor.Spawn;
            }
            if (changed)
            {
                RemoteShip ship = null;
                if (selected > 0 && game != null && game.Ships.TryGetValue(selected, out var admitted))
                    ship = admitted;
                Add(scopeChanged ? "scope-or-selection" : "selection-or-local-lock", game,
                    selected, locked, frame?.LockToId ?? 0, ship);
                priorSelected = selected; priorLocked = locked;
                if (selected > 0) sawAnySelection = true;
                Write();
            }
            // Exactly one screenshot request for a newly observed selection, at most two per
            // observer lifetime with >=20 seconds spacing; File.Exists later is the artifact proof.
            bool newCaptureScope = game != null && (game.Generation != screenshotGeneration
                || game.WorldEpoch != screenshotWorldEpoch || game.MatchMid != screenshotMid
                || game.Predictor.Spawn != screenshotSpawn || selected != screenshotSelected);
            if (newCaptureScope && selected > 0 && frame != null && frame.AcceptedSteps > 0
                && screenshotRequests < MaxScreenshots && pendingScreenshot == null
                && Time.realtimeSinceStartupAsDouble - lastScreenshotSeconds >= 20
                && lastScreenshotFrame != Time.frameCount)
            {
                string name = "native-target-check-" + runId + "-" + priorGeneration + "-" + priorWorldEpoch
                    + "-" + priorMid + "-" + priorSpawn + "-" + selected + "-"
                    + (screenshotRequests + 1) + ".png";
                pendingScreenshot = Path.Combine(directory, name);
                lastScreenshotFrame = Time.frameCount;
                screenshotGeneration = game.Generation; screenshotWorldEpoch = game.WorldEpoch;
                screenshotMid = game.MatchMid; screenshotSpawn = game.Predictor.Spawn;
                screenshotSelected = selected;
                lastScreenshotSeconds = Time.realtimeSinceStartupAsDouble;
                screenshotRequests++;
                Add("screenshot-requested", game, selected, locked, frame.LockToId, null,
                    name, false);
                try { ScreenCapture.CaptureScreenshot(pendingScreenshot); }
                catch (Exception error)
                {
                    // An observer cannot fail the owner's player/smoke on a capture service error.
                    Debug.LogWarning("Passive target screenshot refused: " + error.GetType().Name);
                    Add("screenshot-refused", game, selected, locked, frame.LockToId, null,
                        name, false);
                    pendingScreenshot = null;
                }
                Write();
            }
            if (pendingScreenshot != null && File.Exists(pendingScreenshot))
            {
                long bytes = new FileInfo(pendingScreenshot).Length;
                if (bytes > 0)
                {
                    ExistingArtifact(Path.GetFileName(pendingScreenshot), bytes);
                    Add("screenshot-existing", game, selected, locked, frame?.LockToId ?? 0,
                        null, Path.GetFileName(pendingScreenshot), true, bytes);
                    pendingScreenshot = null;
                    Write();
                }
            }
        }

        void Add(string kind, Game game, int selected, int locked, int lockTo, RemoteShip ship,
            string screenshot = null, bool artifactExists = false, long bytes = 0)
        {
            if (events.Count >= MaxEvents) return; // Receipt is intentionally bounded.
            var row = new JObject
            {
                ["event"] = kind,
                ["frame"] = Time.frameCount,
                ["generation"] = game?.Generation,
                ["worldEpoch"] = game?.WorldEpoch,
                ["mid"] = game?.MatchMid,
                ["localSpawn"] = game?.Predictor.Spawn,
                ["selectedBrowserLocalId"] = selected,
                ["lockedBrowserLocalId"] = locked,
                ["lockToBrowserLocalId"] = lockTo,
                ["remoteSpawn"] = ship?.ScopeSpawn,
                ["flagsTyped"] = ship?.SnapshotFlags.HasValue ?? false,
                ["limitsAdmitted"] = ship?.HudLimitsKnown ?? false,
                ["hpTyped"] = ship?.HudHp.HasValue ?? false,
                ["shieldTyped"] = ship?.HudShield.HasValue ?? false
            };
            if (screenshot != null)
            {
                row["screenshot"] = screenshot;
                row["artifactExists"] = artifactExists;
                if (artifactExists) row["bytes"] = bytes;
            }
            events.Add(row);
        }

        void ExistingArtifact(string file, long bytes)
        {
            if (artifacts.Count < MaxScreenshots)
                artifacts.Add(new JObject { ["file"] = file, ["bytes"] = bytes });
        }

        void Write()
        {
            if (receipt == null) return;
            var result = new JObject
            {
                ["kind"] = "passive-client-target-diagnostic",
                ["serverTargetAccepted"] = JValue.CreateNull(),
                ["serverHitAccepted"] = JValue.CreateNull(),
                ["complete"] = ended,
                ["sawLocalSelection"] = sawAnySelection,
                ["runId"] = runId,
                ["screenshotRequests"] = screenshotRequests,
                ["existingArtifacts"] = artifacts,
                ["pendingScreenshot"] = pendingScreenshot == null ? JValue.CreateNull()
                    : new JValue(Path.GetFileName(pendingScreenshot)),
                ["events"] = events
            };
            File.WriteAllText(receipt, result.ToString(Formatting.Indented));
        }

        void OnDestroy()
        {
            ended = true;
            if (pendingScreenshot != null && File.Exists(pendingScreenshot)
                && new FileInfo(pendingScreenshot).Length > 0)
            {
                ExistingArtifact(Path.GetFileName(pendingScreenshot), new FileInfo(pendingScreenshot).Length);
                Add("screenshot-existing-at-stop", app?.CurrentGame, priorSelected, priorLocked,
                    0, null, Path.GetFileName(pendingScreenshot), true,
                    new FileInfo(pendingScreenshot).Length);
                pendingScreenshot = null;
            }
            try { Write(); } // Does not quit, fail or change a smoke result.
            catch (Exception error) { Debug.LogWarning("Passive target receipt stop: " + error.GetType().Name); }
        }
    }
}
#endif
