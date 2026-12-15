#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Passive, receipt-only; never owns InputSystem, transport, Game, voice, gain or quitting.
    // The existing NativeCombatSmoke remains the SOLE driver and process-exit owner.
    [DefaultExecutionOrder(900)] // observe before NativeCombatSmoke.LateUpdate at 1000
    public sealed class NativeCombatAudioAcceptance : MonoBehaviour
    {
        NativeApp app;
        CombatVoicePcmTap[] taps;
        int mid,
            generation,
            observedBeam,
            observedBolt;
        double began,
            lastOwn;
        bool inDrift,
            finished;
        string directory,
            reason = "did not receive both own callback recordings";
        long receiptArmsBeam,
            receiptArmsBolt;
        CombatVoiceDispatchDiagnostics? driftDispatchBaseline;

        void Awake()
        {
            app = GetComponent<NativeApp>();
            directory = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
            began = Time.realtimeSinceStartupAsDouble;
        }

        void LateUpdate()
        {
            try
            {
                Observe();
            }
            catch (Exception)
            {
                // Even a diagnostic bug must not become NativeCombatSmoke's Unity-error failure.
                reason = "audio observer exception (not combat failure)";
                try
                {
                    Finish(false);
                }
                catch (Exception)
                {
                    finished = true;
                }
            }
        }

        void Observe()
        {
            if (finished)
                return;
            // Do not throw or log errors: this observer must not affect the combat smoke return code.
            if (app == null || !app.SmokeMode || GetComponent<NativeCombatSmoke>() == null)
            {
                reason = "not paired with ordinary combat smoke";
                return;
            }
            Game game = app.CurrentGame;
            if (game == null)
                return;
            if (taps == null || taps.Length != 16)
                taps = GetComponentsInChildren<CombatVoicePcmTap>(true);
            if (game.Sector != "drift" || !game.Playing || !game.Session.Connected)
            {
                if (inDrift)
                {
                    reason = "lost Drift scope before PCM acceptance";
                    Finish(false);
                }
                return;
            }
            if (!inDrift)
            {
                inDrift = true;
                generation = game.Session.Generation;
                mid = game.MatchMid;
                if (app.CombatAudio != null)
                    driftDispatchBaseline = app.CombatAudio.ReadDiagnostics();
                if (game.Combat.OwnBeamEvents != 0 || game.Combat.OwnBoltEvents != 0)
                {
                    reason = "observer missed initial own received events";
                    Finish(false);
                }
                return;
            }
            if (generation != game.Session.Generation || mid != game.MatchMid)
            {
                reason = "match or session replaced before PCM acceptance";
                Finish(false);
                return;
            }
            if (
                game.Combat.OwnBeamEvents > observedBeam
                || game.Combat.OwnBoltEvents > observedBolt
            )
                lastOwn = Time.realtimeSinceStartupAsDouble;
            observedBeam = game.Combat.OwnBeamEvents;
            observedBolt = game.Combat.OwnBoltEvents;
            if (taps == null || taps.Length != 16)
            {
                reason = "missing isolated combat AudioSource taps";
                return;
            }
            // No source.isPlaying or DSP-spec shortcut. Require EACH received own sound
            // to start on a pristine combat-only source and yield nonzero actual callbacks.
            var laser = Sum(true, out int cleanLaser);
            var kinetic = Sum(false, out int cleanKinetic);
            receiptArmsBeam = laser.Starts;
            receiptArmsBolt = kinetic.Starts;
            if (
                observedBeam > 0
                && observedBolt > 0
                && cleanLaser > 0
                && cleanKinetic > 0
                && laser.Starts > 0
                && kinetic.Starts > 0
                && Valid(laser)
                && Valid(kinetic)
            )
            {
                reason =
                    "own received laser and kinetic yielded isolated Unity source callback PCM";
                Finish(true);
            }
            else if (
                observedBeam > 0
                && observedBolt > 0
                && Time.realtimeSinceStartupAsDouble - lastOwn >= .35
            )
            {
                reason = "received both own shots but isolated callback PCM missing";
                Finish(false);
            }
            else if (Time.realtimeSinceStartupAsDouble - began > 250)
            {
                reason = "audio observation timeout (before combat smoke overall timeout)";
                Finish(false);
            }
        }

        static bool Valid(CombatPcmReading r) =>
            r.Blocks >= 1
            && r.Samples >= 64
            && r.Live >= 16
            && r.Invalid == 0
            && r.MeanAbsolute > .0000001;

        CombatPcmReading Sum(bool beam, out int pristineSources)
        {
            CombatPcmReading total = default;
            pristineSources = 0;
            if (taps == null)
                return total;
            foreach (var tap in taps)
            {
                if (tap == null || tap.TotalArms != 1)
                    continue;
                var row = beam ? tap.ReadLaser() : tap.ReadKinetic();
                if (row.Arms != 1 || row.Starts != 1)
                    continue;
                pristineSources++;
                total += row;
            }
            return total;
        }

        void Finish(bool candidate)
        {
            if (finished)
                return;
            finished = true;
            var laser = Sum(true, out int pristineLaser);
            var kinetic = Sum(false, out int pristineKinetic);
            bool passed =
                candidate
                && observedBeam > 0
                && observedBolt > 0
                && pristineLaser > 0
                && pristineKinetic > 0
                && Valid(laser)
                && Valid(kinetic);
            if (string.IsNullOrEmpty(directory))
                return; // external runner sees missing receipt as FAIL
            try
            {
                // Caller supplies a FRESH capture directory; never overwrite stale evidence.
                Directory.CreateDirectory(directory);
                var report = new JObject
                {
                    ["passed"] = passed,
                    ["reason"] = reason,
                    ["source"] =
                        "combat-only AudioSource child OnAudioFilterRead, gain stage unspecified",
                    ["ownReceivedBeam"] = observedBeam,
                    ["ownReceivedBolt"] = observedBolt,
                    ["ownStartedBeam"] = receiptArmsBeam,
                    ["ownStartedBolt"] = receiptArmsBolt,
                    ["pristineLaserSources"] = pristineLaser,
                    ["pristineKineticSources"] = pristineKinetic,
                    ["laser"] = Row(laser),
                    ["kinetic"] = Row(kinetic),
                    // Diagnostic ONLY: reused tags are intentionally excluded above.
                    // These rows never contribute to passed, Valid or pristine counts.
                    ["dispatch"] = DispatchDiagnostics(),
                    ["reusedSourceDiagnostics"] = ReusedDiagnostics(),
                    ["unity"] = Application.unityVersion,
                    ["outputSampleRate"] = AudioSettings.outputSampleRate,
                    ["sourceVolumeOrBusGainMeasured"] = false,
                    ["audioListenerMixerSpeakerMeasured"] = false,
                    ["browserBitIdentical"] = false,
                };
                using (
                    var stream = new FileStream(
                        Path.Combine(directory, "native-combat-audio-acceptance.json"),
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None
                    )
                )
                using (var writer = new StreamWriter(stream))
                    writer.Write(report.ToString());
            }
            catch (Exception)
            {
                // No logs/error or exit changes: runner must fail if receipt is absent.
            }
        }

        JObject DispatchDiagnostics()
        {
            var voice = app == null ? null : app.CombatAudio;
            if (voice == null) return new JObject { ["available"] = false };
            var d = voice.ReadDiagnostics();
            var b = driftDispatchBaseline ?? d;
            return new JObject
            {
                ["available"] = true,
                ["driftBaselineCaptured"] = driftDispatchBaseline.HasValue,
                ["ownLaserAttempts"] = d.OwnAttempts[0] - b.OwnAttempts[0],
                ["ownLaserStarts"] = d.OwnStarts[0] - b.OwnStarts[0],
                ["ownKineticAttempts"] = d.OwnAttempts[1] - b.OwnAttempts[1],
                ["ownKineticStarts"] = d.OwnStarts[1] - b.OwnStarts[1],
                ["ownRocketAttempts"] = d.OwnAttempts[2] - b.OwnAttempts[2],
                ["ownRocketStarts"] = d.OwnStarts[2] - b.OwnStarts[2],
                ["ownMagAttempts"] = d.OwnAttempts[3] - b.OwnAttempts[3],
                ["ownMagStarts"] = d.OwnStarts[3] - b.OwnStarts[3],
                ["ownLaserNotReady"] = d.OwnNotReady[0] - b.OwnNotReady[0],
                ["ownKineticNotReady"] = d.OwnNotReady[1] - b.OwnNotReady[1],
                ["ownLaserBusMuted"] = d.OwnMuted[0] - b.OwnMuted[0],
                ["ownKineticBusMuted"] = d.OwnMuted[1] - b.OwnMuted[1],
                ["ownLaserDebounced"] = d.OwnDebounced[0] - b.OwnDebounced[0],
                ["ownKineticDebounced"] = d.OwnDebounced[1] - b.OwnDebounced[1],
                ["ownLaserDistant"] = d.OwnDistant[0] - b.OwnDistant[0],
                ["ownKineticDistant"] = d.OwnDistant[1] - b.OwnDistant[1],
                ["notReady"] = d.NotReady - b.NotReady,
                ["busMuted"] = d.Muted - b.Muted,
                ["debounced"] = d.Debounced - b.Debounced,
                ["distant"] = d.Distant - b.Distant,
                ["invalidKind"] = d.Invalid - b.Invalid,
                ["voiceResets"] = d.Resets - b.Resets,
                ["clipRebuilds"] = d.Rebuilds - b.Rebuilds,
                ["ready"] = d.Ready,
                ["rebuildPending"] = d.RebuildPending,
                ["scope"] = "deltas since first observed Drift frame; rejects include remote events; zero attempts does not identify which upstream gate returned",
            };
        }

        JObject ReusedDiagnostics()
        {
            int reused = 0, neverArmed = 0;
            CombatPcmReading laser = default, kinetic = default;
            if (taps != null)
                foreach (var tap in taps)
                {
                    if (tap == null) continue;
                    if (tap.TotalArms == 0) { neverArmed++; continue; }
                    if (tap.TotalArms == 1) continue;
                    reused++;
                    laser += tap.ReadLaser();
                    kinetic += tap.ReadKinetic();
                }
            return new JObject
            {
                ["reusedSources"] = reused,
                ["neverArmedSources"] = neverArmed,
                ["laser"] = Row(laser),
                ["kinetic"] = Row(kinetic),
                ["note"] = "cumulative reused-tag readings are ambiguous, never acceptance PCM",
            };
        }

        static JObject Row(CombatPcmReading r) =>
            new JObject
            {
                ["starts"] = r.Starts,
                ["callbackBlocks"] = r.Blocks,
                ["frames"] = r.Samples,
                ["nonzeroFrames"] = r.Live,
                ["nonfiniteFrames"] = r.Invalid,
                ["meanAbsFilterInput"] = r.MeanAbsolute,
            };
    }
}
#endif
