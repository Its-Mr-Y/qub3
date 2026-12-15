#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.Proposed.MiningAdapter;
using Qub3.Proposed;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // Fresh disposable ORIGINAL Node pilot only. Drives ordinary Host Command and virtual InputSystem;
    // never alters Game/World, steps, messages, physics, grants, time or authoritative mining RNG.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeMiningSmoke : MonoBehaviour
    {
        enum Phase { Hub, Gate, Select, Approach, Aim, Hold, Receipt, Reconnect, ReturnGate, Done }
        const double Limit = 475, GateLimit = 205;
        static double ReadinessLimit(Phase current) => current == Phase.Hub ? 70
            : current == Phase.Gate ? GateLimit : 35;
        readonly List<V3> route = new List<V3>();
        readonly JArray checks = new JArray(), samples = new JArray(), captures = new JArray();
        NativeApp app;
        Keyboard keyboard, oldKeyboard;
        Mouse mouse, oldMouse;
        Gamepad pad, oldPad;
        InputSettings.BackgroundBehavior oldBackground;
        bool backgroundChanged, done, passed, edited, vrSeen, beam, candidate, inventory, xpChanged;
        bool harvestAckObserved;
        int errors, hubMid = -1, mid = -1, generation, ship, spawn, waypoint, fieldId = -1, ordinal = -1, captureFrame = -1;
        int beforeCargo;
        long epoch, firingSequence;
        double started, entered, sampled, beforeXp;
        string pilot, captureDir, failure;
        V3 stand, cell;
        Phase phase;
        NativeMiningApproachPlanner approachPlan;
        Game planningGame;
        World planningWorld;
        int planningFitRevision, planningProfileRevision;
        bool planningRetired;
        Game subscribed;
        JObject latestScopeFacts, latestAimRay;
        int aimRayMismatches;
        int reconnectGeneration, reconnectHubMid = -1, reconnectHubSpawn, reconnectHubShip;
        int reconnectHavenMid = -1, reconnectHavenSpawn, reconnectHavenShip;
        long reconnectHubEpoch, reconnectHavenEpoch, reconnectHavenSent;
        World reconnectHubWorld;
        double Now => Time.realtimeSinceStartupAsDouble;
        static void Require(bool pass, string code) { if (!pass) throw new InvalidOperationException(code); }
        void Awake()
        {
            app = GetComponent<NativeApp>();
            started = entered = Now;
            captureDir = Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
            Application.logMessageReceived += OnLog;
            try
            {
                Require(app != null && app.SmokeMode && !string.IsNullOrEmpty(captureDir), "development-fixture-required");
                Directory.CreateDirectory(captureDir);
                oldBackground = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                backgroundChanged = true;
                oldKeyboard = Keyboard.current; oldMouse = Mouse.current; oldPad = Gamepad.current;
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3MiningSmokeKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("QUB3MiningSmokeMouse");
                pad = InputSystem.AddDevice<Gamepad>("QUB3MiningSmokeGamepad");
                Queue(false);
            }
            catch (Exception ex) { Finish(false, "setup-" + ex.GetType().Name); }
        }
        void OnLog(string message, string stack, LogType type)
        { if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) errors++; }
        void Queue(bool primary)
        {
            if (keyboard != null && keyboard.added) keyboard.MakeCurrent();
            if (mouse != null && mouse.added) mouse.MakeCurrent();
            if (pad != null && pad.added) pad.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            var pointer = new MouseState { position = new Vector2(Screen.width / 2f, Screen.height / 2f) };
            if (primary) pointer = pointer.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, pointer);
            InputSystem.QueueStateEvent(pad, new GamepadState());
        }
        void Change(Phase next) { phase = next; entered = Now; checks.Add(next.ToString()); }
        // Only movement axes are composed here. Fire comes from Host's normal virtual mouse sampler.
        public Command Drive(Command command)
        {
            command.Throttle = command.Yaw = command.Pitch = command.Roll = command.Strafe = command.Lift = 0;
            command.Boost = command.EngineOff = command.GearDown = command.Stop = false;
            command.Brake = true;
            Game g = app?.CurrentGame;
            if (done || g == null || !app.FlightControlsReady || app.IsOverlayOpen) return command;
            if (phase == Phase.Gate && g.Sector == "hub" && g.MatchMid == hubMid && route.Count > 0)
            {
                while (waypoint < route.Count - 1 && (g.Predictor.State.Position - route[waypoint]).Length < 85)
                    waypoint++;
                return NativeSectorSmoke.Steer(command, g.Predictor.State, route[waypoint]);
            }
            if (phase == Phase.ReturnGate && g.Session.Connected && g.Generation == reconnectGeneration
                && g.Generation == g.Session.Generation && g.Sector == "hub" && g.MatchMid == reconnectHubMid
                && g.WorldEpoch == reconnectHubEpoch && ReferenceEquals(g.World, reconnectHubWorld)
                && g.Predictor.Spawn == reconnectHubSpawn && g.You == reconnectHubShip
                && g.PilotId == pilot && g.LocalAlive && !g.Fatal && route.Count > 0)
            {
                while (waypoint < route.Count - 1 && (g.Predictor.State.Position - route[waypoint]).Length < 85)
                    waypoint++;
                return NativeSectorSmoke.Steer(command, g.Predictor.State, route[waypoint]);
            }
            if (phase == Phase.Approach && g.Sector == "haven" && g.MatchMid == mid)
                return NativeSectorSmoke.Steer(command, g.Predictor.State, stand);
            if (phase == Phase.Aim && g.Sector == "haven" && g.MatchMid == mid)
            {
                // Source controller turn convention only; brake/no thrust prevents steering INTO the rock.
                var aim = NativeSectorSmoke.Steer(command, g.Predictor.State, cell);
                command.Yaw = aim.Yaw; command.Pitch = aim.Pitch;
            }
            return command;
        }
        static bool Count(JObject profile, string key, out int n)
        {
            n = -1;
            var token = profile?["cargo"]?[key];
            if (token?.Type != JTokenType.Integer) return false;
            long value = (long)token;
            if (value < 0 || value > int.MaxValue) return false;
            n = (int)value; return true;
        }
        void Capture(string name)
        {
            Require(Time.frameCount > captureFrame, "same-frame-screenshot-request");
            captureFrame = Time.frameCount;
            string file = "native-mining-" + name + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(captureDir, file));
            captures.Add(new JObject { ["file"] = file, ["frame"] = captureFrame, ["phase"] = phase.ToString() });
        }
        void OnVoxel(int id, int index, bool removed)
        {
            // Game publishes only AFTER accepted vx/vr (not the local advisory candidate).
            if (phase == Phase.Hold && subscribed == app.CurrentGame
                && subscribed.Generation == generation && subscribed.MatchMid == mid
                && subscribed.WorldEpoch == epoch && id == fieldId && index == ordinal)
            {
                if (removed) edited = true; // accepted original vx
                else { edited = false; vrSeen = true; } // accepted vr withdraws the cell proof
            }
        }
        void Subscribe(Game g)
        {
            if (subscribed == g) return;
            if (subscribed != null) subscribed.VoxelChanged -= OnVoxel;
            subscribed = g;
            if (g != null) g.VoxelChanged += OnVoxel;
        }
        // The full admission and source publication are validated at plan start. Between
        // render calls use the immutable lifecycle/fit lease and planner's world/edit witness;
        // the full published validation and original ray run again before accepting a cell.
        bool PlanningLease(Game g)
        {
            bool current = !planningRetired && g != null && ReferenceEquals(g, planningGame)
                && ReferenceEquals(g.World, planningWorld) && g.Generation == generation
                && g.Session.Generation == generation && g.Session.Connected
                && g.MatchMid == mid && g.WorldEpoch == epoch && g.World.Edits.WorldEpoch == epoch
                && g.Predictor.Spawn == spawn && g.You == ship && g.PilotId == pilot
                && g.Sector == "haven" && g.LocalAlive && !g.Fatal
                && g.MiningSupported && g.Session.RequestedMinor == 7
                && g.MiningInputAllowed && g.Fitted.HasAcceptedProfile
                && g.Station.Revision == planningProfileRevision
                && g.Fitted.AcceptedFitRevision == planningFitRevision && !app.IsOverlayOpen;
            if (!current) planningRetired = true;
            return current;
        }
        NativeMiningApproachPlanner.Progress FindApproach(Game g, out NativeMiningApproachPlanner.Selection selected)
        {
            selected = null;
            if (approachPlan == null)
            {
                // Arrival may still carry gate-travel velocity. Brake through ordinary
                // Host input first; never capture a soon-to-be-stale moving approach.
                if (g.Predictor.State.Velocity.Length > .2)
                    return NativeMiningApproachPlanner.Progress.Searching;
                if (!MiningSmokeAdmission.TryTake(g, out _)
                    || !NativeMiningApproachPlanner.TryStart(g.World, g.Predictor.State.Position,
                        g.Predictor.State.Radius, out approachPlan))
                    return NativeMiningApproachPlanner.Progress.Refused;
            }
            if (!PlanningLease(g)) return NativeMiningApproachPlanner.Progress.Stale;
            var progress = approachPlan.Advance(g.World, g.Predictor.State.Position,
                g.Predictor.State.Radius, out selected);
            if (progress == NativeMiningApproachPlanner.Progress.Found
                && (!PlanningLease(g) || !MiningSmokeAdmission.TryTake(g, out _)))
                return NativeMiningApproachPlanner.Progress.Stale;
            return progress;
        }
        bool SameHaven(Game g) => g != null && g.Generation == generation && g.MatchMid == mid
            && g.WorldEpoch == epoch && g.Predictor.Spawn == spawn && g.You == ship
            && g.PilotId == pilot && g.Sector == "haven" && MiningSmokeAdmission.TryTake(g, out _);
        static JObject ScopeFacts(Game g)
        {
            if (g == null) return new JObject { ["game"] = false };
            return new JObject {
                ["connected"] = g.Session.Connected, ["requestedMinor"] = g.Session.RequestedMinor,
                ["miningSupported"] = g.MiningSupported, ["playing"] = g.Playing,
                ["localAlive"] = g.LocalAlive, ["fittedProfileKnown"] = g.Fitted.HasAcceptedProfile,
                ["miningInputAllowed"] = g.MiningInputAllowed, ["sector"] = g.Sector,
                ["matchMid"] = g.MatchMid, ["worldMid"] = g.World?.Mid,
                ["worldReady"] = g.World?.Ready, ["strictSector"] = g.World?.StrictSector,
                ["declaredBodies"] = g.World?.DeclaredBodyCount,
                ["observedBodies"] = g.World?.Bodies.Count,
                ["publishedFields"] = g.World?.Edits.FieldCount,
                ["expectedVoxelIntegers"] = g.World?.DownloadVoxelIntegersExpected,
                ["receivedVoxelIntegers"] = g.World?.DownloadVoxelIntegersReceived,
                ["generation"] = g.Generation, ["sessionGeneration"] = g.Session.Generation,
                ["worldEpoch"] = g.WorldEpoch, ["editWorldEpoch"] = g.World?.Edits.WorldEpoch,
                ["spawn"] = g.Predictor.Spawn, ["ownShipPresent"] = g.Ships.ContainsKey(g.You),
            };
        }
        // Passive host presentation diagnostics only; no input permission, fallback or outcome.
        JObject ObservedScopeFacts(Game g)
        {
            var facts = ScopeFacts(g);
            facts["flightControlsReady"] = app?.FlightControlsReady;
            facts["visualReady"] = app?.View?.VisualReady;
            facts["geometryCompleted"] = app?.View?.InitialGeometryCompleted;
            facts["geometryTotal"] = app?.View?.InitialGeometryTotal;
            facts["loadingPhase"] = app != null ? app.Loading.Snapshot.Phase.ToString() : null;
            facts["loadingReady"] = app?.Loading.Snapshot.IsReady;
            return facts;
        }
        // Passive source ray evidence from the *current* predictor nose, never an
        // advisory candidate or the planner's ray from its earlier proposed stand.
        static JArray Coordinates(V3 v) => new JArray(v.X, v.Y, v.Z);
        JObject NoseRayFacts(Game g, V3 from, V3 nose, V3 toward, ProposedMiningRay.Result ray)
        {
            var hit = ray.Hit;
            return new JObject {
                ["seconds"] = Now - started, ["phase"] = phase.ToString(),
                ["position"] = Coordinates(from), ["velocity"] = Coordinates(g.Predictor.State.Velocity),
                ["stand"] = Coordinates(stand), ["cell"] = Coordinates(cell),
                ["standDistance"] = (from - stand).Length,
                ["nose"] = Coordinates(nose), ["cellDirection"] = Coordinates(toward),
                ["noseDotCell"] = nose.Dot(toward),
                ["rayStatus"] = ray.Status.ToString(), ["rayDistance"] = hit?.T,
                ["rayBodyId"] = hit?.BodyId, ["rayFieldId"] = hit?.FieldId,
                ["rayOrdinal"] = hit?.SourceOrdinal, ["rayOre"] = hit?.Ore,
                ["selectedFieldId"] = fieldId, ["selectedOrdinal"] = ordinal,
                ["sourceFerriteHit"] = SourceFerriteHit(ray)
            };
        }
        bool SourceFerriteHit(ProposedMiningRay.Result ray) =>
            ray.Status == ProposedMiningRay.Outcome.Hit && ray.Hit?.FieldId == fieldId
            && ray.Hit.SourceOrdinal == ordinal && ray.Hit.Ore == 0;
        void Sample(Game g)
        {
            if (Now - sampled < .45 || samples.Count >= 400) return;
            sampled = Now;
            latestScopeFacts = ObservedScopeFacts(g);
            JObject aim = null;
            if (phase == Phase.Aim && SameHaven(g))
            {
                V3 from = g.Predictor.State.Position, toward = cell - from;
                if (toward.Length > 1)
                {
                    V3 nose = g.Predictor.State.Rotation.Rotate(new V3(0, 0, -1));
                    aim = NoseRayFacts(g, from, nose, toward / toward.Length,
                        ProposedMiningRay.Evaluate(g.World, from, nose, 170));
                    latestAimRay = aim;
                }
            }
            samples.Add(new JObject { ["seconds"] = Now - started, ["phase"] = phase.ToString(),
                ["position"] = Coordinates(g.Predictor.State.Position),
                ["velocity"] = Coordinates(g.Predictor.State.Velocity),
                ["stand"] = fieldId >= 0 ? Coordinates(stand) : null,
                ["cell"] = fieldId >= 0 ? Coordinates(cell) : null,
                ["noseRay"] = aim,
                ["sector"] = g.Sector, ["generation"] = g.Generation, ["mid"] = g.MatchMid,
                ["worldEpoch"] = g.WorldEpoch, ["spawn"] = g.Predictor.Spawn,
                // Select has a validated immutable planner lease; do not recapture the
                // 364k-cell Haven publication on every passive diagnostic sample.
                ["miningFitAdmitted"] = phase == Phase.Select
                    ? PlanningLease(g) && (approachPlan == null || approachPlan.Current(g.World,
                        g.Predictor.State.Position, g.Predictor.State.Radius))
                    : MiningSmokeAdmission.TryTake(g, out _),
                ["mode"] = app.MiningToolModeForSmoke, ["beamRendererEnabled"] = app.MiningViewForSmoke?.BeamRendererEnabledForSmoke,
                ["candidateFerrite"] = app.MiningViewForSmoke?.FerriteCandidateForSmoke,
                ["seq"] = g.Predictor.Sequence, ["ack"] = g.Predictor.LastAck });
        }
        // The source match handler resets Predictor.Sequence/LastAck on each accepted
        // own ship. A positive ACK on the second socket's Hub is NOT an ACK in Haven.
        static bool NewHavenInputAck(Predictor predictor, int spawn, long firstSent) =>
            predictor != null && predictor.Spawn == spawn && firstSent > 0
            && predictor.Sequence >= firstSent && predictor.LastAck >= firstSent
            && predictor.LastAck <= predictor.Sequence;
        bool ReconnectHavenCurrent(Game g) => g != null && g.Session.Connected
            && g.Generation == reconnectGeneration && g.Generation == g.Session.Generation
            && g.PilotId == pilot && g.Sector == "haven" && g.MatchMid == reconnectHavenMid
            && g.MatchMid != reconnectHubMid && g.WorldEpoch == reconnectHavenEpoch
            && g.WorldEpoch > reconnectHubEpoch && g.WorldEpoch != epoch
            && g.World != null && g.World.Ready && g.World.Mid == g.MatchMid
            && g.World.Edits.WorldEpoch == g.WorldEpoch
            && g.Predictor.Spawn == reconnectHavenSpawn && g.You == reconnectHavenShip
            && g.LocalAlive && !g.Fatal && !app.IsOverlayOpen
            && g.MiningSupported && g.Session.RequestedMinor == 7
            && g.TryMiningXP(out double xp) && xp > beforeXp
            && Count(g.Station.Profile, "ferrite", out int count) && count > beforeCargo
            && MiningSmokeAdmission.TryTake(g, out _);
        void LateUpdate()
        {
            if (done) return;
            try
            {
                Require(Now - started < Limit, "overall-475s-timeout");
                Require(errors == 0, "unity-error");
                Game g = app.CurrentGame;
                if (phase == Phase.Reconnect)
                {
                    if (g == null || !g.Session.Connected || !app.FlightControlsReady
                        || !g.World.Ready)
                    { Require(Now - entered < 45, "reconnect-timeout"); return; }
                    if (g.Generation <= generation)
                    { Require(Now - entered < 45, "same-generation-reconnect"); return; }
                    // A reconnect ordinarily returns to Hub. It is only the starting
                    // point for another real gate flight, never successful mining proof.
                    Require(g.Sector == "hub" && g.PilotId == pilot && g.Generation == g.Session.Generation
                        && g.WorldEpoch > epoch
                        && g.MatchMid >= 0 && g.World.Mid == g.MatchMid && g.LocalAlive
                        && !g.Fatal && !app.IsOverlayOpen && !g.FishingScopeCurrent()
                        && MiningSmokeAdmission.TryTake(g, out _)
                        && g.TryMiningXP(out double hubXp) && hubXp > beforeXp
                        && Count(g.Station.Profile, "ferrite", out int hubCargo) && hubCargo > beforeCargo,
                        "same-pilot-reconnect-hub-or-persisted-harvest-refused");
                    reconnectGeneration = g.Generation; reconnectHubMid = g.MatchMid;
                    reconnectHubEpoch = g.WorldEpoch; reconnectHubSpawn = g.Predictor.Spawn;
                    reconnectHubShip = g.You; reconnectHubWorld = g.World;
                    route.Clear(); waypoint = 0;
                    JObject gate = null;
                    foreach (JObject candidateGate in g.World.Gates)
                        if ((string)candidateGate["to"] == "haven") { gate = candidateGate; break; }
                    Require(gate != null, "missing-reconnect-haven-gate");
                    route.AddRange(NativeSectorSmoke.PlanWaypoints(g.Predictor.State.Position,
                        FlightState.Vector(gate["p"]), true));
                    Require(route.Count > 0, "empty-reconnect-gate-route");
                    Change(Phase.ReturnGate); return;
                }
                if (phase == Phase.ReturnGate)
                {
                    Require(Now - entered < GateLimit, "ordinary-reconnect-haven-gate-timeout");
                    Require(g != null && g.Session.Connected && g.Generation == reconnectGeneration
                        && g.Generation == g.Session.Generation && g.PilotId == pilot
                        && g.MiningSupported && g.Session.RequestedMinor == 7 && !g.Fatal
                        && (g.Sector == "hub" || g.Sector == "haven"),
                        "reconnect-return-generation-pilot-or-sector-changed");
                    if (g.Sector == "hub")
                    {
                        Require(g.MatchMid == reconnectHubMid && g.WorldEpoch == reconnectHubEpoch
                            && ReferenceEquals(g.World, reconnectHubWorld)
                            && g.Predictor.Spawn == reconnectHubSpawn && g.You == reconnectHubShip
                            && g.LocalAlive && !app.IsOverlayOpen
                            && g.TryMiningXP(out double hubXp) && hubXp > beforeXp
                            && Count(g.Station.Profile, "ferrite", out int hubCargo) && hubCargo > beforeCargo,
                            "reconnect-hub-scope-or-harvest-changed");
                    }
                    else Require(g.MatchMid >= 0 && g.MatchMid != reconnectHubMid
                        && g.WorldEpoch > reconnectHubEpoch && g.WorldEpoch != epoch,
                        "reconnect-haven-new-match-or-epoch-refused");
                    if (!app.FlightControlsReady || g.World == null || !g.World.Ready) return;
                }
                if (g == null || !g.Session.Connected || !app.FlightControlsReady || !g.World.Ready || app.IsOverlayOpen)
                { Require(Now - entered < ReadinessLimit(phase), "match-world-or-flight-not-ready"); return; }
                Require(!g.Fatal && g.MiningSupported && g.Session.RequestedMinor == 7 && g.LocalAlive
                    && !app.IsOverlayOpen, "not-negotiated-7-or-not-alive");
                Subscribe(g); Sample(g);
                if (phase == Phase.ReturnGate)
                {
                    if (g.Sector == "hub") return; // normal Host movement toward the accepted gate
                    if (reconnectHavenMid < 0)
                    {
                        // Game's accepted match replaces World and resets the input ACK.
                        Require(MiningSmokeAdmission.TryTake(g, out _),
                            "reconnect-haven-world-or-fit-refused");
                        reconnectHavenMid = g.MatchMid; reconnectHavenEpoch = g.WorldEpoch;
                        reconnectHavenSpawn = g.Predictor.Spawn; reconnectHavenShip = g.You;
                    }
                    Require(ReconnectHavenCurrent(g), "reconnect-haven-scope-or-harvest-refused");
                    if (reconnectHavenSent == 0 && g.Predictor.Sequence > 0)
                        reconnectHavenSent = g.Predictor.Sequence;
                    if (!NewHavenInputAck(g.Predictor, reconnectHavenSpawn, reconnectHavenSent)) return;
                    Capture("reconnect"); Finish(true, "accepted-ferrite-vx-profile-cg-ack-reconnect"); return;
                }
                if (phase == Phase.Hub)
                {
                    Require(g.Sector == "hub" && MiningSmokeAdmission.TryTake(g, out _)
                        && !g.FishingScopeCurrent() && !app.MiningToolModeForSmoke
                        && !string.IsNullOrEmpty(g.PilotId), "original-hub-mining-not-admitted");
                    pilot = g.PilotId; hubMid = g.MatchMid;
                    JObject gate = null;
                    foreach (JObject candidateGate in g.World.Gates)
                        if ((string)candidateGate["to"] == "haven") { gate = candidateGate; break; }
                    Require(gate != null, "missing-accepted-haven-gate");
                    route.AddRange(NativeSectorSmoke.PlanWaypoints(g.Predictor.State.Position,
                        FlightState.Vector(gate["p"]), true));
                    Require(route.Count > 0, "empty-gate-route");
                    Capture("hub-admission"); Change(Phase.Gate); return;
                }
                if (phase == Phase.Gate)
                {
                    Require(Now - entered < GateLimit, "ordinary-haven-gate-timeout");
                    if (g.Sector == "hub") { Require(g.MatchMid == hubMid, "hub-mid-changed"); return; }
                    Require(g.Sector == "haven" && g.PilotId == pilot && g.MatchMid != hubMid
                        && MiningSmokeAdmission.TryTake(g, out _), "haven-arrival-fit-or-world-refused");
                    mid = g.MatchMid; generation = g.Generation; epoch = g.WorldEpoch;
                    ship = g.You; spawn = g.Predictor.Spawn;
                    Require(g.TryMiningXP(out beforeXp) && Count(g.Station.Profile, "ferrite", out beforeCargo),
                        "accepted-mining-xp-or-cargo-unknown");
                    // Gate acceptance already verified mining scope/full publication.
                    // Anchor the cheap lease before braking down to an immutable start.
                    planningGame = g; planningWorld = g.World;
                    planningFitRevision = g.Fitted.AcceptedFitRevision;
                    planningProfileRevision = g.Station.Revision;
                    Capture("haven-arrival"); Change(Phase.Select); return;
                }
                Require(phase == Phase.Select
                    ? PlanningLease(g) && (approachPlan == null || approachPlan.Current(g.World,
                        g.Predictor.State.Position, g.Predictor.State.Radius))
                    : SameHaven(g), "haven-world-life-fit-or-generation-changed");
                if (phase == Phase.Select)
                {
                    // 240 attempts / 24 per field remain unchanged; one original ray per
                    // render call. A slower software-renderer now has time for that work.
                    Require(Now - entered < 65, "bounded-ferrite-selection-timeout");
                    var progress = FindApproach(g, out var found);
                    Require(progress != NativeMiningApproachPlanner.Progress.Refused,
                        "no-natural-safe-reachable-ferrite-cell");
                    Require(progress != NativeMiningApproachPlanner.Progress.Stale,
                        "stale-haven-planning-lease");
                    if (progress == NativeMiningApproachPlanner.Progress.Searching) return;
                    stand = found.Stand; cell = found.Cell;
                    fieldId = found.FieldId; ordinal = found.Ordinal;
                    approachPlan = null;
                    Capture("fresh-ferrite-cell"); Change(Phase.Approach); return;
                }
                if (phase == Phase.Approach)
                {
                    Require(Now - entered < 145, "natural-ferrite-approach-timeout");
                    if ((g.Predictor.State.Position - stand).Length > 8
                        || g.Predictor.State.Velocity.Length > 2.5) return;
                    Require(g.World.Edits.TryGetField(fieldId, out var field) && !field.IsRemoved(ordinal),
                        "approached-ferrite-cell-retired");
                    Capture("stand-off"); Change(Phase.Aim); return;
                }
                if (phase == Phase.Aim)
                {
                    Require(Now - entered < 23, "source-nose-aim-timeout");
                    V3 from = g.Predictor.State.Position;
                    V3 dir = cell - from;
                    Require(dir.Length > 1, "cell-collision-refusal");
                    V3 nose = g.Predictor.State.Rotation.Rotate(new V3(0, 0, -1));
                    if (nose.Dot(dir / dir.Length) < .9995 || g.Predictor.State.Velocity.Length > 2.5) return;
                    var ray = ProposedMiningRay.Evaluate(g.World, from, nose, 170);
                    latestAimRay = NoseRayFacts(g, from, nose, dir / dir.Length, ray);
                    // Dot >= .9995 only measures angular proximity to a point. The
                    // original DDA/near ray may still select an earlier neighbor; keep
                    // turning through ordinary Host axes until THIS nose ray selects the
                    // exact live source ordinal. Never fire on a planner/stale hit.
                    if (!SourceFerriteHit(ray)) { aimRayMismatches++; return; }
                    Capture("aligned-candidate"); Queue(true); Change(Phase.Hold); return;
                }
                if (phase == Phase.Hold)
                {
                    Require(Now - entered < 16, "no-accepted-ferrite-edit-and-cargo-within-16s");
                    Require(app.MiningToolModeForSmoke, "haven-default-mining-tool-mode-lost");
                    if (Now - entered < .15) return; // ordinary queued mouse update precedes next Host step
                    Require(app.LastCommand.MiningTool && app.LastCommand.FirePrimary
                        && (app.LastCommand.Flags & 35) == 33 && !app.LastCommand.FishingTool,
                        "host-not-sampling-normal-mining-tool32-primary");
                    if (firingSequence == 0) firingSequence = g.Predictor.Sequence;
                    beam |= app.MiningViewForSmoke?.BeamRendererEnabledForSmoke == true;
                    candidate |= app.MiningViewForSmoke?.FerriteCandidateForSmoke == true;
                    if (Count(g.Station.Profile, "ferrite", out int count) && count > beforeCargo) inventory = true;
                    if (g.TryMiningXP(out double xp) && xp > beforeXp) xpChanged = true;
                    if (!edited || !inventory || g.Predictor.LastAck < firingSequence) return;
                    harvestAckObserved = firingSequence > 0; // Historical admitted harvest ACK, before reconnect resets sequence.
                    Queue(false); Capture("received-vx-cg-ack"); Change(Phase.Receipt); return;
                }
                if (phase == Phase.Receipt)
                {
                    Require(Now - entered < 8, "release-or-render-confirmation-timeout");
                    if (Now - entered < .3) return;
                    Require(!app.LastCommand.FirePrimary && !app.LastCommand.MiningTool
                        && (app.LastCommand.Flags & 35) == 0,
                        "mouse-release-still-sent-tool-or-weapon");
                    // Candidate/beam are presentation observations; they do not substitute for vx/cg.
                    Require(beam && candidate, "mining-beam-or-candidate-render-not-observed");
                    Capture("tool-released"); Change(Phase.Reconnect); app.ReconnectForMiningSmoke(); return;
                }
            }
            catch (Exception ex) { Finish(false, ex is InvalidOperationException ? ex.Message : "observer-" + ex.GetType().Name); }
        }
        void Finish(bool success, string reason)
        {
            if (done) return;
            done = true; passed = success && errors == 0; failure = reason;
            latestScopeFacts = ObservedScopeFacts(app?.CurrentGame);
            try
            {
                if (!string.IsNullOrEmpty(captureDir))
                {
                    Directory.CreateDirectory(captureDir);
                    File.WriteAllText(Path.Combine(captureDir, "native-mining-smoke.json"), new JObject {
                        ["passed"] = passed, ["reasonCode"] = reason, ["seconds"] = Now - started,
                        ["checks"] = checks, ["samples"] = samples, ["screenshots"] = captures,
                        ["lastScopeFacts"] = latestScopeFacts,
                        ["negotiatedMinor"] = app.CurrentGame?.MiningSupported == true
                            && app.CurrentGame?.Session.RequestedMinor == 7 ? (int?)7 : null,
                        ["hubAdmittedNotFishingScope"] = hubMid >= 0,
                        ["originalHavenReached"] = mid >= 0 && mid != hubMid,
                        ["sourceFieldId"] = fieldId, ["sourceOrdinal"] = ordinal,
                        ["lastNoseRay"] = latestAimRay, ["aimRayMismatches"] = aimRayMismatches,
                        ["authoritativeVxObserved"] = edited, ["authoritativeVrObserved"] = vrSeen,
                        ["acceptedFerriteCargoIncrease"] = inventory,
                        ["acceptedMiningXpIncrease"] = xpChanged, ["currentAckObserved"] = harvestAckObserved, // Backward-compatible harvest witness, NOT new-generation ACK.
                        ["harvestAckObservedBeforeReconnect"] = harvestAckObserved,
                        ["reconnectHubMid"] = reconnectHubMid,
                        ["reconnectHavenMid"] = reconnectHavenMid,
                        ["reconnectHavenEpoch"] = reconnectHavenEpoch,
                        ["reconnectHavenFirstSent"] = reconnectHavenSent,
                        ["reconnectAckObserved"] = success && reconnectHavenMid >= 0
                            && ReconnectHavenCurrent(app.CurrentGame)
                            && NewHavenInputAck(app.CurrentGame?.Predictor, reconnectHavenSpawn, reconnectHavenSent),
                        ["beamRendererEnabled"] = beam, ["advisoryFerriteCandidate"] = candidate,
                        ["samePilotReconnect"] = success, ["unityErrorCount"] = errors,
                        ["actualScreenshotVisualApproval"] = false, ["physicalInputTested"] = false,
                        ["unity"] = Application.unityVersion }.ToString());
                }
            }
            catch (Exception) { passed = false; Debug.LogError("mining smoke evidence write refused"); }
            if (subscribed != null) { subscribed.VoxelChanged -= OnVoxel; subscribed = null; }
            Cleanup();
            Debug.Log("QUB3 native mining smoke " + (passed ? "PASS scoped" : "REFUSED") + " " + failure);
            Invoke(nameof(Quit), .8f);
        }
        void Quit()
        {
            Application.logMessageReceived -= OnLog;
            if (!Application.isEditor) Application.Quit(passed && errors == 0 ? 0 : 1);
            else if (!passed || errors != 0) Debug.LogError("Mining smoke refused");
        }
        void Cleanup()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (pad != null && pad.added) InputSystem.RemoveDevice(pad);
            if (oldKeyboard != null && oldKeyboard.added) oldKeyboard.MakeCurrent();
            if (oldMouse != null && oldMouse.added) oldMouse.MakeCurrent();
            if (oldPad != null && oldPad.added) oldPad.MakeCurrent();
            if (backgroundChanged) InputSystem.settings.backgroundBehavior = oldBackground;
        }
        void OnDestroy() { Application.logMessageReceived -= OnLog;
            if (subscribed != null) subscribed.VoxelChanged -= OnVoxel;
            if (!done) Cleanup(); }
    }
}
#endif
