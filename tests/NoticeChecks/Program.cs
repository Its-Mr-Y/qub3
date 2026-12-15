using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.NoticeAssist;
using Qub3.Native.ArrivalAssist;
using Qub3.UnityClient;

static class Program
{
    static int checks;
    public static void Need(bool value, string why)
    {
        checks++;
        if (!value) throw new Exception(why);
    }
    static SourceNoticeSnapshot Snapshot(NativeSourceNoticeBridge bridge)
    {
        Need(bridge.TrySnapshot(out var snapshot), "current scoped snapshot");
        return snapshot;
    }
    static void CompareOriginalWriters()
    {
        var file = Environment.GetEnvironmentVariable("QUB3_NOTICE_ORACLE");
        if (file == null || !File.Exists(file)) throw new Exception("Run notice-original-oracle.cjs first and pass QUB3_NOTICE_ORACLE");
        var rows = (JArray)JObject.Parse(File.ReadAllText(file))["steps"];
        var model = new SourceNoticeState(new SourceNoticeSnapshot("", "", 0, "", 0, null, ""), SourceDeathCenterCache.Undefined);
        var hud = new SourceNoticeHudContext(SourceNoticeGameState.Match, SourceNoticeFact.Yes);
        foreach (JObject row in rows)
        {
            var op = (string)row["op"];
            double now = (double)row["now"];
            var match = new SourceNoticeRouteContext(SourceNoticeGameState.Match,
                op.StartsWith("station") ? SourceNoticeFact.Yes : SourceNoticeFact.No,
                op == "loss" ? SourceNoticeFact.Yes : SourceNoticeFact.No);
            switch (op)
            {
                case "big": case "repeat-big": model.RouteKnownNote("cargo hold full", match, now); break;
                case "center": case "repeat-center": model.RouteKnownNote("a sector notice", match, now); break;
                case "tick": case "boundary": model.HudTick(hud, now, .05); break;
                case "station": model.RouteKnownNote("at station", match, now); break;
                case "station-big": model.RouteKnownNote("hold full", match, now); break;
                case "loss": model.RouteKnownNote("needs Mining level 2", match, now); break;
                case "death": case "death-repeat": case "death-rewrite":
                    model.HudTickWithDeath(hud, now, .05, new SourceDeathHudFacts(
                        SourceNoticeFact.No, SourceNoticeFact.Yes, SourceNoticeFact.Yes,
                        SourceDeathName.Known("attacker"), SourceRespawnValue.Known(2.01)), out _);
                    break;
                case "arrival-interrupt": model.CenterMessage("Arrival", "A text", 3.5); break;
                case "alive":
                    model.HudTickWithDeath(hud, now, .05, new SourceDeathHudFacts(
                        SourceNoticeFact.Yes, SourceNoticeFact.Unknown, SourceNoticeFact.Unknown,
                        default, default), out _);
                    break;
                default: throw new Exception("Unrecognized original op " + op);
            }
            var snapshot = model.Snapshot;
            Need(snapshot.CenterCombinedText == (string)row["center"], "original center " + op);
            Need(snapshot.CenterSmall == (string)row["small"], "original child " + op);
            Need(snapshot.BigText == (string)row["big"], "original big " + op);
            Need(snapshot.NoteUntilMilliseconds == (double)row["until"], "original deadline " + op);
            Need(snapshot.StationText == (string)row["station"], "original station " + op);
            Need(snapshot.MenuText == (string)row["menu"], "original menu " + op);
            Need(Math.Abs(snapshot.CenterSeconds - (double)row["seconds"]) < 1e-12, "original HUDdt " + op);
        }
    }
    static void CompareOriginalArrival()
    {
        var file = Environment.GetEnvironmentVariable("QUB3_NOTICE_ORACLE");
        if (file == null || !File.Exists(file)) throw new Exception("Missing source-executed arrival oracle");
        var rows = (JArray)JObject.Parse(File.ReadAllText(file))["arrival"];
        var plans = new System.Collections.Generic.List<SourceArrivalCallbackPlan>();
        var center = new SourceNoticeState(new SourceNoticeSnapshot("", "", .15, "", 0, null, ""));
        foreach (JObject row in rows)
        {
            var sector = (string)row["sector"];
            if ((string)row["op"] == "plan")
            {
                var plan = SourceArrivalMessage.Plan(SourceArrivalKnown<SourceArrivalRequestFacts>.Known(
                    new SourceArrivalRequestFacts(sector, true)));
                Need(plan.Status == SourceArrivalPlanStatus.CallbackRequested, "source begin plan " + sector);
                plans.Add(plan.Callback);
                Need(plans.Count == (int)row["scheduled"], "source begin callback count");
                continue;
            }
            int index = (int)row["index"];
            SourceArrivalCallbackResult result;
            if (sector == "hub")
                result = plans[index].Evaluate(SourceArrivalKnown<string>.Known(sector),
                    currentKeyLabels: SourceArrivalKnown<SourceArrivalKeyLabels>.Known(
                        new SourceArrivalKeyLabels("Y", "N", "Return")));
            else
            {
                string name = sector == "haven" ? "Haven" : sector == "drift" ? "The Drift" : "Black Rim";
                string raw = sector == "haven" ? "Haven. Plenty of rock, nobody shooting."
                    : sector == "drift" ? "The Drift. Keep a little room to turn."
                    : "Black Rim. Check what you brought.";
                result = plans[index].Evaluate(SourceArrivalKnown<string>.Known(sector),
                    SourceArrivalKnown<SourceArrivalMetadata>.Known(new SourceArrivalMetadata(name, raw)));
            }
            bool write = result.Status == SourceArrivalCallbackStatus.CenterMessage;
            Need(write == (bool)row["wrote"], "source callback guard " + index + " " + sector);
            if (write) center.CenterMessage(result.Message.Heading, result.Message.Detail, result.Message.DurationSeconds);
            Need(center.Snapshot.CenterCombinedText == (string)row["heading"], "source callback center " + sector);
            Need(center.Snapshot.CenterSmall == (string)row["small"], "source callback child " + sector);
            Need(Math.Abs(center.Snapshot.CenterSeconds - (double)row["seconds"]) < 1e-12, "source callback lifetime " + sector);
        }
    }
    // Actual installed parser, Core and bridge. No Unity/player/process or network.
    static void DiagnosticOrder()
    {
        using var f = new Fixture();
        var b = new NativeSourceNoticeBridge(f.Game, () => false);
        var d = new NativeNoticeDiagnostics(f.Game, b, null);
        f.Game.WorldLoading += () => { d.WorldLoading(); b.Retire(); };
        f.Game.MatchAccepted += () => { b.Match(10); d.MatchAccepted(); };
        f.Game.WorldDownloadCompleted += d.WorldReady;
        f.Game.NoticeIngressAccepted += d.Ingress;
        d.BeforePump(1, 10, false, false, false, false, false);
        f.Match(4, false);
        Need(b.DiagnosticFacts().Current && b.HasCurrentNotice && !f.Game.World.Ready,
            "diagnostic owner persists before world-ready; no invented Playing guard");
        f.World();
        f.Self(4, 0);
        d.BeforePump(2, 10.02, false, false, true, false, false);
        f.Events(new JArray("k", 2, 1));
        d.BeforePump(3, 10.025, false, false, true, false, false);
        f.Snapshot(false);
        d.AfterPump();
        b.Frame(10.03);
        d.AfterFrame();
        Need(b.DiagnosticFacts().Current && b.DiagnosticFacts().DeathWriterAdmitted,
            "actual accepted killer/countdown admits source death writer");
        d.GuiEnter(3, 10.04, false, false, true, false, false);
        d.GuiResult(3, 10.04, true, true, false, true);
        d.GuiEnter(3, 10.05, false, false, true, false, false); // duplicate Repaint in same frame must not duplicate
        d.GuiEnter(4, 10.06, true, false, false, false, false);
        // A label submitted in the previous Repaint cannot be claimed when no draw
        // was invoked this frame. The stub exposes only this GUI boundary.
        var view = (ProposedSourceNoticeView)typeof(NativeSourceNoticeBridge)
            .GetField("view", System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.NonPublic).GetValue(b);
        view.DiagnosticCenterLabelSubmitted = true;
        d.GuiResult(4, 10.06, false, true, false, false);
        var events = (JArray)d.Report()["events"];
        int Index(string name)
        {
            for (int i = 0; i < events.Count; i++)
                if ((string)events[i]["stage"] == name) return i;
            throw new Exception("missing diagnostic milestone: " + name);
        }
        Need(Index("world-loading-before-retire") < Index("match-accepted-after-bridge-match"),
            "real match lifecycle order");
        Need(Index("match-accepted-after-bridge-match") < Index("nw-world-download-completed")
            && Index("nw-world-download-completed") < Index("first-accepted-own-m")
            && Index("first-accepted-own-m") < Index("first-own-k")
            && Index("first-own-k") < Index("first-own-dead-s")
            && Index("first-own-dead-s") < Index("after-first-dead-s-pump-before-frame")
            && Index("after-first-dead-s-pump-before-frame") < Index("after-bridge-frame-dead"),
            "accepted ingress and pre/post Frame order");
        Need((bool)events[Index("before-dead-s-pump")]["killerFactKnown"]
            && !(bool)events[Index("before-dead-s-pump")]["localAlive"]
            && !(bool)events[Index("before-dead-s-pump")]["hasCountdown"],
            "pre-pump witness has real k facts but no invented countdown");
        Need((bool)events[Index("first-own-dead-s")]["killerFactKnown"]
            && (bool)events[Index("after-bridge-frame-dead")]["sourceCenterDestroyed"],
            "diagnostic records distinct known killer and admitted center facts");
        Need((bool)events[Index("dead-gui-repaint-result")]["sourceDrawAllowed"]
            && (bool)events[Index("dead-gui-repaint-result")]["sourceCenterDrawnArgument"]
            && !(bool)events[Index("dead-gui-repaint-result")]["fallbackSelected"],
            "GUI result records exact source/fallback selection, not pixels");
        int enter = 0, result = 0;
        foreach (JObject e in events)
        {
            if ((string)e["stage"] == "dead-gui-repaint-enter") enter++;
            if ((string)e["stage"] == "dead-gui-repaint-result") result++;
            Need(e["prof"] == null && e["token"] == null && e["wire"] == null,
                "no raw packet, token or profile fields");
        }
        Need(enter == 2 && result == 2, "first and later distinct GUI frames, no duplicate Repaint");
        int later = 0;
        foreach (JObject e in events)
            if ((string)e["stage"] == "dead-gui-repaint-enter" && (int)e["unityFrame"] == 4
                && (bool)e["menu"] && !(bool)e["flightControlsReady"]) later++;
        Need(later == 1, "later Repaint captures its own menu/readiness facts, not pre-Pump facts");
        int suppressedLabel = 0;
        foreach (JObject e in events)
            if ((string)e["stage"] == "dead-gui-repaint-result" && (int)e["unityFrame"] == 4
                && !(bool)e["sourceDrawInvoked"] && !(bool)e["sourceCenterLabelSubmitted"])
                suppressedLabel++;
        Need(suppressedLabel == 1, "no stale label submission from an earlier GUI frame");
        // Spawn changes are NOT actor replacement: Current intentionally survives while
        // delayed arrivals remain pinned to their former spawn witness.
        f.Spawn(1, 5);
        f.Self(5, 0);
        Need(b.DiagnosticFacts().Current && b.DiagnosticFacts().BoundSpawn != f.Game.Predictor.Spawn,
            "spawn differs while current notice owner persists as designed");
        b.Retire();
        Need(!b.DiagnosticFacts().Bound && !b.DiagnosticFacts().Current,
            "retired bridge cannot be reported current");
    }
    static void Main()
    {
        DiagnosticOrder();
        CompareOriginalWriters();
        CompareOriginalArrival();
        // Actual installed Game parser, all installed Core and actual runtime bridge.
        using (var f = new Fixture())
        {
            var b = new NativeSourceNoticeBridge(f.Game, () => false);
            f.Game.NoticeAccepted += (message, loss, match, now) => b.Accepted(message, loss, match, now);
            b.Match(10);
            Need(b.HasCurrentNotice, "accepted owner");
            f.Put(new JObject { ["t"] = "note", ["msg"] = "cargo hold full" });
            Need(Snapshot(b).BigText == "cargo hold full", "accepted big warning");
            Need(Snapshot(b).NoteUntilMilliseconds > 2500, "absolute ms deadline");
            var first = Snapshot(b).NoteUntilMilliseconds;
            f.Put(new JObject { ["t"] = "note", ["msg"] = "cargo hold full" });
            Need(Snapshot(b).NoteUntilMilliseconds > first, "same text is a second publication");
            b.Frame(10.69);
            Need(Snapshot(b).CenterBig == "", "arrival not early");
            b.Frame(10.7);
            Need(Snapshot(b).CenterBig == "The Hub" && Snapshot(b).CenterSmall.Contains("Y engines · N gear · Enter chat"), "700ms keyboard arrival");
            // Old transport generation and unsupported msg objects cannot publish.
            var earlier = Snapshot(b).CenterSeconds;
            f.Session.Incoming.Enqueue(new InboundFrame(f.Session.Generation - 1,
                new JObject { ["t"] = "note", ["msg"] = "stale generation" }));
            f.Pump();
            Need(Snapshot(b).CenterSeconds == earlier && Snapshot(b).CenterBig == "The Hub", "old-generation note refused");
            f.Put(new JObject { ["t"] = "note", ["msg"] = "hello" });
            Need(Snapshot(b).CenterBig == "" && Snapshot(b).CenterSmall == "hello", "accepted generic center");
            f.Put(new JObject { ["t"] = "note", ["msg"] = "hello" });
            Need(Math.Abs(Snapshot(b).CenterSeconds - 3.2) < 1e-9, "repeated center message renews duration");
            b.Frame(12.9);
            Need(Snapshot(b).BigText == "", "absolute warning expiry in admitted HUD");
            Need(Snapshot(b).CenterSeconds > 3.1, "HUD delta capped independently of absolute warning time");
            f.Put(new JObject { ["t"] = "note", ["msg"] = "needs Mining level 7", ["loss"] = new JObject { ["ore"] = 3 } });
            Need(Snapshot(b).BigText == "" && Snapshot(b).CenterSmall == "hello", "loss wins, no invented receipt or warning");
            b.Retire();
            Need(!b.TrySnapshot(out _), "old match retired");
        }
        using (var f = new Fixture())
        {
            var b = new NativeSourceNoticeBridge(f.Game, () => true);
            b.Match(10);
            f.Game.NoticeAccepted += (message, loss, match, now) => b.Accepted(message, loss, match, now);
            f.Put(new JObject { ["t"] = "note", ["msg"] = "hello" });
            Need(Snapshot(b).StationText == "hello" && Snapshot(b).CenterCombinedText == "", "station owns generic text");
            Need(b.StationNotice == "hello", "host station text routes from accepted slot");
            f.Put(new JObject { ["t"] = "note", ["msg"] = "cargo full" });
            Need(Snapshot(b).BigText == "cargo full" && b.StationNotice == "hello", "big wins before station");
            f.Match(5, true);
            Need(!b.TrySnapshot(out _), "new match cannot inherit old scope");
            b.Match(14);
            Need(Snapshot(b).BigText == "", "new native match seed is not old DOM import");
            f.Session.Generation++;
            f.Game.Pump(15);
            Need(!b.TrySnapshot(out _), "generation reset retires");
        }
        using (var f = new Fixture())
        {
            var b = new NativeSourceNoticeBridge(f.Game, () => false);
            b.Match(10);
            f.Spawn(1, 3);
            f.Self(3, 0);
            b.Frame(11);
            Need(b.HasCurrentNotice && Snapshot(b).CenterCombinedText == "",
                "old deferred arrival retired on own spawn, match notice slots remain");
        }
        using (var f = new Fixture())
        {
            var b = new NativeSourceNoticeBridge(f.Game, () => false);
            b.Match(10);
            f.Snapshot(false);
            b.Frame(10.2);
            Need(!b.DeathCenterAdmitted, "dead snapshot without known killer fact withheld");
        }
        using (var f = new Fixture())
        {
            var b = new NativeSourceNoticeBridge(f.Game, () => false);
            b.Match(10);
            f.Events(new JArray("k", 2, 1));
            // A kill without a countdown is not a known numeric source respawnT.
            b.Frame(10.2);
            Need(!b.DeathCenterAdmitted, "unknown countdown withheld");
            f.Snapshot(false);
            b.Frame(10.3);
            Need(b.DeathCenterAdmitted && Snapshot(b).CenterBig == "Destroyed"
                && Snapshot(b).CenterSmall == "by Offline identity fixture · respawn in 0", "accepted death writer");
            b.Frame(10.35);
            Need(Math.Abs(Snapshot(b).CenterSeconds - .2) < 1e-9, "every dead tick refreshes 0.2");
            f.Spawn(1, 3);
            f.Self(3, 0);
            b.Frame(10.4);
            Need(!b.DeathCenterAdmitted, "alive frame removes death center ownership");
            Need(b.HasCurrentNotice, "match center survives own respawn but old arrival does not");
        }
        using (var f = new Fixture())
        {
            var b = new NativeSourceNoticeBridge(f.Game, () => false);
            f.Game.NoticeAccepted += (message, loss, match, now) => b.Accepted(message, loss, match, now);
            int leaves = 0;
            f.Game.LeftAccepted += () => leaves++;
            f.Put(new JObject { ["t"] = "left" });
            Need(leaves == 1, "accepted left publishes menu transition once");
            f.Put(new JObject { ["t"] = "note", ["msg"] = "menu notice" });
            Need(b.MenuNotice == "menu notice", "actual accepted nonmatch note owns menu slot");
            f.Put(new JObject { ["t"] = "note", ["msg"] = "menu notice" });
            Need(b.MenuNotice == "menu notice", "repeated menu publication retained");
            f.Put(new JObject { ["t"] = "note" });
            Need(b.MenuNotice == "menu notice", "missing message not mistaken for known null");
            f.Put(new JObject { ["t"] = "note", ["msg"] = "loss", ["loss"] = new JObject() });
            Need(b.MenuNotice == "menu notice", "loss intent does not fabricate menu text");
            f.Put(new JObject { ["t"] = "note", ["msg"] = JValue.CreateNull() });
            Need(b.MenuNotice == "", "known null explicitly clears the menu notice");
        }
        using (var f = new Fixture())
        {
            int publications = 0;
            f.Game.NoticeAccepted += (_, _, _, _) => publications++;
            f.Session.Incoming.Enqueue(new InboundFrame(f.Session.Generation,
                new JObject { ["t"] = "note", ["msg"] = new JObject { ["unexpected"] = 1 } }));
            f.Game.Pump(20);
            Need(f.Game.Fatal && publications == 0, "malformed note does not publish");
        }
        var model = new SourceNoticeState(new SourceNoticeSnapshot("", "", 0, "", 0, null, ""), SourceDeathCenterCache.Undefined);
        var match = new SourceNoticeHudContext(SourceNoticeGameState.Match, SourceNoticeFact.Yes);
        model.RouteKnownNote("hold full", new SourceNoticeRouteContext(SourceNoticeGameState.Match, SourceNoticeFact.No, SourceNoticeFact.No), 50);
        model.HudTick(new SourceNoticeHudContext(SourceNoticeGameState.Match, SourceNoticeFact.No), 3000, 2);
        Need(model.Snapshot.BigText == "hold full", "no P pauses both clocks");
        model.HudTick(new SourceNoticeHudContext(SourceNoticeGameState.Other, SourceNoticeFact.Yes), 3000, 2);
        Need(model.Snapshot.BigText == "hold full", "non-match pauses both clocks");
        model.HudTick(match, 2550, 0);
        Need(model.Snapshot.BigText == "", "expiry >= deadline");
        var before = model.Snapshot.CenterCacheResetCount;
        try { model.HudTickWithDeath(match, 3000, .1, default, out _); throw new Exception("unknown death facts accepted"); }
        catch (ArgumentException) { }
        Need(model.Snapshot.CenterCacheResetCount == before, "unknown death atomic");
        var plan = SourceArrivalMessage.Plan(SourceArrivalKnown<SourceArrivalRequestFacts>.Known(new SourceArrivalRequestFacts("haven", true)));
        bool current = true;
        var arrival = new ScopedSourceArrival(plan.Callback, () => current);
        var r = arrival.DispatchDue(SourceArrivalKnown<string>.Known("haven"));
        Need(r.Status == ScopedArrivalDispatchStatus.AwaitingKnownFacts, "missing metadata withheld");
        r = arrival.DispatchDue(SourceArrivalKnown<string>.Known("haven"), SourceArrivalKnown<SourceArrivalMetadata>.Known(new SourceArrivalMetadata("Haven", "Haven. Plenty of rock, nobody shooting.")));
        Need(r.Message.Detail == "Plenty of rock, nobody shooting.", "source prefix removal");
        Need(arrival.DispatchDue(SourceArrivalKnown<string>.Known("haven")).Status == ScopedArrivalDispatchStatus.AlreadyConsumed, "one shot");
        current = false;
        Need(arrival.DispatchDue(SourceArrivalKnown<string>.Known("haven")).Status == ScopedArrivalDispatchStatus.Retired, "stale callback terminal");
        RegistrationContinuity.Run();
        Console.WriteLine("PASS " + checks + " installed-Core/bridge composition assertions");
    }
}
