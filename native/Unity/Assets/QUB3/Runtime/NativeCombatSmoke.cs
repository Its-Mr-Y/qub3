#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // Disposable loopback/player fixture ONLY. No transport, predicted-frame, damage, or world writes.
    // All fire intent comes from queued virtual InputSystem events and the unmodified host fire sampler.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeCombatSmoke : MonoBehaviour
    {
        enum Stage
        {
            Ready,
            Input,
            InputAck,
            Travel,
            Primary,
            Secondary,
            ShotAck,
            Reconnect,
            Complete,
        }

        const double Timeout = 260;
        static readonly string[] Inputs =
        {
            "neutral",
            "mouse0-held",
            "mouse0-release",
            "mouse2-held",
            "mouse2-release",
            "rt-below-035",
            "rt-above-035",
            "rt-release",
            "lt-below-035",
            "lt-above-035",
            "lt-release",
            "menu-open-same-frame",
            "menu-held",
            "menu-close-same-frame",
            "menu-release",
        };

        // Per row: primary, secondary; menu rows are expected neutral despite held Mouse0.
        static readonly bool[] Primary =
        {
            false,
            true,
            false,
            false,
            false,
            false,
            true,
            false,
            false,
            false,
            false,
            false,
            false,
            false,
            false,
        };
        static readonly bool[] Secondary =
        {
            false,
            false,
            false,
            true,
            false,
            false,
            false,
            false,
            false,
            true,
            false,
            false,
            false,
            false,
            false,
        };
        NativeApp app;
        Keyboard keyboard,
            oldKeyboard;
        Mouse mouse,
            oldMouse;
        Gamepad pad,
            oldPad;
        InputSettings.BackgroundBehavior oldBackground;
        bool backgroundChanged,
            finished,
            connectedOnce,
            ownBeam,
            ownBolt,
            reportPassed;
        int inputIndex,
            frames,
            generation,
            startingMid,
            driftMid,
            ownShip,
            spawn,
            errorCount;
        int waypoint;
        long startAck,
            inputSeq,
            shotSeq;
        double began,
            stageAt,
            lastSample,
            traveled;
        Stage stage = Stage.Ready;
        string pilot,
            reason;
        V3 lastPosition;
        bool lastPositionValid;
        readonly List<V3> route = new List<V3>();
        readonly JArray checks = new JArray(),
            samples = new JArray(),
            evidence = new JArray(),
            screenshots = new JArray();
        readonly List<string> errors = new List<string>();
        string Dir => Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
        double Now => Time.realtimeSinceStartupAsDouble;

        void Awake()
        {
            app = GetComponent<NativeApp>();
            began = stageAt = Now;
            Application.logMessageReceived += OnLog;
            try
            {
                Require(app != null && app.SmokeMode, "explicit development smoke mode required");
                Require(
                    !string.IsNullOrEmpty(Dir),
                    "QUB3_NATIVE_CAPTURE_DIR required for evidence"
                );
                oldBackground = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings
                    .BackgroundBehavior
                    .IgnoreFocus;
                backgroundChanged = true;
                oldKeyboard = Keyboard.current;
                oldMouse = Mouse.current;
                oldPad = Gamepad.current;
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3CombatKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("QUB3CombatMouse");
                pad = InputSystem.AddDevice<Gamepad>("QUB3CombatGamepad");
                Current();
            }
            catch (Exception ex)
            {
                Finish(false, "setup: " + ex.Message);
            }
        }

        static void Require(bool ok, string message)
        {
            if (!ok)
                throw new InvalidOperationException(message);
        }

        void Current()
        {
            if (keyboard != null && keyboard.added)
                keyboard.MakeCurrent();
            if (mouse != null && mouse.added)
                mouse.MakeCurrent();
            if (pad != null && pad.added)
                pad.MakeCurrent();
        }

        void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Assert && type != LogType.Exception)
                return;
            errorCount++;
            if (errors.Count < 8)
                errors.Add(type + ": " + (msg.Length > 250 ? msg.Substring(0, 250) : msg));
        }

        void SetStage(Stage next)
        {
            stage = next;
            stageAt = Now;
            evidence.Add(
                new JObject
                {
                    ["stage"] = next.ToString(),
                    ["seconds"] = Now - began,
                    ["sector"] = app.CurrentGame?.Sector,
                    ["mid"] = app.CurrentGame?.MatchMid,
                }
            );
        }

        void Queue(int index)
        {
            Current();
            var keys =
                (index == 11 || index == 13) ? new KeyboardState(Key.Escape) : new KeyboardState();
            var pointer = new MouseState
            {
                position = new Vector2(Screen.width / 2f, Screen.height / 2f),
            };
            // Holding a button across consecutive queued phases is intentional for the menu gate.
            if (index == 1 || index >= 11 && index <= 13)
                pointer = pointer.WithButton(MouseButton.Left);
            if (index == 3)
                pointer = pointer.WithButton(MouseButton.Right);
            var buttons = new GamepadState();
            if (index == 5 || index == 8)
            {
                if (index == 5)
                    buttons.rightTrigger = .34f;
                else
                    buttons.leftTrigger = .34f;
            }
            if (index == 6)
                buttons.rightTrigger = .36f;
            if (index == 9)
                buttons.leftTrigger = .36f;
            InputSystem.QueueStateEvent(keyboard, keys);
            InputSystem.QueueStateEvent(mouse, pointer);
            InputSystem.QueueStateEvent(pad, buttons);
        }

        void Fire(bool primary, bool secondary)
        {
            Current();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.QueueStateEvent(pad, new GamepadState());
            var state = new MouseState
            {
                position = new Vector2(Screen.width / 2f, Screen.height / 2f),
            };
            if (primary)
                state = state.WithButton(MouseButton.Left);
            if (secondary)
                state = state.WithButton(MouseButton.Right);
            InputSystem.QueueStateEvent(mouse, state);
        }

        void CheckCommand(bool primary, bool secondary, string label, Game game)
        {
            var c = app.LastCommand;
            Require(
                c.FirePrimary == primary && c.FireSecondary == secondary,
                label + ": host fire bits differ from queued buttons"
            );
            var nose = CombatAim.Nose(game.Predictor.State.Rotation);
            Require(
                (c.FireAimPrimary - nose).Length < .002
                    && (c.FireAimSecondary - nose).Length < .002,
                label + ": fire aim not predictor nose"
            );
            Require(
                c.FireTimeMs > 0 && !double.IsNaN(c.FireTimeMs) && !double.IsInfinity(c.FireTimeMs),
                label + ": invalid server-aligned fire clock"
            );
        }

        void LateUpdate()
        {
            if (finished)
                return;
            try
            {
                if (Now - began > Timeout)
                    throw new TimeoutException("260s overall: " + stage);
                if (stage == Stage.Ready && Now - stageAt > 70)
                    throw new TimeoutException("70s sign-in / Hub presentation readiness");
                Require(
                    errorCount == 0,
                    "Unity error/exception: " + (errors.Count > 0 ? errors[0] : "unknown")
                );
                var game = app.CurrentGame;
                if (game == null)
                    return; // bounded sign-in
                Require(!game.Fatal, "fatal game: " + game.Note);
                // Host constructs Game before its asynchronous WebSocket connect completes.
                if (stage == Stage.Ready && !game.Session.Connected)
                {
                    Require(Now - began < 70, "initial connection timeout");
                    return;
                }
                Require(
                    game.Session.Connected || stage == Stage.Reconnect,
                    "unexpected disconnect"
                );
                if (stage == Stage.Reconnect)
                {
                    ObserveReconnect(game);
                    return;
                }
                if (!app.FlightControlsReady || !game.World.Ready || !app.View.VisualReady)
                    return;
                Require(
                    game.CombatFireSupported && game.SectorTravelSupported,
                    "actual negotiated 1.4 combat-fire + sector-travel required"
                );
                Require(game.PilotId == pilot || stage == Stage.Ready, "pilot identity changed");
                Require(
                    game.LocalAlive && game.Death.HasShip && !game.Death.Show,
                    "server killed the pilot; death requires a separately evidenced test"
                );
                if (stage == Stage.Ready)
                {
                    Require(game.Sector == "hub", "fresh disposable pilot must start in Hub");
                    Require(!app.IsOverlayOpen, "flight overlay open before input checks");
                    Require(Screen.width > 0 && Screen.height > 0, "missing viewport");
                    pilot = game.PilotId;
                    Require(!string.IsNullOrEmpty(pilot), "missing pilot ID");
                    ownShip = game.You;
                    generation = game.Session.Generation;
                    startingMid = game.MatchMid;
                    spawn = game.Predictor.Spawn;
                    startAck = game.Predictor.LastAck;
                    SetStage(Stage.Input);
                    Queue(0);
                    return;
                }
                if (stage == Stage.Input || stage == Stage.InputAck)
                    Require(
                        game.Session.Generation == generation
                            && game.MatchMid == startingMid
                            && game.You == ownShip
                            && game.Predictor.Spawn == spawn,
                        "input identity changed"
                    );
                if (stage == Stage.Input)
                {
                    ObserveInput(game);
                    return;
                }
                if (stage == Stage.InputAck)
                {
                    Require(Now - stageAt < 20, "input ACK timeout");
                    if (game.Predictor.LastAck < inputSeq)
                        return;
                    checks.Add("input-commands-server-acknowledged");
                    Require(
                        game.Sector == "hub" && !app.IsOverlayOpen,
                        "input ended outside flight-ready Hub"
                    );
                    BeginTravel(game);
                    return;
                }
                if (stage == Stage.Travel)
                {
                    ObserveTravel(game);
                    return;
                }
                Require(
                    game.Sector == "drift"
                        && game.MatchMid == driftMid
                        && game.You == ownShip
                        && game.PilotId == pilot
                        && game.Session.Generation == generation,
                    "combat match identity changed without a normal reconnect"
                );
                if (stage == Stage.Primary || stage == Stage.Secondary)
                {
                    ObserveShots(game);
                    return;
                }
                if (stage == Stage.ShotAck)
                {
                    Require(Now - stageAt < 20, "combat commands did not reach server ACK");
                    if (game.Predictor.LastAck < shotSeq)
                        return;
                    Require(ownBeam && ownBolt, "missing actual own combat receive events");
                    checks.Add("both-fire-commands-server-acknowledged");
                    Fire(false, false);
                    SetStage(Stage.Reconnect);
                    game.Reconnect(); // existing same-account ordinary socket recovery, not a respawn
                }
            }
            catch (Exception ex)
            {
                Finish(false, ex.GetType().Name + ": " + ex.Message);
            }
        }

        void ObserveInput(Game game)
        {
            Current();
            // NativeApp.Update (-100) consumes events on the NEXT InputSystem update.
            // Opening and CLOSING must be inspected on that exact host frame: after closing,
            // held Mouse0 becomes eligible again on later frames (as it should).
            // All steady states get three player frames to settle, never a queued state.
            int wait = inputIndex == 11 || inputIndex == 13 ? 1 : 3;
            if (++frames < wait)
                return;
            string name = Inputs[inputIndex];
            CheckCommand(Primary[inputIndex], Secondary[inputIndex], name, game);
            if (inputIndex == 11 || inputIndex == 12)
                Require(app.IsOverlayOpen, name + ": same-frame/held/closing menu must own fire");
            else
                Require(!app.IsOverlayOpen, name + ": unexpected overlay");
            checks.Add(name);
            inputIndex++;
            frames = 0;
            if (inputIndex == Inputs.Length)
            {
                inputSeq = game.Predictor.Sequence;
                Require(inputSeq > startAck, "host emitted no predicted input sequence");
                SetStage(Stage.InputAck);
                Fire(false, false);
            }
            else
                Queue(inputIndex);
        }

        void BeginTravel(Game game)
        {
            JObject gate = null;
            foreach (JObject candidate in game.World.Gates)
                if ((string)candidate["to"] == "drift")
                {
                    gate = candidate;
                    break;
                }
            Require(gate != null, "authoritative Hub lacks Drift gate");
            var location = FlightState.Vector(gate["p"]);
            route.Clear();
            route.AddRange(
                NativeSectorSmoke.PlanWaypoints(game.Predictor.State.Position, location, true)
            );
            waypoint = 0;
            evidence.Add(
                new JObject { ["gate"] = new JArray(location.Array()), ["waypoints"] = route.Count }
            );
            SetStage(Stage.Travel);
        }

        void ObserveTravel(Game game)
        {
            Require(Now - stageAt < 155, "normal Hub-to-Drift gate route timed out");
            if (game.Sector != "drift")
            {
                Require(game.Sector == "hub", "unexpected route sector " + game.Sector);
                if (game.MatchMid == startingMid)
                    Sample(game);
                return;
            }
            Require(
                game.MatchMid != startingMid && game.PilotId == pilot && game.You > 0,
                "Drift did not create a new authoritative match"
            );
            generation = game.Session.Generation;
            ownShip = game.You;
            spawn = game.Predictor.Spawn;
            driftMid = game.MatchMid;
            lastPositionValid = false; // The gate switched worlds; not flown distance.
            Require(
                game.Ships.TryGetValue(ownShip, out var own) && own.Loadout != null,
                "missing authoritative own loadout"
            );
            Require(
                CombatPresentation.WeaponOf(own.Loadout, 0, out var primary)
                    && primary == CombatWeapon.Laser
                    && CombatPresentation.WeaponOf(own.Loadout, 1, out var secondary)
                    && secondary == CombatWeapon.Kinetic,
                "fixture must preboot seed real owned laser/kinetic loadout (not default laser/laser)"
            );
            Require(
                game.Combat.OwnBeamEvents == 0 && game.Combat.OwnBoltEvents == 0,
                "new match retained own combat events"
            );
            checks.Add("ordinary-gate-to-drift-real-loadout");
            Capture("drift-arrived");
            Fire(true, false);
            SetStage(Stage.Primary);
        }

        void ObserveShots(Game game)
        {
            // Fire input is queued, never assigned on a Command by this smoke.
            if (Now - stageAt < .15)
                return;
            bool primary = stage == Stage.Primary;
            CheckCommand(primary, !primary, primary ? "drift-laser" : "drift-kinetic", game);
            if (primary && game.Combat.OwnBeamEvents > 0 && !ownBeam)
            {
                ownBeam = true;
                Require(
                    game.Combat.BeamCount > 0 && game.Combat.DroppedBeams == 0,
                    "own server bz accepted but beam pool missing/dropped"
                );
                checks.Add("server-own-bz-slot0");
                Capture("own-bz-laser");
            }
            if (!primary && game.Combat.OwnBoltEvents > 0 && !ownBolt)
            {
                ownBolt = true;
                Require(
                    game.Combat.BoltCount > 0 && game.Combat.DroppedBolts == 0,
                    "own server f accepted but bolt pool missing/dropped"
                );
                checks.Add("server-own-f-slot1");
                Capture("own-f-kinetic");
            }
            Sample(game);
            Require(
                Now - stageAt < 12,
                primary ? "no actual own laser bz received" : "no actual own kinetic f received"
            );
            // Hold for at least .6 seconds to allow independent Node cooldown and ordinary ACK.
            if (Now - stageAt < .6 || (primary ? !ownBeam : !ownBolt))
                return;
            if (primary)
            {
                Fire(false, true);
                SetStage(Stage.Secondary);
            }
            else
            {
                shotSeq = game.Predictor.Sequence;
                Require(shotSeq > inputSeq, "no fire commands advanced sequence");
                Fire(false, false);
                SetStage(Stage.ShotAck);
            }
        }

        void ObserveReconnect(Game game)
        {
            Require(Now - stageAt < 35, "normal same-pilot reconnect timed out");
            if (!app.FlightControlsReady || !game.World.Ready || !game.Session.Connected)
                return;
            Require(
                game.Session.Generation > generation
                    && game.PilotId == pilot
                    && game.Sector == "drift"
                    && game.LocalAlive,
                "ordinary recovery did not return same alive pilot to Drift"
            );
            Require(
                game.Combat.OwnBeamEvents == 0 && game.Combat.OwnBoltEvents == 0,
                "match/reconnect retained own combat presentation state"
            );
            // New NPC shots are legitimate after recovery; reject old timestamps, not new effects.
            for (int i = 0; i < game.Combat.BoltCount; i++)
                Require(
                    game.Combat.GetBolt(i).Born >= stageAt,
                    "pre-reconnect projectile survived"
                );
            for (int i = 0; i < game.Combat.BeamCount; i++)
                Require(game.Combat.GetBeam(i).Born >= stageAt, "pre-reconnect beam survived");
            connectedOnce = true;
            checks.Add("same-pilot-reconnect-cleared-combat-pools");
            Capture("reconnected-drift");
            Finish(
                true,
                "virtual mouse/trigger -> host fire -> ACK + own server bz/f -> normal Drift recovery"
            );
        }

        // Called ONLY from NativeApp before FireInput.Sample; sets ordinary movement axes, never fire bits.
        public Command Drive(Command input)
        {
            input.Throttle = input.Yaw = input.Pitch = input.Roll = input.Strafe = input.Lift = 0;
            input.Boost = input.EngineOff = input.GearDown = input.Stop = false;
            input.Brake = true;
            var game = app?.CurrentGame;
            if (
                stage != Stage.Travel
                || game == null
                || game.Sector != "hub"
                || game.MatchMid != startingMid
                || game.Session.Generation != generation
                || !app.FlightControlsReady
                || app.IsOverlayOpen
                || route.Count == 0
            )
                return input;
            while (
                waypoint < route.Count - 1
                && (game.Predictor.State.Position - route[waypoint]).Length < 85
            )
                waypoint++;
            return NativeSectorSmoke.Steer(input, game.Predictor.State, route[waypoint]);
        }

        void Sample(Game game)
        {
            V3 position = game.Predictor.State.Position;
            if (
                lastPositionValid
                && game.MatchMid == (stage == Stage.Travel ? startingMid : driftMid)
            )
                traveled += (position - lastPosition).Length;
            lastPositionValid = true;
            lastPosition = position;
            if (Now - lastSample < .5 || samples.Count >= 500)
                return;
            lastSample = Now;
            samples.Add(
                new JObject
                {
                    ["seconds"] = Now - began,
                    ["stage"] = stage.ToString(),
                    ["sector"] = game.Sector,
                    ["mid"] = game.MatchMid,
                    ["spawn"] = game.Predictor.Spawn,
                    ["p"] = new JArray(position.Array()),
                    ["speed"] = game.Predictor.State.Velocity.Length,
                    ["seq"] = game.Predictor.Sequence,
                    ["ack"] = game.Predictor.LastAck,
                    ["hp"] = game.Hp,
                    ["shield"] = game.Shield,
                    ["ownBz"] = game.Combat.OwnBeamEvents,
                    ["ownF"] = game.Combat.OwnBoltEvents,
                    ["beams"] = game.Combat.BeamCount,
                    ["bolts"] = game.Combat.BoltCount,
                    ["droppedBz"] = game.Combat.DroppedBeams,
                    ["droppedF"] = game.Combat.DroppedBolts,
                }
            );
        }

        void Capture(string label)
        {
            string name = "native-combat-" + label + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(Dir, name));
            screenshots.Add(name);
        }

        void Finish(bool ok, string message)
        {
            if (finished)
                return;
            finished = true;
            reason = message;
            ok &= errorCount == 0;
            try
            {
                if (!string.IsNullOrEmpty(Dir))
                {
                    Directory.CreateDirectory(Dir);
                    File.WriteAllText(
                        Path.Combine(Dir, "native-combat-smoke.json"),
                        new JObject
                        {
                            ["passed"] = ok,
                            ["reason"] = message,
                            ["stage"] = stage.ToString(),
                            ["seconds"] = Now - began,
                            ["checks"] = checks,
                            ["errors"] = new JArray(errors),
                            ["events"] = evidence,
                            ["samples"] = samples,
                            ["screenshots"] = screenshots,
                            ["pilot"] = pilot,
                            ["startMid"] = startingMid,
                            ["driftMid"] = driftMid,
                            ["startAck"] = startAck,
                            ["inputSequence"] = inputSeq,
                            ["shotSequence"] = shotSeq,
                            ["lastAck"] = app?.CurrentGame?.Predictor.LastAck,
                            ["ownBeam"] = ownBeam,
                            ["ownBolt"] = ownBolt,
                            ["reconnected"] = connectedOnce,
                            ["travelMeters"] = traveled,
                            ["physicalInputTested"] = false,
                            ["damageOrDeathTested"] = false,
                            ["serverTraceRequiredForRawInput"] = true,
                            ["unity"] = Application.unityVersion,
                        }.ToString()
                    );
                }
            }
            catch (Exception ex)
            {
                ok = false;
                Debug.LogError("combat smoke evidence write: " + ex.Message);
            }
            reportPassed = ok;
            Cleanup();
            Debug.Log("QUB3 native combat smoke " + (ok ? "PASS" : "FAIL") + ": " + message);
            // Screenshot writes finish after rendering. Capture deferred errors before player exit.
            Invoke(nameof(Quit), .75f);
        }

        void Quit()
        {
            int code = reportPassed && errorCount == 0 && connectedOnce ? 0 : 1;
            if (errorCount > 0 && !string.IsNullOrEmpty(Dir))
            {
                try
                {
                    string path = Path.Combine(Dir, "native-combat-smoke.json");
                    var report = JObject.Parse(File.ReadAllText(path));
                    report["passed"] = false;
                    report["errors"] = new JArray(errors);
                    File.WriteAllText(path, report.ToString());
                }
                catch (Exception ex)
                {
                    Debug.LogError("combat smoke final evidence write: " + ex.Message);
                }
            }
            Application.logMessageReceived -= OnLog;
            if (!Application.isEditor)
                Application.Quit(code);
            else if (code != 0)
                Debug.LogError("Native combat smoke failed");
        }

        void Cleanup()
        {
            if (keyboard != null && keyboard.added)
                InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added)
                InputSystem.RemoveDevice(mouse);
            if (pad != null && pad.added)
                InputSystem.RemoveDevice(pad);
            if (oldKeyboard != null && oldKeyboard.added)
                oldKeyboard.MakeCurrent();
            if (oldMouse != null && oldMouse.added)
                oldMouse.MakeCurrent();
            if (oldPad != null && oldPad.added)
                oldPad.MakeCurrent();
            if (backgroundChanged)
                InputSystem.settings.backgroundBehavior = oldBackground;
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= OnLog;
            if (!finished)
                Cleanup();
        }
    }
}
#endif
