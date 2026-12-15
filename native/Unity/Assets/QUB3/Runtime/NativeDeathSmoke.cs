#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Disposable loopback acceptance only. Drive supplies ordinary movement axes to NativeApp;
    // no receive, damage, respawn, input sequence, or authoritative state is manufactured here.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeDeathSmoke : MonoBehaviour
    {
        enum Stage
        {
            AwaitHub,
            Travel,
            Warning,
            RimLoad,
            Hunt,
            Dead,
            HubLoad,
            Resume,
            Finished,
        }

        const double GateRadius = 42; // original shared.js gate trigger
        Stage stage;
        NativeApp app;
        string pilot,
            failure;
        int generation = -1,
            hubMid = -1,
            rimMid = -1,
            rimShip,
            rimSpawn,
            hubShip,
            hubSpawn;
        int deadCaptureFrame = -1;
        bool nextDeathFrameCaptured;
        long hubEpoch,
            rimEpoch,
            hubReturnEpoch,
            resumeSequence;
        V3 gate;
        readonly List<V3> route = new List<V3>();
        readonly HashSet<string> observedHostileNames = new HashSet<string>(StringComparer.Ordinal);
        int waypoint,
            errorCount;
        double started,
            stageAt,
            lastSample,
            timeout = 600,
            warningAt,
            initialHealth = -1,
            lastHealth = -1,
            lastDamageAt = -1,
            stallAt = -1,
            unstickUntil = -1;
        V3 unstickTarget;
        bool finished,
            passed,
            warned,
            accepted,
            damaged,
            countdown,
            countdownDecreased,
            hubMatch,
            rimMatch,
            hubAliveMatch,
            hostileSeen,
            killOnlySeen,
            killerMatched;
        double remoteFrameSeconds = double.NaN;
        double firstCountdown = -1,
            lastCountdown = -1,
            deathAt = -1,
            hubMatchAt = -1;
        JObject warning;
        readonly JArray events = new JArray(),
            samples = new JArray(),
            screenshots = new JArray();
        readonly List<string> errors = new List<string>();
        string Dir => Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
        double Now => Time.realtimeSinceStartupAsDouble;

        void Awake()
        {
            app = GetComponent<NativeApp>();
            started = stageAt = Now;
            Application.logMessageReceived += Log;
            try
            {
                Check(app != null && app.SmokeMode, "explicit development smoke required");
                Check(!string.IsNullOrWhiteSpace(Dir), "QUB3_NATIVE_CAPTURE_DIR required");
                string[] args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "--native-death-timeout");
                if (
                    i >= 0
                    && (
                        i + 1 >= args.Length
                        || !double.TryParse(
                            args[i + 1],
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out timeout
                        )
                        || double.IsNaN(timeout)
                        || double.IsInfinity(timeout)
                        || timeout < 90
                        || timeout > 900
                    )
                )
                    throw new ArgumentException("--native-death-timeout must be 90..900 seconds");
                Directory.CreateDirectory(Dir);
                Event(
                    "begin",
                    new JObject
                    {
                        ["timeoutSeconds"] = timeout,
                        ["method"] =
                            "ordinary route and hostile danger; no forced death or respawn",
                    }
                );
            }
            catch (Exception ex)
            {
                Finish(false, "setup: " + ex.Message);
            }
        }

        static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        void Set(Stage next)
        {
            stage = next;
            stageAt = Now;
        }

        void Event(string name, JObject detail = null)
        {
            if (events.Count >= 256)
                throw new InvalidOperationException("event bound exceeded");
            var g = app?.CurrentGame;
            events.Add(
                new JObject
                {
                    ["event"] = name,
                    ["seconds"] = Now - started,
                    ["stage"] = stage.ToString(),
                    ["sector"] = g?.Sector,
                    ["pilot"] = g?.PilotId,
                    ["generation"] = g?.Session.Generation,
                    ["epoch"] = g?.WorldEpoch,
                    ["mid"] = g?.MatchMid,
                    ["ship"] = g?.You,
                    ["spawn"] = g?.Predictor.Spawn,
                    ["sequence"] = g?.Predictor.Sequence,
                    ["ack"] = g?.Predictor.LastAck,
                    ["detail"] = detail,
                }
            );
            if (!string.IsNullOrEmpty(Dir))
                File.WriteAllText(Path.Combine(Dir, "native-death-events.json"), events.ToString());
        }

        void Capture(string label)
        {
            if (screenshots.Count >= 20)
                throw new InvalidOperationException("screenshot bound exceeded");
            string name =
                "death-"
                + screenshots.Count.ToString("D2", CultureInfo.InvariantCulture)
                + "-"
                + label
                + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, name));
            screenshots.Add(name);
        }

        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Assert && type != LogType.Exception)
                return;
            errorCount++;
            if (errors.Count < 12)
                errors.Add(type + ": " + message.Substring(0, Math.Min(256, message.Length)));
        }

        // NativeApp registered this callback before Pump. It is a received 'match', NOT a
        // respawn 'sp' or an ACK 'm'. Never infer one from the other.
        public void ObserveAcceptedMatch(Game g)
        {
            if (finished)
                return;
            try
            {
                Check(
                    g != null
                        && ReferenceEquals(g, app.CurrentGame)
                        && g.Generation == g.Session.Generation,
                    "stale match callback"
                );
                if (stage == Stage.AwaitHub)
                {
                    Check(g.Sector == "hub", "fresh fixture must start in Hub");
                    Event("initial-hub-match-received");
                    return;
                }
                Check(
                    g.Session.Generation == generation && g.PilotId == pilot,
                    "match changed pilot/generation"
                );
                if (stage == Stage.Travel && accepted && g.Sector == "rim")
                {
                    Check(
                        g.MatchMid != hubMid && g.WorldEpoch > hubEpoch,
                        "Rim did not change match/epoch"
                    );
                    rimMid = g.MatchMid;
                    rimEpoch = g.WorldEpoch;
                    rimShip = g.You;
                    rimSpawn = g.Predictor.Spawn;
                    rimMatch = true;
                    Event("rim-match-received", new JObject { ["aliveInMatch"] = g.LocalAlive });
                    Set(Stage.RimLoad);
                }
                else if (stage == Stage.Dead && countdown && g.Sector == "hub")
                {
                    Check(
                        countdownDecreased,
                        "Hub return before second distinct received s countdown"
                    );
                    Check(
                        Now - deathAt >= Math.Max(3, firstCountdown - 1.5),
                        "Hub returned too early for received server countdown"
                    );
                    Check(
                        g.MatchMid != rimMid && g.WorldEpoch > rimEpoch,
                        "Hub return reused Rim match/epoch"
                    );
                    hubShip = g.You;
                    hubSpawn = g.Predictor.Spawn;
                    hubReturnEpoch = g.WorldEpoch;
                    hubAliveMatch = g.LocalAlive;
                    hubMatch = true;
                    hubMatchAt = Now;
                    Event(
                        "automatic-hub-match-received",
                        new JObject
                        {
                            ["aliveInMatch"] = hubAliveMatch,
                            ["rimShip"] = rimShip,
                            ["rimSpawn"] = rimSpawn,
                            ["note"] =
                                "server match may replace ship/spawn after death; not a Rim sp claim",
                        }
                    );
                    Set(Stage.HubLoad);
                }
                else
                    throw new InvalidOperationException(
                        "unexpected match during " + stage + " / " + g.Sector
                    );
            }
            catch (Exception ex)
            {
                Finish(false, ex.Message);
            }
        }

        // Called by host after Pump, risk Sync and risk input. The ONLY UI action is the
        // exact current warning's semantic accept; no synthetic rimok or skipped consent.
        public void Observe(
            Game g,
            JObject currentWarning,
            Func<string, bool> riskAction,
            double capturedRemoteFrameSeconds
        )
        {
            if (finished)
                return;
            try
            {
                Check(
                    !double.IsNaN(capturedRemoteFrameSeconds)
                        && !double.IsInfinity(capturedRemoteFrameSeconds),
                    "missing host frame clock"
                );
                remoteFrameSeconds = capturedRemoteFrameSeconds;
                Tick(g, currentWarning, riskAction);
            }
            catch (Exception ex)
            {
                Finish(false, ex.GetType().Name + ": " + ex.Message);
            }
        }

        void Update()
        {
            if (finished)
                return;
            if (Now - started > timeout)
                Finish(false, "overall timeout: NPC may not kill in bounded time");
            else if (errorCount != 0)
                Finish(false, "Unity error/assert/exception");
            else if (app?.CurrentGame?.Fatal == true)
                Finish(false, "protocol fault: " + app.CurrentGame.ProtocolFault);
        }

        void Tick(Game g, JObject currentWarning, Func<string, bool> riskAction)
        {
            if (g == null)
                return; // sign-in may still be underway; overall timeout applies
            Check(!g.Fatal, "fatal protocol: " + g.ProtocolFault);
            if (generation >= 0)
            {
                Check(
                    g.Session.Generation == generation
                        && g.Generation == generation
                        && g.Session.Connected,
                    "unexpected disconnect/generation change"
                );
                Check(g.PilotId == pilot, "pilot changed");
                int expected =
                    stage == Stage.Travel || stage == Stage.Warning ? hubMid
                    : stage == Stage.RimLoad || stage == Stage.Hunt || stage == Stage.Dead ? rimMid
                    : hubMid;
                if (stage == Stage.HubLoad || stage == Stage.Resume)
                    expected = g.MatchMid; // checked below
                if (stage != Stage.HubLoad && stage != Stage.Resume)
                    Check(
                        g.MatchMid == expected
                            && g.WorldEpoch == (expected == hubMid ? hubEpoch : rimEpoch),
                        "match identity changed without expected accepted callback"
                    );
                else
                    Check(
                        hubMatch
                            && g.MatchMid != rimMid
                            && g.WorldEpoch == hubReturnEpoch
                            && g.You == hubShip,
                        "Hub return identity changed unexpectedly"
                    );
            }
            if (!g.Playing || !g.World.Ready || !app.FlightControlsReady || !app.View.VisualReady)
                return;
            Check(g.SectorTravelSupported, "negotiated sector travel required");
            if (stage == Stage.AwaitHub)
            {
                Check(g.Sector == "hub", "fresh fixture did not start in Hub");
                Check(Now - stageAt < 30, "no initial positive-health Hub snapshot");
                if (!g.LocalAlive || g.Hp <= 0 || string.IsNullOrEmpty(g.PilotId))
                    return;
                pilot = g.PilotId;
                generation = g.Session.Generation;
                hubMid = g.MatchMid;
                hubEpoch = g.WorldEpoch;
                JObject selected = null;
                foreach (JObject entry in g.World.Gates)
                    if ((string)entry["to"] == "rim")
                    {
                        selected = entry;
                        break;
                    }
                Check(selected != null, "authoritative Hub has no Rim gate");
                gate = FlightState.Vector(selected["p"]);
                route.AddRange(
                    NativeSectorSmoke.PlanWaypoints(g.Predictor.State.Position, gate, true)
                );
                Check(route.Count > 0, "route planner returned no waypoints");
                Event(
                    "hub-ready-depart",
                    new JObject
                    {
                        ["gate"] = new JArray(gate.Array()),
                        ["waypoints"] = route.Count,
                        ["hp"] = g.Hp,
                        ["shield"] = g.Shield,
                    }
                );
                Capture("hub-depart");
                Set(Stage.Travel);
            }
            Check(g.PilotId == pilot, "pilot changed");
            if (stage == Stage.Travel || stage == Stage.Warning)
            {
                Check(g.Sector == "hub" && g.LocalAlive && g.Hp > 0, "died before Rim encounter");
                Check(Now - stageAt < 180, "Hub gate travel timed out; no forced spool");
                double distance = (g.Predictor.State.Position - gate).Length;
                if (
                    stage == Stage.Travel
                    && !accepted
                    && currentWarning != null
                    && distance <= GateRadius
                )
                {
                    Check(
                        (string)currentWarning["to"] == "rim"
                            && currentWarning["cargo"] is JObject
                            && currentWarning["v"] != null
                            && app.Risks.Open,
                        "not the current visible Rim warning"
                    );
                    warning = currentWarning;
                    warned = true;
                    warningAt = Now;
                    Event(
                        "rim-warning-received",
                        new JObject
                        {
                            ["to"] = "rim",
                            ["cargo"] = currentWarning["cargo"].DeepClone(),
                            ["value"] = currentWarning["v"].DeepClone(),
                        }
                    );
                    Capture("risk-warning");
                    Set(Stage.Warning);
                }
                if (stage == Stage.Warning)
                {
                    Check(
                        ReferenceEquals(warning, currentWarning)
                            && distance <= GateRadius
                            && app.Risks.Open,
                        "Rim warning was retired or gate exited before consent"
                    );
                    if (Now - warningAt >= 1)
                    {
                        Check(
                            riskAction != null && riskAction("rim.accept"),
                            "current warning semantic UI accept refused"
                        );
                        accepted = true;
                        Event(
                            "rim-risk-explicit-automated-accept",
                            new JObject { ["physicalConsent"] = false }
                        );
                        Capture("risk-accepted");
                        Set(Stage.Travel);
                    }
                }
                return;
            }
            if (stage == Stage.RimLoad)
            {
                Check(
                    g.Sector == "rim" && g.You == rimShip && g.Predictor.Spawn == rimSpawn,
                    "Rim ship/spawn changed before death"
                );
                Check(Now - stageAt < 30, "no initial positive-health Rim snapshot");
                if (!g.LocalAlive || g.Hp <= 0 || g.Death.Show)
                {
                    Check(
                        !g.Death.HasCountdown,
                        "Rim initial ship already died before alive acceptance"
                    );
                    return;
                }
                initialHealth = lastHealth = (double)g.Hp + g.Shield;
                lastDamageAt = Now;
                Event("rim-alive-ready", new JObject { ["hp"] = g.Hp, ["shield"] = g.Shield });
                Capture("rim-alive");
                Set(Stage.Hunt);
            }
            if (stage == Stage.Hunt || stage == Stage.Dead)
            {
                Check(
                    g.Sector == "rim" && g.You == rimShip && g.Predictor.Spawn == rimSpawn,
                    "Rim ship/spawn changed before Hub return"
                );
                Check(
                    g.Death.HasShip
                        && g.Death.Generation == generation
                        && g.Death.Epoch == rimEpoch
                        && g.Death.Ship == rimShip
                        && g.Death.Spawn == rimSpawn,
                    "death presentation lost Rim identity"
                );
                double health = (double)g.Hp + g.Shield;
                // Hp/Shield are populated by accepted 's' rows, never by the kill-feed 'k'.
                if (stage == Stage.Hunt && health < lastHealth && lastHealth > 0)
                {
                    lastDamageAt = Now;
                    if (!damaged)
                    {
                        damaged = true;
                        Event(
                            "received-s-health-decreased",
                            new JObject
                            {
                                ["from"] = lastHealth,
                                ["to"] = health,
                                ["hp"] = g.Hp,
                                ["shield"] = g.Shield,
                            }
                        );
                        Capture("received-damage");
                    }
                }
                lastHealth = health;
                if (stage == Stage.Hunt && !g.LocalAlive && g.Death.Show && !g.Death.HasCountdown)
                {
                    // 'k' may precede the first dead 's'. Never pass OR prematurely fail on k alone.
                    if (!killOnlySeen)
                    {
                        killOnlySeen = true;
                        Event(
                            "dead-presentation-awaiting-s",
                            new JObject
                            {
                                ["feedEntries"] = g.Death.Feed.Count,
                                ["note"] = "not a received dead snapshot or countdown",
                            }
                        );
                    }
                }
                if (stage == Stage.Hunt && !g.LocalAlive && g.Death.Show && g.Death.HasCountdown)
                {
                    Check(hostileSeen, "no visible hostile actor encountered before death");
                    Check(
                        damaged,
                        "no received health decrease before death; cannot claim received damage"
                    );
                    // Kill feed identifies an actor; s alone proves death but NOT its cause.
                    // Name matching alone is not exact actor/NPC attribution. Require an
                    // independent sanitized server trace before claiming the killer was AI.
                    killerMatched =
                        !string.IsNullOrEmpty(g.Death.Killer)
                        && observedHostileNames.Contains(g.Death.Killer);
                    Check(
                        killerMatched,
                        "no received k name matched an observed hostile; do not infer an NPC killer"
                    );
                    Check(
                        g.Death.HasCountdown && !g.Death.Alive && g.Hp == 0,
                        "kill feed alone is not an authoritative 's' death/countdown"
                    );
                    Check(
                        g.Death.Seconds >= 4.5 && g.Death.Seconds <= 6.5,
                        "missing original server six-second countdown sample"
                    );
                    firstCountdown = lastCountdown = g.Death.Seconds;
                    deathAt = Now;
                    countdown = true;
                    Event(
                        "received-s-dead-countdown",
                        new JObject
                        {
                            ["remainingSeconds"] = firstCountdown,
                            ["hp"] = g.Hp,
                            ["shield"] = g.Shield,
                            ["overlay"] = g.Death.Show,
                            ["killerFromKFeed"] = g.Death.Killer,
                            ["feedEntries"] = g.Death.Feed.Count,
                            ["note"] =
                                "k name matched a visible hostile; s separately proves death/countdown; raw actor identity needs server trace",
                        }
                    );
                    deadCaptureFrame = Time.frameCount;
                    Capture("dead-countdown");
                    Event("dead-capture-queued", new JObject { ["unityFrame"] = deadCaptureFrame });
                    Set(Stage.Dead);
                }
                if (stage == Stage.Dead)
                {
                    Check(
                        !g.LocalAlive && g.Death.Show && g.Death.HasCountdown && !g.Death.Alive,
                        "death overlay/countdown ended without authoritative Hub return"
                    );
                    // ScreenCapture queues work until the frame finishes. Never queue both
                    // the first and the follow-up death screenshot during one GUI frame.
                    if (!nextDeathFrameCaptured && Time.frameCount > deadCaptureFrame)
                    {
                        Capture("dead-countdown-next-frame");
                        nextDeathFrameCaptured = true;
                        Event("dead-followup-capture-queued",
                            new JObject { ["unityFrame"] = Time.frameCount });
                    }
                    if (g.Death.Seconds < lastCountdown - .02)
                    {
                        countdownDecreased = true;
                        lastCountdown = g.Death.Seconds;
                        Event(
                            "received-s-countdown-decreased",
                            new JObject { ["remainingSeconds"] = lastCountdown }
                        );
                    }
                    if (Now - lastSample >= .45 && samples.Count < 800)
                    {
                        lastSample = Now;
                        samples.Add(
                            new JObject
                            {
                                ["seconds"] = Now - started,
                                ["stage"] = "dead",
                                ["countdownFromS"] = g.Death.Seconds,
                                ["overlay"] = g.Death.Show,
                                ["hp"] = g.Hp,
                                ["ack"] = g.Predictor.LastAck,
                            }
                        );
                    }
                    Check(
                        Now - stageAt < 30,
                        "no automatic server Hub return after death countdown"
                    );
                }
                else
                    Check(
                        Now - stageAt < 240,
                        "normal Rim danger did not kill pilot in bounded time; FAIL without synthetic death"
                    );
                return;
            }
            if (stage == Stage.HubLoad)
            {
                Check(
                    g.Sector == "hub"
                        && hubMatch
                        && countdown
                        && g.Death.HasShip
                        && g.Death.Ship == hubShip,
                    "missing received Hub match after Rim death"
                );
                Check(Now - stageAt < 45, "no positive-health authoritative Hub respawn");
                if (
                    !g.LocalAlive
                    || !g.Death.Alive
                    || g.Death.Show
                    || g.Hp <= 0
                    || (!hubAliveMatch && g.Predictor.Spawn <= hubSpawn)
                )
                    return;
                Event(
                    "hub-alive-after-server-return",
                    new JObject
                    {
                        ["hubMatchInitiallyAlive"] = hubAliveMatch,
                        ["hubMatchSpawn"] = hubSpawn,
                        ["currentSpawn"] = g.Predictor.Spawn,
                        ["source"] = hubAliveMatch ? "match + s" : "sp + s",
                        ["hp"] = g.Hp,
                    }
                );
                Capture("hub-respawned");
                resumeSequence = g.Predictor.Sequence;
                Set(Stage.Resume);
            }
            if (stage == Stage.Resume)
            {
                Check(
                    g.Sector == "hub" && g.LocalAlive && g.Hp > 0 && g.Death.Alive,
                    "Hub flight stopped before ACK"
                );
                if (
                    g.Predictor.Sequence > resumeSequence
                    && g.Predictor.LastAck > resumeSequence
                    && g.Predictor.LastAck <= g.Predictor.Sequence
                )
                {
                    Event(
                        "hub-m-ack-resumed",
                        new JObject
                        {
                            ["sequenceBefore"] = resumeSequence,
                            ["sequenceAfter"] = g.Predictor.Sequence,
                            ["lastAck"] = g.Predictor.LastAck,
                            ["pending"] = g.Predictor.Pending.Count,
                        }
                    );
                    Capture("hub-ack");
                    Finish(
                        warned
                            && accepted
                            && rimMatch
                            && hostileSeen
                            && killerMatched
                            && damaged
                            && countdown
                            && countdownDecreased
                            && hubMatch,
                        "ordinary Hub/Rim hostile encounter, received s damage/countdown, automatic Hub match and m ACK; exact NPC cause unverified"
                    );
                }
                else
                    Check(Now - stageAt < 15, "no post-return normal input ACK");
            }
        }

        // NativeApp calls this on its normal enabled Command path before FireInput.Sample.
        // Never sets Fire*, invokes Step/Flush, or changes any Game/Predictor/physics field.
        public Command Drive(Command input)
        {
            input.Throttle = input.Yaw = input.Pitch = input.Roll = input.Strafe = input.Lift = 0;
            input.Boost = input.EngineOff = input.GearDown = input.Stop = false;
            input.Brake = true;
            var g = app?.CurrentGame;
            if (
                finished
                || g == null
                || !app.FlightControlsReady
                || app.IsOverlayOpen
                || g.Session.Generation != generation
                || !g.LocalAlive
            )
                return input;
            if (stage == Stage.Travel && !accepted && g.Sector == "hub" && route.Count > 0)
            {
                while (
                    waypoint < route.Count - 1
                    && (g.Predictor.State.Position - route[waypoint]).Length < 85
                )
                    waypoint++;
                return NativeSectorSmoke.Steer(input, g.Predictor.State, route[waypoint]);
            }
            if (stage == Stage.Hunt && g.Sector == "rim")
            {
                // Server's hunter bots have npc:null in info(s), like humans. Choose visible
                // hostile ships from received state, never claim NPC identity from npcKind alone.
                // Even a one-human fixture is not exact actor/causal attribution by name.
                RemoteShip nearest = null;
                double best = double.MaxValue;
                var candidates = new List<(RemoteShip ship, V3 pos, double dist)>();
                V3 myPos = g.Predictor.State.Position;
                if (g.Ships.TryGetValue(g.You, out var own))
                    foreach (var other in g.Ships.Values)
                    {
                        if (other.Id == g.You || other.Team == own.Team || other.Hidden)
                            continue;
                        if (
                            double.IsNaN(remoteFrameSeconds)
                            || !g.TryRemotePose(other.Id, remoteFrameSeconds, out var pose)
                            || !pose.Alive
                        )
                            continue;
                        if (!string.IsNullOrEmpty(other.Name) && observedHostileNames.Count < 128)
                            observedHostileNames.Add(other.Name);
                        double d = (pose.P - myPos).Length;
                        candidates.Add((other, pose.P, d));
                        if (d < best)
                        {
                            best = d;
                            nearest = other;
                        }
                    }
                if (nearest != null && !hostileSeen)
                {
                    hostileSeen = true;
                    Event(
                        "received-hostile-actor-encounter",
                        new JObject
                        {
                            ["actorId"] = nearest.Id,
                            ["npcKindWhenExposed"] = nearest.Npc,
                            ["distanceMeters"] = best,
                            ["note"] =
                                "server hunter bots have npc:null; actor/causal identity requires a separate server trace",
                        }
                    );
                }
                if (candidates.Count > 0)
                {
                    candidates.Sort((a, b) => a.dist.CompareTo(b.dist));
                    var chosen = candidates[0];
                    double quiet = lastDamageAt > 0 ? Now - lastDamageAt : 0;
                    if (quiet > 10)
                    {
                        int cycle = Math.Max(0, (int)((quiet - 10) / 12));
                        int bossIndex = candidates.FindIndex(c => c.ship.Npc == "dreadnought");
                        if (cycle == 0 && bossIndex >= 0) chosen = candidates[bossIndex];
                        else chosen = candidates[cycle % candidates.Count];
                    }
                    if (Now < unstickUntil)
                        return NativeSectorSmoke.Steer(input, g.Predictor.State, unstickTarget);
                    if (chosen.dist > 155 && g.Predictor.State.Velocity.Length < 4)
                    {
                        if (stallAt < 0) stallAt = Now;
                        else if (Now - stallAt > 1.5)
                        {
                            V3 toTarget = (chosen.pos - myPos).Unit;
                            V3 side = new V3(-toTarget.Z, 0, toTarget.X);
                            if (side.Length < .1) side = new V3(1, 0, 0);
                            unstickTarget = myPos + side.Unit * 130 + new V3(0, 150, 0);
                            unstickUntil = Now + 2.2;
                            stallAt = -1;
                            return NativeSectorSmoke.Steer(input, g.Predictor.State, unstickTarget);
                        }
                    }
                    else stallAt = -1;

                    if (chosen.dist > 165)
                        return NativeSectorSmoke.Steer(
                            input,
                            g.Predictor.State,
                            SteerAroundBodies(myPos, chosen.pos, g.World)
                        );
                    if (chosen.dist < 95 || quiet > 5)
                    {
                        double angle = Now * .45;
                        V3 orbit = chosen.pos + new V3(Math.Cos(angle) * 165, 24, Math.Sin(angle) * 165);
                        return NativeSectorSmoke.Steer(
                            input,
                            g.Predictor.State,
                            SteerAroundBodies(myPos, orbit, g.World)
                        );
                    }
                }
            }
            return input; // hold position under ordinary danger; timeout fails if no real death
        }

        static V3 SteerAroundBodies(V3 from, V3 to, World world)
        {
            if (world == null) return to;
            V3 span = to - from;
            double len = span.Length;
            if (len < 1) return to;
            V3 dir = span / len;
            double nearestProj = double.MaxValue;
            V3 detour = to;
            foreach (var body in world.Bodies)
            {
                double radius = Math.Max(body.Radius, Math.Max(body.Half.X, Math.Max(body.Half.Y, body.Half.Z))) + 22;
                if (radius <= 22) continue;
                V3 rel = body.Position - from;
                double proj = rel.Dot(dir);
                if (proj <= 0 || proj >= len - 25 || proj >= nearestProj) continue;
                V3 closest = from + dir * proj;
                V3 away = closest - body.Position;
                if (away.Length >= radius) continue;
                nearestProj = proj;
                V3 side = away.Length > .5
                    ? away.Unit
                    : new V3(-dir.Z, .6, dir.X).Unit;
                detour = body.Position + side * (radius + 20);
            }
            return detour;
        }

        void Finish(bool ok, string reason)
        {
            if (finished)
                return;
            finished = true;
            failure = reason;
            passed = ok && errorCount == 0;
            Set(Stage.Finished);
            try
            {
                if (!string.IsNullOrEmpty(Dir))
                {
                    Directory.CreateDirectory(Dir);
                    Capture(passed ? "final" : "failure");
                    Write();
                }
            }
            catch (Exception ex)
            {
                passed = false;
                Debug.LogError("death smoke evidence: " + ex.Message);
            }
            app?.FinishNoticeDiagnostics();
            Debug.Log("QUB3 native death smoke " + (passed ? "PASS" : "FAIL") + ": " + reason);
            Invoke(nameof(Quit), .8f); // screenshot/render work may report deferred errors
        }

        void Write()
        {
            var g = app?.CurrentGame;
            File.WriteAllText(
                Path.Combine(Dir, "native-death-smoke.json"),
                new JObject
                {
                    ["passed"] = passed && errorCount == 0,
                    ["reason"] = failure,
                    ["elapsedSeconds"] = Now - started,
                    ["timeoutSeconds"] = timeout,
                    ["pilot"] = pilot,
                    ["samePilot"] = pilot != null && pilot == g?.PilotId,
                    ["generation"] = generation,
                    ["finalGeneration"] = g?.Session.Generation,
                    ["hubMid"] = hubMid,
                    ["rimMid"] = rimMid,
                    ["returnMid"] = hubMatch ? g?.MatchMid : null,
                    ["rimShip"] = rimShip,
                    ["rimSpawn"] = rimSpawn,
                    ["hubShip"] = hubShip,
                    ["hubMatchSpawn"] = hubSpawn,
                    ["hubCurrentSpawn"] = g?.Predictor.Spawn,
                    ["warningReceived"] = warned,
                    ["riskUiAutomatedAccept"] = accepted,
                    ["healthInitially"] = initialHealth,
                    ["visibleHostileActorEncountered"] = hostileSeen,
                    ["killOnlyPresentationSeenBeforeS"] = killOnlySeen,
                    ["killerFromKMatchedPreviouslyVisibleHostile"] = killerMatched,
                    ["receivedHealthDecrease"] = damaged,
                    ["receivedDeadCountdown"] = countdown,
                    ["countdownDecreasedFromSecondS"] = countdownDecreased,
                    ["firstCountdownSeconds"] = firstCountdown,
                    ["lastCountdownSeconds"] = lastCountdown,
                    ["deathToHubSeconds"] = deathAt < 0 || !hubMatch ? -1 : hubMatchAt - deathAt,
                    ["automaticHubMatch"] = hubMatch,
                    ["hubMatchInitiallyAlive"] = hubAliveMatch,
                    ["lastAck"] = g?.Predictor.LastAck,
                    ["sequence"] = g?.Predictor.Sequence,
                    ["physicalConsentOrInputTested"] = false,
                    ["rawKOrSpFrameRecorded"] = false,
                    ["attribution"] =
                        "Fixture must contain only one human. k killer name must match a previously visible hostile actor; s independently proves health decline and death/countdown. Hunter bots have npc:null and duplicate names or last-hit credit cannot be excluded without a sanitized server trace. Hub return is a new match, not necessarily an sp in Rim.",
                    ["events"] = events,
                    ["samples"] = samples,
                    ["screenshots"] = screenshots,
                    ["errors"] = new JArray(errors),
                    ["unity"] = Application.unityVersion,
                    ["platform"] = Application.platform.ToString(),
                    ["graphics"] = SystemInfo.graphicsDeviceName,
                }.ToString()
            );
        }

        void Quit()
        {
            if (errorCount != 0)
                passed = false;
            try
            {
                if (!string.IsNullOrEmpty(Dir))
                    Write();
            }
            catch (Exception ex)
            {
                passed = false;
                Debug.LogError("death smoke final evidence: " + ex.Message);
            }
            Application.logMessageReceived -= Log;
            if (!Application.isEditor)
                Application.Quit(passed ? 0 : 1);
            else if (!passed)
                Debug.LogError("Native death smoke failed");
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= Log;
        }
    }
}
#endif
