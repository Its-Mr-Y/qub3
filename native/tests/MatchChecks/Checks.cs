using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int count;
    static void Assert(bool pass, string name)
    {
        count++;
        if (!pass) throw new Exception(name);
    }
    static void Reject(Action action, string name)
    {
        try { action(); } catch (FormatException) { count++; return; }
        throw new Exception("Expected malformed rejection: " + name);
    }
    static JObject Match(int mid = 42, string mode = "solo") => new JObject {
        ["mode"] = mode, ["mid"] = mid, ["you"] = 5, ["sc"] = new JArray(4, 3), ["cd"] = 5,
        ["ships"] = new JArray { new JObject { ["id"] = 5, ["team"] = 1 }, new JObject { ["id"] = 6, ["team"] = 0 } }
    };
    static JObject Result(int mid = 42, string mode = "solo") => new JObject {
        ["mid"] = mid, ["mode"] = mode, ["res"] = 0, ["d"] = -8, ["cr"] = 0,
        ["practice"] = false, ["skirmish"] = false, ["forfeit"] = true, ["sc"] = new JArray(5, 3),
        ["prof"] = new JObject { ["rating"] = 980, ["solo"] = new JObject { ["rating"] = 992 }, ["credits"] = 50 },
        ["rows"] = new JArray {
            new JObject { ["id"] = 5, ["name"] = "Synthetic A", ["team"] = 1, ["human"] = true,
                ["k"] = 2, ["a"] = 1, ["d"] = 3, ["c"] = 0, ["dmg"] = 800 },
            new JObject { ["id"] = 6, ["name"] = "Synthetic B", ["team"] = 0, ["human"] = true,
                ["k"] = 3, ["a"] = 0, ["d"] = 1, ["c"] = 0, ["dmg"] = 900 }
        }
    };
    static void Main(string[] args)
    {
        var s = new CompetitiveMatchState();
        s.Reset(1);
        s.Lobby(new JObject { ["n"] = 1, ["in"] = JValue.CreateNull(), ["mode"] = "solo" });
        Assert(s.Queued && s.QueueMode == "solo" && !s.QueueSeconds.HasValue, "original solo no-bot wait");
        s.Lobby(new JObject { ["n"] = 0, ["in"] = 0, ["cancel"] = true });
        Assert(!s.Queued, "server cancel receipt");
        s.Duel(new JObject { ["offer"] = new JObject { ["id"] = "0123456789abcdef01234567", ["from"] = "A", ["to"] = "B", ["incoming"] = true } });
        Assert(s.Challenge != null && s.Challenge.Incoming, "server incoming challenge");
        Reject(() => s.Duel(new JObject { ["offer"] = new JObject { ["id"] = "unverified", ["from"] = "A", ["to"] = "B", ["incoming"] = true } }), "challenge identity");
        Reject(() => s.Duel(new JObject { ["offer"] = new JObject { ["id"] = "0123456789abcdef01234567", ["from"] = "A", ["to"] = "B" } }),
            "missing incoming flag cannot invent outgoing challenge");
        s.Begin(Match(), 1, 3, 42, 5);
        Assert(s.InMatch && !s.Queued && s.Challenge == null && s.Team == 1 && s.Countdown == 5, "server match replaces queue/challenge");
        s.Snapshot(new JObject { ["mid"] = 41, ["sc"] = new JArray(999, 999), ["tm"] = 9, ["cd"] = 1 }, 1, 3);
        Assert(s.Score0 == 4 && s.Score1 == 3, "stale mid score withheld");
        s.Snapshot(new JObject { ["mid"] = 42, ["sc"] = new JArray(999, 999), ["tm"] = 9, ["cd"] = 1 }, 0, 3);
        Assert(s.Score0 == 4, "prior generation score withheld");
        s.Snapshot(new JObject { ["mid"] = 42, ["sc"] = new JArray(999, 999), ["tm"] = 9, ["cd"] = 1 }, 1, 2);
        Assert(s.Score0 == 4, "prior world epoch score withheld");
        Reject(() => s.Snapshot(new JObject { ["mid"] = 42, ["sc"] = new JArray(-1, 1), ["tm"] = 9, ["cd"] = 1 }, 1, 3), "negative scoreboard");
        s.Snapshot(new JObject { ["mid"] = 42, ["sc"] = new JArray(5, 3), ["tm"] = 60, ["cd"] = .5 }, 1, 3);
        Assert(s.Score0 == 5 && s.Seconds == 60 && s.Countdown == 1, "authoritative snapshot");
        Assert(!s.End(Result(41), 1, 3) && s.Finished == null, "wrong mid cannot finish");
        Assert(!s.End(Result(), 1, 4) && s.Finished == null, "wrong epoch cannot finish");
        Assert(!s.End(Result(), 2, 3) && s.Finished == null, "wrong generation cannot finish");
        var wrong = Result(); wrong["res"] = 2;
        Reject(() => s.End(wrong, 1, 3), "fabricated outcome");
        var missing = Result(); ((JArray)missing["rows"]).RemoveAt(0);
        Reject(() => s.End(missing, 1, 3), "missing own result row");
        var missingHuman = Result(); ((JObject)((JArray)missingHuman["rows"])[0]).Remove("human");
        Reject(() => s.End(missingHuman, 1, 3), "missing human flag must not invent AI");
        var missingPractice = Result(); missingPractice.Remove("practice");
        Reject(() => s.End(missingPractice, 1, 3), "missing practice cannot invent ranked result");
        var missingForfeit = Result(); missingForfeit.Remove("forfeit");
        Reject(() => s.End(missingForfeit, 1, 3), "missing forfeit cannot invent normal finish");
        var missingOutcome = Result(); missingOutcome.Remove("res");
        Reject(() => s.End(missingOutcome, 1, 3), "missing outcome cannot invent loss");

        s.RequestLeave();
        Assert(s.Leaving && s.InMatch && s.Finished == null, "leave waits for human-only server result");
        s.Snapshot(new JObject { ["mid"] = 42, ["sc"] = new JArray(100, 100), ["tm"] = 0, ["cd"] = 0 }, 1, 3);
        Assert(s.Score0 == 5, "leave stops accepting stale scoreboard");
        Assert(s.End(Result(), 1, 3) && s.Finished != null && !s.Leaving, "accepted server forfeit only");
        Assert(s.Finished.Rating == 992 && s.Finished.TotalCredits == 50 && s.Finished.Delta == -8
            && s.Finished.Rows.Count == 2 && s.Finished.Rows[0].Own && s.Finished.Team == 1, "typed original result facts");
        Assert(!s.End(Result(), 1, 3), "end cannot replay");
        s.Begin(Match(43, "dom"), 1, 4, 43, 5);
        Assert(s.Finished == null && !s.Leaving, "new match discards previous result");
        s.Reset(2);
        Assert(!s.InMatch && s.Finished == null && s.Challenge == null && !s.Queued, "reconnect clears identity");
        Reject(() => s.Begin(Match(43, "tut"), 2, 5, 43, 5), "unsupported tutorial");
        Reject(() => s.Lobby(new JObject { ["n"] = 1, ["mode"] = "invented" }), "invented queue mode");
        if (args.Length == 1)
        {
            var record = JObject.Parse(File.ReadAllText(args[0]));
            Assert((bool?)record["syntheticDisposable"] == true, "disposable source receipt");
            var sourceMatch = (JObject)record["match"];
            var sourceEnd = (JObject)record["result"];
            var real = new CompetitiveMatchState(); real.Reset(3);
            real.Begin(sourceMatch, 3, 8, (int)sourceMatch["mid"], (int)sourceMatch["you"]);
            Assert(real.InMatch && real.Mode == "duel", "source duel accepted");
            Assert(real.End(sourceEnd, 3, 8), "actual authenticated server end admitted");
            Assert(real.Finished.Mode == "duel" && real.Finished.Forfeit && real.Finished.Practice
                && real.Finished.Rows.Count >= 2 && real.Finished.Team < 2,
                "actual original source result parsed without client-computed rating");
            Assert(real.Finished.TotalCredits == (int)sourceEnd["prof"]["credits"], "credits copied from source profile");
            foreach (int composed in new[] { 7, 8, 9 })
                using (var admitted = new Session("http://127.0.0.1:19192", composed))
                    Assert(admitted.RequestedMinor == composed, "real composed prior host versions");
            var welcome = (JObject)record["welcome"];
            Assert(Session.CompetitiveWelcome(welcome), "exact original source 1.9 welcome");
            // Every prior real host feature is required, independently of numeric minor9.
            foreach (JToken feature in (JArray)welcome["protocol"]["features"])
            {
                var missingOne = (JObject)welcome.DeepClone();
                ((JArray)missingOne["protocol"]["features"]).RemoveAt(((JArray)welcome["protocol"]["features"]).IndexOf(feature));
                Assert(!Session.CompetitiveWelcome(missingOne), "missing exact9 host feature " + feature);
            }
            var missingModeration = (JObject)welcome.DeepClone(); missingModeration.Remove("chatDisabled");
            Assert(!Session.CompetitiveWelcome(missingModeration), "social9 moderation flag required");
            foreach (string mutation in new[] { "downgrade", "missing feature", "wrong major" })
            {
                var bad = (JObject)welcome.DeepClone();
                if (mutation == "downgrade") bad["protocol"]["minor"] = 8;
                if (mutation == "missing feature") bad["protocol"]["features"] = new JArray("sector-travel", "combat-fire", "skill-requests");
                if (mutation == "wrong major") bad["protocol"]["major"] = 2;
                Assert(!Session.CompetitiveWelcome(bad), "transport rejects " + mutation);
                using var deniedSession = new Session("http://127.0.0.1:19192", 9);
                deniedSession.Generation = 1; deniedSession.Connected = true;
                var denied = new Game(deniedSession); denied.Pump(0);
                deniedSession.Incoming.Enqueue(new InboundFrame(1, bad)); denied.Pump(1);
                Assert(denied.Fatal && !denied.CompetitiveSupported && !denied.Playing,
                    "Core refuses incomplete 1.9 " + mutation);
            }
            var begin = (JObject)record["world"][0];
            var defaultWorld = new World { StrictSector = true };
            defaultWorld.BeginSectorEpoch(5, (int)begin["mid"]);
            try { defaultWorld.Read(begin); throw new Exception("arena accepted without capability"); }
            catch (InvalidOperationException) { count++; }
            var allowedWorld = new World { StrictSector = true, CompetitiveArena = true };
            allowedWorld.BeginSectorEpoch(5, (int)begin["mid"]);
            allowedWorld.Read(begin);
            Assert(allowedWorld.Sector == "duel" && !allowedWorld.Ready, "explicit1.9 arena begin only");
            var invented = (JObject)begin.DeepClone(); invented["sector"] = invented["mode"] = "tut";
            var invalidWorld = new World { StrictSector = true, CompetitiveArena = true };
            invalidWorld.BeginSectorEpoch(5, (int)begin["mid"]);
            try { invalidWorld.Read(invented); throw new Exception("tutorial world accepted"); }
            catch (InvalidOperationException) { count++; }
            using var session = new Session("http://127.0.0.1:19192", 9);
            session.Generation = 1; session.Connected = true;
            var game = new Game(session);
            game.Pump(0);
            game.Accept((JObject)record["welcome"], 1);
            Assert(!game.Fatal && game.CompetitiveSupported && game.Social.Supported
                && game.MiningSupported && game.FishingSupported && game.Welcomed, "actual negotiated1.9 inherits full social8/mining7/fishing6 host");
            game.Accept((JObject)record["fullMatch"], 1.1);
            Assert(game.Matches.InMatch && !game.Playing && game.World.CompetitiveArena,
                "actual server duel admitted, no prediction before world");
            foreach (JObject frame in (JArray)record["world"]) game.Accept(frame, 1.2);
            Assert(game.World.Ready && game.World.DownloadVoxelIntegersReceived > 0,
                "original server arena voxel chunks exactly downloaded");
            game.Accept((JObject)record["self"], 1.3);
            Assert(game.Playing && game.Matches.InMatch && game.Sector == "duel",
                "actual accepted self-state begins arena flight without changing ACK");
            Assert(game.Matches.Countdown > 0, "original server duel starts in loadout countdown");
            int routedNotices = 0;
            game.NoticeAccepted += (_, _, _, _) => routedNotices++;
            game.Accept(new JObject { ["t"] = "note", ["msg"] = "arena scope negative only" }, 1.31);
            Assert(routedNotices == 0, "arena notes never pretend sector death-center state is known");
            game.Accept(new JObject { ["t"] = "lobby", ["n"] = 1, ["mode"] = "tdm" }, 1.31);
            game.Accept(new JObject { ["t"] = "dueloffer", ["offer"] = new JObject() }, 1.31);
            Assert(!game.Matches.Queued && game.Matches.Challenge == null, "MID-less prior Hub receipts ignored during arena");
            game.Step(new Command { FirePrimary = true });
            Assert(game.Predictor.Pending.Count == 0, "no predicted fire or ACK before accepted countdown zero");
            Assert(game.MatchControl("leave") && game.Matches.Leaving && !game.Playing,
                "original forfeit request suppresses subsequent input without fabricating result");
            game.Accept((JObject)record["fullEnd"], 1.4);
            Assert(game.Matches.Finished != null && !game.Playing && !game.LocalAlive,
                "actual Game end retires flight and publishes only accepted result");
            game.Accept(new JObject { ["t"] = "lobby", ["n"] = 1, ["mode"] = "solo" }, 1.5);
            Assert(!game.Matches.Queued && !game.MatchControl("queue", "solo"), "post-result stale queue cannot reopen controls");
        }
        Console.WriteLine("PASS " + count + " typed competitive scope/result negatives against installed all-Core C#");
    }
}
