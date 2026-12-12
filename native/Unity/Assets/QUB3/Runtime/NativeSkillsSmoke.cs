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
    // Development-only disposable Hub acceptance. Intent enters through InputSystem, not Game.Step.
    [DefaultExecutionOrder(1000)]
    public sealed class NativeSkillsSmoke : MonoBehaviour
    {
        const double Limit = 90;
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
            passed,
            reconnected,
            newScopeSeen,
            cockpitCapture;
        int errorsCount,
            phase,
            heldFrames,
            generation,
            mid,
            actor,
            spawn;
        long epoch,
            lastSkillSeq,
            acknowledgedSkillSeq,
            startingAck;
        string pilot,
            reason,
            acceptedHull,
            acceptedHullSkill;
        double began,
            phaseAt,
            reconnectAt;
        readonly bool[] accepted = new bool[3];
        readonly int[] observed = new int[3];
        readonly HashSet<long> seen = new HashSet<long>();
        long flightRequestSeq;
        JObject flightAtMask;
        bool flightPositive,
            flightPositiveBeforeAck,
            flightPositiveAfterAck;
        readonly JArray checks = new JArray(),
            masks = new JArray(),
            cards = new JArray(),
            acceptedCards = new JArray(),
            flightSamples = new JArray(),
            acceptedFit = new JArray();
        bool fitProfileAccepted;
        readonly List<string> errors = new List<string>();
        string Dir => Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR");
        double Now => Time.realtimeSinceStartupAsDouble;

        void Awake()
        {
            app = GetComponent<NativeApp>();
            began = phaseAt = Now;
            Application.logMessageReceived += OnLog;
            try
            {
                Need(app != null && app.SmokeMode, "explicit development smoke mode required");
                Need(!string.IsNullOrEmpty(Dir), "QUB3_NATIVE_CAPTURE_DIR required");
                cockpitCapture =
                    Array.IndexOf(Environment.GetCommandLineArgs(), "--native-skills-cockpit") >= 0;
                if (cockpitCapture)
                    gameObject.AddComponent<NativeCockpitAcceptance>();
                oldBackground = InputSystem.settings.backgroundBehavior;
                InputSystem.settings.backgroundBehavior = InputSettings
                    .BackgroundBehavior
                    .IgnoreFocus;
                backgroundChanged = true;
                oldKeyboard = Keyboard.current;
                oldMouse = Mouse.current;
                oldPad = Gamepad.current;
                keyboard = InputSystem.AddDevice<Keyboard>("QUB3SkillsKeyboard");
                mouse = InputSystem.AddDevice<Mouse>("QUB3SkillsMouse");
                pad = InputSystem.AddDevice<Gamepad>("QUB3SkillsGamepad");
                Current();
                Neutral();
            }
            catch (Exception ex)
            {
                Finish(false, "setup: " + ex.Message);
            }
        }

        static void Need(bool ok, string why)
        {
            if (!ok)
                throw new InvalidOperationException(why);
        }

        void BeginRecovery()
        {
            if (finished)
                return;
            app.ReconnectForSkillsSmoke();
            reconnectAt = Now;
            Next(8);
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

        void Queue(Key key)
        {
            Current();
            InputSystem.QueueStateEvent(
                keyboard,
                key == Key.None ? new KeyboardState() : new KeyboardState(key)
            );
            InputSystem.QueueStateEvent(
                mouse,
                new MouseState { position = new Vector2(Screen.width / 2f, Screen.height / 2f) }
            );
            InputSystem.QueueStateEvent(pad, new GamepadState());
        }

        void Neutral() => Queue(Key.None);

        void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Assert && type != LogType.Exception)
                return;
            errorsCount++;
            if (errors.Count < 8)
                errors.Add(type + ": " + (msg.Length > 250 ? msg.Substring(0, 250) : msg));
        }

        bool Ready(Game g) =>
            g != null
            && g.Session.Connected
            && g.Playing
            && g.World.Ready
            && app.FlightControlsReady
            && !app.IsOverlayOpen
            && g.LocalAlive
            && g.SkillRequestsSupported
            && g.Skills.HasCooldownMetadata
            && Known(g);

        static bool Known(Game g)
        {
            for (int i = 0; i < 3; i++)
                if (g.Skills.Get(i)?.Remaining == null)
                    return false;
            return true;
        }

        void Identity(Game g)
        {
            Need(
                g.PilotId == pilot
                    && g.Session.Generation == generation
                    && g.MatchMid == mid
                    && g.You == actor
                    && g.Predictor.Spawn == spawn
                    && g.WorldEpoch == epoch
                    && g.Sector == "hub",
                "skill scope changed before reconnect"
            );
        }

        void Sample(Game g, bool afterReconnect = false)
        {
            // Pending contains ONLY commands admitted by Game.Step; never sample LastCommand
            // (which precedes Step), mutate a Command, or infer a raw wire send from this list.
            foreach (var c in g.Predictor.Pending)
            {
                if (!seen.Add(c.Seq))
                    continue;
                int mask = c.SkillMask & 28;
                if (mask == 0)
                    continue;
                masks.Add(
                    new JObject
                    {
                        ["seq"] = c.Seq,
                        ["mask"] = mask,
                        ["phase"] = phase,
                        ["generation"] = g.Session.Generation,
                        ["spawn"] = g.Predictor.Spawn,
                    }
                );
                Need(!afterReconnect, "pending skill request replayed after reconnect");
                Need(mask == 4 || mask == 8 || mask == 16, "combined or invalid skill mask");
                int slot =
                    mask == 4 ? 0
                    : mask == 8 ? 1
                    : 2;
                observed[slot]++;
                Need(observed[slot] == 1, "held input resent skill " + slot);
                Need(
                    phase == 1 + slot * 2 || phase == 2 + slot * 2,
                    "skill request observed outside its input phase"
                );
                lastSkillSeq = Math.Max(lastSkillSeq, c.Seq);
                if (slot == 2)
                {
                    flightRequestSeq = c.Seq;
                    var flight = g.Predictor.State.Skill; // same frame as first admitted mask
                    flightAtMask = new JObject
                    {
                        ["seq"] = c.Seq,
                        ["lastAck"] = g.Predictor.LastAck,
                        ["beforeAck"] = g.Predictor.LastAck < c.Seq,
                        ["dash"] = flight.Dash,
                        ["siege"] = flight.Siege,
                        ["ram"] = flight.Ram,
                        ["active"] = flight.Active,
                    };
                }
            }
        }

        void ReadFit(Game g)
        {
            // Fitted is a receive-only projection of profile.fit. Unknown is not Empty.
            fitProfileAccepted = g.Fitted.HasAcceptedProfile;
            foreach (string slot in new[] { "tool", "util", "mod", "gun1", "gun2" })
            {
                var item = g.Fitted.Get(slot);
                acceptedFit.Add(
                    new JObject
                    {
                        ["slot"] = slot,
                        ["state"] =
                            item == null ? "unknown"
                            : item.Id == null ? "empty"
                            : "id",
                        ["id"] = item?.Id,
                        ["verifiedCatalog"] = item == null ? (bool?)null : item.VerifiedCatalog,
                    }
                );
            }
        }

        double FlightTimer(Game g)
        {
            var skill = g.Predictor.State.Skill; // installed local predictor, not m.sk/card
            switch (acceptedHullSkill)
            {
                case "dash":
                    return skill.Dash;
                case "siege":
                    return skill.Siege;
                case "ram":
                    return skill.Ram;
                case "tether":
                    return skill.Active;
                default:
                    return 0; // other hulls have no flight-timer requirement here
            }
        }

        bool FlightCase =>
            acceptedHullSkill == "dash"
            || acceptedHullSkill == "siege"
            || acceptedHullSkill == "ram"
            || acceptedHullSkill == "tether";

        void ReadFlight(Game g)
        {
            if (!FlightCase || flightRequestSeq == 0 || phase < 5 || phase > 6)
                return;
            double timer = FlightTimer(g);
            long ack = g.Predictor.LastAck;
            bool beforeAck = ack < flightRequestSeq;
            bool firstPositive =
                timer > 0 && (beforeAck ? !flightPositiveBeforeAck : !flightPositiveAfterAck);
            if (timer > 0)
            {
                flightPositive = true;
                if (beforeAck)
                    flightPositiveBeforeAck = true;
                else
                    flightPositiveAfterAck = true;
            }
            // First observation, first positive per ACK side, and ACK boundary; bounded.
            if (
                flightSamples.Count < 80
                && (
                    flightSamples.Count == 0
                    || firstPositive
                    || (bool)flightSamples[flightSamples.Count - 1]["beforeAck"] != beforeAck
                )
            )
                flightSamples.Add(
                    new JObject
                    {
                        ["phase"] = phase,
                        ["seq"] = flightRequestSeq,
                        ["lastAck"] = ack,
                        ["beforeAck"] = beforeAck,
                        ["timer"] = timer,
                        ["field"] =
                            acceptedHullSkill == "tether" ? "Active"
                            : acceptedHullSkill == "dash" ? "Dash"
                            : acceptedHullSkill == "siege" ? "Siege"
                            : "Ram",
                        ["seconds"] = Now - began,
                    }
                );
        }

        void ReadCards(Game g)
        {
            for (int i = 0; i < 3; i++)
            {
                var card = g.Skills.Get(i);
                if (card?.Remaining == null)
                    continue;
                if (
                    !accepted[i]
                    && observed[i] > 0
                    && (card.Remaining > 0 || card.ActiveSeconds > 0)
                )
                {
                    accepted[i] = true;
                    acceptedCards.Add(
                        new JObject
                        {
                            ["slot"] = i,
                            ["key"] = card.Skill.Key,
                            ["remaining"] = card.Remaining,
                            ["active"] = card.ActiveSeconds,
                            ["generation"] = g.Session.Generation,
                            ["ack"] = g.Predictor.LastAck,
                            ["seconds"] = Now - began,
                        }
                    );
                }
                if (cards.Count < 60 && (cards.Count == 0 || Now - phaseAt < .12))
                    cards.Add(
                        new JObject
                        {
                            ["slot"] = i,
                            ["key"] = card.Skill.Key,
                            ["state"] = card.State,
                            ["remaining"] = card.Remaining,
                            ["active"] = card.ActiveSeconds,
                            ["seconds"] = Now - began,
                        }
                    );
            }
        }

        void Next(int value)
        {
            phase = value;
            phaseAt = Now;
            heldFrames = 0;
        }

        void LateUpdate()
        {
            if (finished)
                return;
            try
            {
                Need(Now - began < Limit, "90s overall timeout in phase " + phase);
                Need(
                    errorsCount == 0,
                    "Unity error/exception: " + (errors.Count > 0 ? errors[0] : "unknown")
                );
                var g = app.CurrentGame;
                if (g == null)
                    return; // bounded sign-in
                Need(!g.Fatal, "fatal game: " + g.Note);
                if (phase == 0)
                {
                    if (!Ready(g))
                        return;
                    // Prime neutral eligible frames before the first real press.
                    if (++heldFrames < 4)
                        return;
                    Need(
                        g.Session.RequestedMinor == 5 && g.Sector == "hub",
                        "expected actual 1.5 Hub negotiation"
                    );
                    Need(
                        g.Ships.TryGetValue(g.You, out var own) && own.Hull != null,
                        "missing authoritative own hull"
                    );
                    acceptedHull = own.Hull;
                    Need(
                        SkillPresentation.HullSkill.TryGetValue(
                            acceptedHull,
                            out acceptedHullSkill
                        ),
                        "unknown source hull skill"
                    );
                    Need(
                        g.Skills.Get(2).Skill.Key == acceptedHullSkill,
                        "card differs from accepted original hull skill"
                    );
                    for (int i = 0; i < 3; i++)
                        Need(
                            g.Skills.Get(i).Remaining == 0 && !(g.Skills.Get(i).ActiveSeconds > 0),
                            "fresh fixture has a preexisting skill timer in slot " + i
                        );
                    Need(!string.IsNullOrEmpty(g.PilotId), "missing pilot ID");
                    pilot = g.PilotId;
                    generation = g.Session.Generation;
                    mid = g.MatchMid;
                    actor = g.You;
                    spawn = g.Predictor.Spawn;
                    epoch = g.WorldEpoch;
                    startingAck = g.Predictor.LastAck;
                    ReadFit(g); // first actual welcome, never a local fit permission or fabricated item
                    checks.Add("signed-in-ready-hub-1.5-known-authoritative-hull-cards");
                    Queue(Key.F);
                    Next(1);
                    return;
                }
                if (phase == 8)
                {
                    if (g.Session.Generation > generation && !newScopeSeen)
                    {
                        seen.Clear(); // new generation may reuse sequence numbers
                        newScopeSeen = true;
                    }
                    if (newScopeSeen && g.Session.Connected && g.Playing)
                        Sample(g, true);
                    if (g.Session.Generation > generation && Ready(g))
                    {
                        Need(
                            g.PilotId == pilot
                                && g.Sector == "hub"
                                && g.Session.RequestedMinor == 5,
                            "reconnect lost pilot, Hub or 1.5 capability"
                        );
                        Need(
                            g.Ships.TryGetValue(g.You, out var own)
                                && own.Hull == acceptedHull
                                && g.Skills.Get(2).Skill.Key == acceptedHullSkill,
                            "reconnected hull changed"
                        );
                        reconnected = true;
                        checks.Add("ordinary-same-pilot-reconnect-known-metadata");
                        Next(9);
                    }
                    else
                        Need(Now - reconnectAt < 30, "same-pilot recovery timeout");
                    return;
                }
                if (phase == 9)
                {
                    Need(
                        Ready(g) && g.Session.Generation > generation && g.PilotId == pilot,
                        "lost ready reconnected skill scope"
                    );
                    Sample(g, true);
                    if (Now - phaseAt < .8)
                        return;
                    checks.Add("no-observed-pending-edge-replay-after-reconnect");
                    Finish(
                        true,
                        "real virtual skill edges, accepted self timers, ACK and same-pilot recovery"
                    );
                    return;
                }
                // The optional cockpit probe uses a real V edge, then releases it.
                if (phase == 10 && cockpitCapture)
                    Neutral();
                Identity(g);
                Need(
                    g.Session.Connected && g.SkillRequestsSupported && g.LocalAlive,
                    "skill session disconnected or pilot died"
                );
                Need(Ready(g), "flight or accepted skill metadata lost");
                Sample(g);
                ReadFlight(g);
                ReadCards(g);
                if (phase >= 1 && phase <= 6)
                {
                    int slot = (phase - 1) / 2;
                    if (phase % 2 == 1) // hold the same state across several actual player frames
                    {
                        heldFrames++;
                        if (heldFrames < 8 || Now - phaseAt < .18)
                            return;
                        Need(
                            observed[slot] == 1,
                            "no admitted predicted skill mask for slot " + slot
                        );
                        Neutral();
                        Next(phase + 1);
                        return;
                    }
                    // Release must be processed before a new key; cooldown/effect comes only
                    // from accepted m.sk, never a local timer or fabricated outcome.
                    if (Now - phaseAt < .25 || !accepted[slot])
                    {
                        Need(
                            Now - phaseAt < 12,
                            "no accepted positive self skill timer for slot " + slot
                        );
                        return;
                    }
                    if (slot == 2 && FlightCase)
                    {
                        Need(
                            flightPositive,
                            "no positive installed predictor flight timer during input phase"
                        );
                        checks.Add(
                            "slot-2-positive-predictor-flight-field-and-independent-server-timer"
                        );
                    }
                    checks.Add("slot-" + slot + "-single-admitted-mask-and-server-self-timer");
                    if (slot < 2)
                    {
                        Queue(slot == 0 ? Key.R : Key.C);
                        Next(phase + 1);
                    }
                    else
                        Next(7);
                    return;
                }
                if (phase == 7)
                {
                    Need(g.Session.Generation == generation, "R unexpectedly reconnected on 1.5");
                    if (g.Predictor.LastAck < lastSkillSeq) // actual server input ACK after final mask seq
                    {
                        Need(Now - phaseAt < 12, "last skill command ACK timeout");
                        return;
                    }
                    Need(
                        lastSkillSeq > startingAck && accepted[0] && accepted[1] && accepted[2],
                        "missing command sequence or authoritative timer"
                    );
                    acknowledgedSkillSeq = g.Predictor.LastAck;
                    checks.Add("last-skill-seq-server-acknowledged-no-R-reconnect");
                    Directory.CreateDirectory(Dir);
                    ScreenCapture.CaptureScreenshot(Path.Combine(Dir, "native-skills-cards.png"));
                    // All inputs have been released; use the existing host recovery path only.
                    Neutral();
                    // Let the known-card frame actually render before recovery clears it.
                    Next(10);
                    if (cockpitCapture)
                        Queue(Key.V);
                    // Existing read-only canopy/RT observer needs three real render seconds.
                    Invoke(nameof(BeginRecovery), cockpitCapture ? 3.6f : .15f);
                }
            }
            catch (Exception ex)
            {
                Finish(false, ex.GetType().Name + ": " + ex.Message);
            }
        }

        void Finish(bool ok, string message)
        {
            if (finished)
                return;
            finished = true;
            reason = message;
            ok &= errorsCount == 0;
            try
            {
                if (!string.IsNullOrEmpty(Dir))
                {
                    Directory.CreateDirectory(Dir);
                    File.WriteAllText(
                        Path.Combine(Dir, "native-skills-smoke.json"),
                        new JObject
                        {
                            ["passed"] = ok,
                            ["reason"] = message,
                            ["checks"] = checks,
                            ["scope"] = new JObject
                            {
                                ["pilot"] = pilot,
                                ["generation"] = generation,
                                ["mid"] = mid,
                                ["actor"] = actor,
                                ["spawn"] = spawn,
                                ["epoch"] = epoch,
                            },
                            ["masks"] = masks,
                            ["observedPerSlot"] = new JArray(observed),
                            ["acceptedTimers"] = new JArray(accepted),
                            ["cards"] = cards,
                            ["acceptedCards"] = acceptedCards,
                            ["acceptedHull"] = acceptedHull,
                            ["acceptedHullSkill"] = acceptedHullSkill,
                            ["cockpitCaptureRequested"] = cockpitCapture,
                            ["fitProfileAccepted"] = fitProfileAccepted,
                            ["acceptedFit"] = acceptedFit,
                            ["flightRequestSeq"] = flightRequestSeq,
                            ["flightAtFirstMask"] = flightAtMask,
                            ["flightFieldSamples"] = flightSamples,
                            ["flightTimerPositiveInInputPhase"] = flightPositive,
                            ["flightTimerPositiveBeforeAck"] = flightPositiveBeforeAck,
                            ["flightTimerPositiveAfterAck"] = flightPositiveAfterAck,
                            ["preAckPredictionProven"] = flightPositiveBeforeAck,
                            ["preReconnectAck"] = acknowledgedSkillSeq,
                            ["lastSkillSeq"] = lastSkillSeq,
                            ["lastAck"] = app?.CurrentGame?.Predictor.LastAck,
                            ["reconnected"] = reconnected,
                            ["phase"] = phase,
                            ["seconds"] = Now - began,
                            ["errors"] = new JArray(errors),
                            ["screenshot"] = "native-skills-cards.png",
                            ["physicalInputTested"] = false,
                            ["fullWireCoverageClaimed"] = false,
                            ["overlayPhaseTested"] = false,
                            ["nodeEffectsInjected"] = false,
                            ["unity"] = Application.unityVersion,
                        }.ToString()
                    );
                }
            }
            catch (Exception ex)
            {
                ok = false;
                Debug.LogError("skills smoke evidence write: " + ex.Message);
            }
            passed = ok;
            Cleanup();
            Debug.Log("QUB3 native skills smoke " + (ok ? "PASS: " : "FAIL: ") + message);
            Invoke(nameof(Quit), .8f); // screenshot and late Unity log flush before process exit
        }

        void Quit()
        {
            int code = passed && errorsCount == 0 && reconnected ? 0 : 1;
            if (code != 0 && !string.IsNullOrEmpty(Dir))
            {
                try
                {
                    string path = Path.Combine(Dir, "native-skills-smoke.json");
                    var report = JObject.Parse(File.ReadAllText(path));
                    report["passed"] = false;
                    report["errors"] = new JArray(errors);
                    File.WriteAllText(path, report.ToString());
                }
                catch (Exception ex)
                {
                    Debug.LogError("skills smoke final evidence write: " + ex.Message);
                }
            }
            Application.logMessageReceived -= OnLog;
            if (!Application.isEditor)
                Application.Quit(code);
            else if (code != 0)
                Debug.LogError("Native skills smoke failed: " + reason);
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
