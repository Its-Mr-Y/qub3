using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int count;
    static void Check(bool yes, string name) { count++; if (!yes) throw new Exception(name); }
    static ConcurrentQueue<string> Outbound(Session session) =>
        (ConcurrentQueue<string>)typeof(Session).GetField("outgoing", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
    static void Clear(ConcurrentQueue<string> queue) { while (queue.TryDequeue(out _)) { } }
    static JArray Sent(ConcurrentQueue<string> queue)
    {
        var list = new JArray();
        while (queue.TryDequeue(out var line)) list.Add(JObject.Parse(line));
        return list;
    }
    static JObject Match(JObject record, JObject variant)
    {
        var m = (JObject)record["fullMatch"].DeepClone();
        m["mode"] = variant["mode"].DeepClone(); m["sector"] = variant["mode"].DeepClone();
        m["practice"] = variant["practice"].DeepClone(); m["skirmish"] = variant["skirmish"].DeepClone();
        m["trial"] = variant["trial"].DeepClone();
        m["bc"] = (string)variant["mode"] == "dom"
            ? new JArray(new JArray(-1, 0, 0), new JArray(-1, 0, 0), new JArray(-1, 0, 0))
            : new JArray();
        return m;
    }
    static JObject End(JObject record, JObject variant)
    {
        var m = (JObject)record["fullEnd"].DeepClone();
        m["mode"] = variant["mode"].DeepClone(); m["practice"] = variant["practice"].DeepClone();
        m["skirmish"] = variant["skirmish"].DeepClone(); m["trial"] = variant["trial"].DeepClone();
        return m;
    }
    static void Main(string[] args)
    {
        if (args.Length != 2) throw new Exception("Pass prior original syntheticDisposable match9 recording and browser result oracle");
        var record = JObject.Parse(File.ReadAllText(args[0]));
        var browser = JObject.Parse(File.ReadAllText(args[1]));
        Check((bool?)record["syntheticDisposable"] == true && (bool?)browser["sourceExecuted"] == true
            && (bool?)browser["nativeAllowsExecuted"] == true,
            "pre-existing original Node receipt and source-executed original browser");
        foreach (JObject variant in (JArray)browser["cases"])
        {
            var state = new CompetitiveMatchState(); state.Reset(3);
            var match = Match(record, variant); var end = End(record, variant);
            int mid = (int)match["mid"], you = (int)match["you"];
            state.Begin(match, 3, 4, mid, you);
            Check(!state.End(end, 3, 3) && !state.End(end, 2, 4) && state.Finished == null,
                "wrong epoch/generation cannot manufacture finished " + variant["name"]);
            var stale = (JObject)end.DeepClone(); stale["mid"] = mid - 1;
            Check(!state.End(stale, 3, 4) && state.FinishedMid == -1,
                "wrong MID cannot manufacture finished " + variant["name"]);
            Check(state.End(end, 3, 4) && state.FinishedMid == mid && state.Mid == -1,
                "accepted end retains source MID " + variant["name"]);
            var result = state.Finished;
            string expected = (string)variant["primary"];
            Check(MatchResultActions.AgainLabel(result) == expected.ToUpperInvariant(),
                "original rendered button " + variant["name"]);
            foreach (bool again in new[] { true, false })
            {
                var requests = MatchResultActions.Requests(result, again, (string)variant["selected"]);
                var actual = new JArray(requests);
                var source = variant[again ? "again" : "menu"];
                Check(JToken.DeepEquals(actual, source), "original dispatched wire/order " + variant["name"] + "/" + again);
                Check(MatchResultActions.NativePermitted(requests) == (bool)variant[again ? "nativeAllowsAgain" : "nativeAllowsMenu"],
                    "native9 server allowlist blocks only trial replay " + variant["name"] + "/" + again);
            }
            state.Abandon(); Check(state.Finished == null && state.FinishedMid == -1,
                "left clears result receipt identity " + variant["name"]);
            state.Begin(match, 3, 5, mid, you);
            Check(state.Finished == null && state.FinishedMid == -1, "reused MID new epoch cannot inherit end " + variant["name"]);
            state.Reset(4); Check(state.Finished == null && state.FinishedMid == -1, "reconnect clears finished MID " + variant["name"]);
        }
        var original = (JObject)((JArray)browser["cases"])[0];
        var malformed = new CompetitiveMatchState(); malformed.Reset(1);
        var trial = (JObject)((JArray)browser["cases"])[1];
        malformed.Begin(Match(record, trial), 1, 2, (int)record["fullMatch"]["mid"], (int)record["fullMatch"]["you"]);
        var badTrial = End(record, trial); badTrial["trial"] = "unknown-hull";
        Check(malformed.End(badTrial, 1, 2)
            && MatchResultActions.Requests(malformed.Finished, true, "dom") == null
            && JToken.DeepEquals(new JArray(MatchResultActions.Requests(malformed.Finished, false, null)), trial["menu"]),
            "unknown received hull refuses trial action; Menu remains possible");
        var ranked = new CompetitiveMatchState(); ranked.Reset(1);
        var queueCase = (JObject)((JArray)browser["cases"])[5];
        ranked.Begin(Match(record, queueCase), 1, 2, (int)record["fullMatch"]["mid"], (int)record["fullMatch"]["you"]);
        Check(ranked.End(End(record, queueCase), 1, 2)
            && MatchResultActions.Requests(ranked.Finished, true, "invalid") == null
            && JToken.DeepEquals(new JArray(MatchResultActions.Requests(ranked.Finished, false, "invalid")), queueCase["menu"]),
            "queue mode is native selected setting, never guessed from result");
        using var session = new Session("http://127.0.0.1:19192", 9);
        session.Generation = 1; session.Connected = true;
        var game = new Game(session); game.Pump(0);
        game.Accept((JObject)record["welcome"], 1);
        game.Accept((JObject)record["fullMatch"], 1.1);
        foreach (JObject frame in (JArray)record["world"]) game.Accept(frame, 1.2);
        game.Accept((JObject)record["self"], 1.3);
        var outbound = Outbound(session); Clear(outbound);
        Check(game.Playing && game.World.Ready && game.Matches.InMatch && game.CompetitiveSupported
            && !game.MatchResultAction(true, "any") && Sent(outbound).Count == 0,
            "full installed Game cannot act before accepted end");
        var wrongEnd = (JObject)record["fullEnd"].DeepClone(); wrongEnd["mid"] = game.MatchMid + 1;
        game.Accept(wrongEnd, 1.4);
        Check(game.Playing && game.Matches.Finished == null && !game.MatchResultAction(false)
            && Sent(outbound).Count == 0, "wrong MID over cannot unlock action");
        game.Accept((JObject)record["fullEnd"], 1.5);
        Check(game.Matches.Finished != null && game.Matches.FinishedMid == game.MatchMid
            && !game.Playing && !game.LocalAlive && !game.MatchControl("queue", "solo"),
            "actual received original end stops play; ordinary MatchControl still rejects finished");
        var scope = game.Matches;
        var resultMidProperty = typeof(CompetitiveMatchState).GetProperty("FinishedMid");
        resultMidProperty.SetValue(scope, game.MatchMid + 1);
        Check(!game.MatchResultAction(true, "any") && Sent(outbound).Count == 0,
            "current received result must belong to current accepted host MID");
        resultMidProperty.SetValue(scope, game.MatchMid);
        var epochProperty = typeof(CompetitiveMatchState).GetProperty("Epoch");
        epochProperty.SetValue(scope, game.WorldEpoch + 1);
        Check(!game.MatchResultAction(true, "any") && Sent(outbound).Count == 0,
            "old world epoch cannot unlock result callback");
        epochProperty.SetValue(scope, game.WorldEpoch);
        session.Generation++;
        Check(!game.MatchResultAction(true, "any") && Sent(outbound).Count == 0,
            "old transport generation cannot unlock result callback");
        session.Generation--;
        Check(game.MatchResultAction(true, "any")
            && JToken.DeepEquals(Sent(outbound), original["again"]), "actual Game sends only browser duel source wires in order");
        Check(!game.MatchResultAction(false) && Sent(outbound).Count == 0,
            "repeated result click/menu cannot send again while awaiting response");
        game.Matches.Reset(game.Generation);
        Check(!game.MatchResultAction(false) && Sent(outbound).Count == 0,
            "cleared current result refuses host callback");
        using var staleSession = new Session("http://127.0.0.1:19192", 9);
        staleSession.Generation = 1; staleSession.Connected = true;
        var staleGame = new Game(staleSession); staleGame.Pump(0);
        staleGame.Accept((JObject)record["welcome"], 1);
        staleGame.Accept((JObject)record["fullMatch"], 1.1);
        foreach (JObject frame in (JArray)record["world"]) staleGame.Accept(frame, 1.2);
        staleGame.Accept((JObject)record["self"], 1.3);
        staleGame.Accept((JObject)record["fullEnd"], 1.5);
        Clear(Outbound(staleSession));
        staleSession.Generation = 2;
        Check(!staleGame.MatchResultAction(false) && Sent(Outbound(staleSession)).Count == 0,
            "old generation received result cannot send from new transport");
        staleSession.Generation = 1; staleSession.Connected = false;
        Check(!staleGame.MatchResultAction(false) && Sent(Outbound(staleSession)).Count == 0,
            "disconnect refuses result action");
        staleSession.Connected = true;
        Check(staleGame.MatchResultAction(false)
            && JToken.DeepEquals(Sent(Outbound(staleSession)), original["menu"]),
            "actual Game Menu requests exact original sector hub wire");
        Check(!staleGame.MatchResultAction(true, "any") && Sent(Outbound(staleSession)).Count == 0,
            "Menu already requested prevents repeated result send");
        // Explicitly synthetic tdm/trial variant of the prior original duel
        // recording; the same installed Game accepts its real typed end path.
        using var trialSession = new Session("http://127.0.0.1:19192", 9);
        trialSession.Generation = 1; trialSession.Connected = true;
        var trialGame = new Game(trialSession); trialGame.Pump(0);
        trialGame.Accept((JObject)record["welcome"], 1);
        var trialMatch = Match(record, trial);
        trialGame.Accept(trialMatch, 1.1);
        foreach (JObject frame in (JArray)record["world"])
        {
            var worldFrame = (JObject)frame.DeepClone();
            if ((bool?)worldFrame["begin"] == true) { worldFrame["mode"] = "tdm"; worldFrame["sector"] = "tdm"; }
            trialGame.Accept(worldFrame, 1.2);
        }
        trialGame.Accept((JObject)record["self"], 1.3);
        Check(trialGame.Playing && trialGame.World.Ready && trialGame.Matches.InMatch
            && trialGame.Sector == "tdm", "synthetic trial variant admitted through actual Game world and ACK");
        trialGame.Accept(End(record, trial), 1.5);
        var trialQueue = Outbound(trialSession); Clear(trialQueue);
        Check(trialGame.Matches.Finished?.Trial == "interceptor"
            && !trialGame.MatchResultAction(true, "dom") && !trialGame.MatchResultPending
            && Sent(trialQueue).Count == 0, "original native allowlist refuses real Game trial replay send");
        Check(trialGame.MatchResultAction(false)
            && JToken.DeepEquals(Sent(trialQueue), trial["menu"]),
            "blocked ship trial still permits exact source Menu route");
        // Four additional synthetic mode variants use the same immutable
        // original Node ship/world receipt and Game's real accepted end path.
        foreach (int index in new[] { 2, 3, 4, 5 })
        {
            var variant = (JObject)((JArray)browser["cases"])[index];
            using var variantSession = new Session("http://127.0.0.1:19192", 9);
            variantSession.Generation = 1; variantSession.Connected = true;
            var host = new Game(variantSession); host.Pump(0);
            host.Accept((JObject)record["welcome"], 1);
            host.Accept(Match(record, variant), 1.1);
            foreach (JObject frame in (JArray)record["world"])
            {
                var worldFrame = (JObject)frame.DeepClone();
                if ((bool?)worldFrame["begin"] == true)
                {
                    worldFrame["mode"] = variant["mode"].DeepClone();
                    worldFrame["sector"] = variant["mode"].DeepClone();
                }
                host.Accept(worldFrame, 1.2);
            }
            host.Accept((JObject)record["self"], 1.3);
            Check(host.Playing && host.World.Ready && host.Matches.InMatch && host.Sector == (string)variant["mode"],
                "synthetic variant admitted through installed Game: " + variant["name"]);
            host.Accept(End(record, variant), 1.5);
            var wires = Outbound(variantSession); Clear(wires);
            Check(host.MatchResultAction(true, (string)variant["selected"])
                && JToken.DeepEquals(Sent(wires), variant["again"]),
                "installed Game exact original wire order for " + variant["name"]);
            Check(host.MatchResultPending && !host.MatchResultAction(false) && Sent(wires).Count == 0,
                "variant repeated result click denied " + variant["name"]);
        }
        using var standard = new Session("http://127.0.0.1:19192", 2);
        Check(standard.RequestedMinor == 2, "default1.2 still does not opt in to match9");
        Console.WriteLine("PASS " + count + " actual installed Core/Game original result routing and scope checks");
    }
}
