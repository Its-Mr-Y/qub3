#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Qub3.UnityClient
{
    // Local development acceptance. Approach uses ordinary flight commands, gear uses virtual keyboard events.
    // No teleport, server test hook, live connection, account mutation or forced docking state.
    public sealed class NativeDockingSmoke : MonoBehaviour
    {
        NativeApp app;
        Keyboard keyboard;
        double started,
            nextGearPress,
            secured = -1,
            liftedY,
            distance,
            maxDockHeightError;
        bool Soak => Array.IndexOf(Environment.GetCommandLineArgs(), "--native-docking-soak") >= 0;
        int phase,
            generation,
            errors;
        string pilot;
        bool complete;
        V3 initial;
        int approachDisc = -1;

        // The Hub now moves all six landing discs. Pick one on approach and follow
        // its published orbit; still require ordinary inputs and server confirmation.
        V3 ApproachTarget(V3 position)
        {
            double time = CockpitDockGuidance.HubClockSeconds;
            if (approachDisc < 0)
            {
                double best = double.PositiveInfinity;
                for (int i = 0; i < CockpitDockGuidance.DiscCount; i++)
                {
                    CockpitDockGuidance.DiscPosition(i, time, out double x, out double y, out double z);
                    double distanceToDisc = (new V3(x, y, z) - position).Length;
                    if (distanceToDisc >= best) continue;
                    best = distanceToDisc;
                    approachDisc = i;
                }
            }
            CockpitDockGuidance.DiscPosition(approachDisc, time, out double dx, out double dy, out double dz);
            return new V3(dx, dy + 20, dz);
        }
        string Dir =>
            Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
            ?? Path.Combine(Application.persistentDataPath, "docking-acceptance");

        void Awake()
        {
            app = GetComponent<NativeApp>();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>("QUB3DockingKeyboard");
            keyboard.MakeCurrent();
            started = Time.realtimeSinceStartupAsDouble;
            Directory.CreateDirectory(Dir);
            Application.logMessageReceived += Log;
        }

        // Station actions need IMGUI passes; record whether this desktop delivers them at all.
        int guiLayouts, guiRepaints;
        void OnGUI()
        {
            if (Event.current.type == EventType.Layout) guiLayouts++;
            else if (Event.current.type == EventType.Repaint) guiRepaints++;
        }

        public Command Drive(Command input)
        {
            input.Throttle = input.Yaw = input.Pitch = input.Roll = input.Strafe = input.Lift = 0;
            input.Brake = input.Boost = input.EngineOff = false;
            if (phase != 0 || pilot == null)
                return input;
            var state = app.CurrentGame.Predictor.State;
            V3 velocity = (ApproachTarget(state.Position) - state.Position) * .5;
            if (velocity.Length > 45)
                velocity *= 45 / velocity.Length;
            var q = state.Rotation;
            velocity = new Q4(-q.X, -q.Y, -q.Z, q.W).Rotate(velocity);
            input.Strafe = Math.Max(-1, Math.Min(1, velocity.X / (state.Speed * .7)));
            input.Lift = Math.Max(-1, Math.Min(1, velocity.Y / (state.Speed * .7)));
            input.Throttle = Math.Max(-.45, Math.Min(1, -velocity.Z / state.Speed));
            return input;
        }

        void Update()
        {
            if (complete)
                return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now - started > (Soak ? 390 : 150))
            {
                Finish(false, "timed out in phase " + phase);
                return;
            }
            keyboard.MakeCurrent();
            var game = app.CurrentGame;
            if (game == null)
                return;
            if (game.Fatal)
            {
                Finish(false, game.Note);
                return;
            }
            if (!game.Playing)
                return;
            if (pilot == null)
            {
                pilot = game.PilotId;
                generation = game.Session.Generation;
                initial = game.Predictor.State.Position;
                if (!game.DockingSupported)
                {
                    Finish(false, "protocol 1.1 docking required");
                    return;
                }
            }
            if (phase < 3 && game.Session.Generation != generation)
            {
                Finish(false, "unexpected reconnect before takeoff");
                return;
            }
            distance = Math.Max(distance, (game.Predictor.State.Position - initial).Length);
            // N is the default gear binding. G is party invite, which the social panel consumes in the
            // Hub when all features are on, so the gear never moved.
            // The host ignores gear until flight controls are ready (the sector loading screen
            // is still up on the first Playing frames), so press until the command shows it down.
            if (phase == 0 && now >= nextGearPress && app.FlightControlsReady && !app.LastCommand.GearDown)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.N));
                nextGearPress = now + 1;
            }
            else
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            var state = game.Predictor.State;
            double heightError = double.PositiveInfinity;
            if (state.Parked && state.DockDiscIndex >= 0)
            {
                CockpitDockGuidance.DiscPosition(state.DockDiscIndex, CockpitDockGuidance.HubClockSeconds,
                    out _, out double deckY, out _);
                heightError = Math.Abs(state.Position.Y - deckY - state.LandingHeight);
            }
            if (
                phase == 0
                && game.Docked
                && game.ServerParked
                && heightError < .4
                && Math.Abs(state.Velocity.Y) < .5
            )
            {
                phase = 1;
                secured = now;
            }
            if (phase == 1 && now - secured > 1.5)
                maxDockHeightError = Math.Max(maxDockHeightError, heightError);
            var services = GetComponent<NativeStationSmoke>();
            if (phase == 1 && services != null && !services.Tick())
            {
                if (services.Failed)
                    Finish(false, "station smoke: " + services.Failure);
                return;
            }
            if (
                phase == 1
                && now - secured > (Soak ? 301.5 : 1.5)
                && heightError < .4
            )
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "native-docked.png"));
                File.WriteAllText(
                    Path.Combine(Dir, "docked-state.json"),
                    new JObject
                    {
                        ["serverConfirmed"] = game.Docked,
                        ["position"] = new JArray(state.Position.Array()),
                        ["landingHeight"] = state.LandingHeight,
                        ["gearDown"] = state.GearDown,
                        ["parked"] = state.Parked,
                        ["correctionMeters"] = game.Predictor.Correction,
                    }.ToString()
                );
                liftedY = state.Position.Y;
                phase = 2;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.N));
            }
            if (
                phase == 2
                && !game.ConfirmedDock
                && !game.ServerParked
                && !game.ServerGearDown
                && !state.Parked
                && !state.GearDown
                && state.Position.Y > liftedY + 7
            )
            {
                phase = 3;
                ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "native-takeoff.png"));
                game.Reconnect();
            }
            if (phase == 3 && game.Session.Generation > generation && game.Playing)
            {
                phase = 4;
                Finish(
                    game.PilotId == pilot
                        && distance > 100
                        && !game.Docked
                        && (services == null || services.VerifyReconnect()),
                    "real-input approach / virtual N docking and takeoff / same-pilot reconnect"
                );
            }
        }

        void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                errors++;
        }

        void Finish(bool ok, string reason)
        {
            if (complete)
                return;
            complete = true;
            ok &= errors == 0;
            var game = app.CurrentGame;
            ScreenCapture.CaptureScreenshot(
                Path.Combine(Dir, ok ? "native-final.png" : "native-failure.png")
            );
            File.WriteAllText(
                Path.Combine(Dir, "native-docking-smoke.json"),
                new JObject
                {
                    ["passed"] = ok,
                    ["initialGeneration"] = generation,
                    ["finalGeneration"] = game?.Session.Generation,
                    ["lastAck"] = game?.Predictor.LastAck,
                    ["sequence"] = game?.Predictor.Sequence,
                    ["pendingInputs"] = game?.Predictor.Pending.Count,
                    ["transportStatus"] = game?.Session.Status,
                    ["reason"] = reason,
                    ["phase"] = phase,
                    ["distanceMeters"] = distance,
                    ["elapsedSeconds"] = Time.realtimeSinceStartupAsDouble - started,
                    ["renderingErrors"] = errors,
                    ["unity"] = Application.unityVersion,
                    ["platform"] = Application.platform.ToString(),
                    ["graphics"] = SystemInfo.graphicsDeviceName,
                    ["physicalInputTested"] = false,
                    ["dockedSoakSecondsRequested"] = Soak ? 300 : 0,
                    ["maxSettledDockHeightErrorMeters"] = maxDockHeightError,
                    ["finalPosition"] = game == null ? null : new JArray(game.Predictor.State.Position.Array()),
                    ["finalSpeed"] = game?.Predictor.State.Velocity.Length,
                    ["commandGearDown"] = app.LastCommand.GearDown,
                    ["stateGearDown"] = game?.Predictor.State.GearDown,
                    ["stateParked"] = game?.Predictor.State.Parked,
                    ["serverGearDown"] = game?.ServerGearDown,
                    ["serverParked"] = game?.ServerParked,
                    ["docked"] = game?.Docked,
                    ["flightControlsReady"] = app.FlightControlsReady,
                    ["commandThrottle"] = app.LastCommand.Throttle,
                    ["commandStrafe"] = app.LastCommand.Strafe,
                    ["commandLift"] = app.LastCommand.Lift,
                    ["commandBrake"] = app.LastCommand.Brake,
                    ["guiLayoutPasses"] = guiLayouts,
                    ["guiRepaintPasses"] = guiRepaints,
                    ["frames"] = Time.frameCount,
                    ["approachInput"] = "normal native flight commands",
                    ["gearInput"] = "virtual keyboard N",
                }.ToString()
            );
            Debug.Log("QUB3 native docking smoke " + (ok ? "PASS" : "FAIL") + ": " + reason);
            exitCode = ok ? 0 : 1;
            Invoke(nameof(Quit), .75f);
        }

        int exitCode;

        void Quit()
        {
            Application.Quit(exitCode);
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= Log;
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
        }
    }
}
#endif
