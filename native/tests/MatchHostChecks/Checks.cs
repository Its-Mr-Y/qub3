using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int count;
    static void Check(bool yes, string name) { count++; if (!yes) throw new Exception(name); }
    static void Reject(Action action, string name)
    {
        try { action(); } catch (FormatException) { count++; return; }
        throw new Exception("Expected FormatException: " + name);
    }
    static JObject Frame(int mid, params JArray[] events) => new JObject {
        ["t"] = "e", ["mid"] = mid, ["e"] = new JArray(events)
    };
    static JArray Event(params object[] values) => new JArray(values);
    static bool WingHas(CompetitiveMatchState match, int id) =>
        MatchScoreLayout.Wing(match, 0).Concat(MatchScoreLayout.Wing(match, 1)).Any(row => row.Id == id);
    static JObject CopyActor(JObject original, int id, string name)
    {
        var copy = (JObject)original.DeepClone(); copy["id"] = id; copy["name"] = name;
        copy["k"] = 0; copy["a"] = 0; copy["d"] = 0; copy["c"] = 0;
        copy["alive"] = true; copy["human"] = true;
        return copy;
    }
    static void Main(string[] args)
    {
        if (args.Length != 2 && args.Length != 3)
            throw new Exception("Pass prior disposable match9 recording, host oracle and optional browser order oracle");
        var record = JObject.Parse(File.ReadAllText(args[0]));
        var oracle = JObject.Parse(File.ReadAllText(args[1]));
        Check((bool?)record["syntheticDisposable"] == true && (bool)oracle["sourceExecuted"],
            "original disposable full-match and executed browser receipt");
        Check((bool)oracle["afterDcHidden"] && (bool)oracle["afterGhStillHidden"]
            && (bool)oracle["afterBotStillHidden"], "source dc excludes, gh/bot do not unhide");
        using var session = new Session("http://127.0.0.1:19192", 9);
        session.Generation = 1; session.Connected = true;
        var game = new Game(session); game.Pump(0);
        game.Accept((JObject)record["welcome"], 1);
        game.Accept((JObject)record["fullMatch"], 1.1);
        foreach (JObject frame in (JArray)record["world"]) game.Accept(frame, 1.2);
        game.Accept((JObject)record["self"], 1.3);
        Check(!game.Fatal && game.Playing && game.World.Ready && game.CompetitiveSupported
            && game.Matches.InMatch && game.Generation == game.Session.Generation,
            "actual recorded Node duel admitted into full installed Game");
        int mid = game.MatchMid, you = game.You;
        var match = game.Matches;
        var remote = (JObject)((JArray)record["fullMatch"]["ships"]).First(ship => (int)ship["id"] != you);
        var newcomer = CopyActor(remote, 88088, "Synthetic rival");
        // Original phantom() broadcasts dc immediately while add remains in ev.
        game.Accept(Frame(mid, Event("dc", new JArray(88088))), 1.4);
        Check(match.RevealedDecoy(88088) && !WingHas(match, 88088), "dc may precede accepted add");
        game.Accept(Frame(mid, Event("add", newcomer)), 1.5);
        Check(game.Ships.ContainsKey(88088) && match.LiveRows.Any(row => row.Id == 88088)
            && !WingHas(match, 88088), "source-revealed decoy excluded after current actor add");
        game.Accept(Frame(mid, Event("gh", 88088, 1)), 1.6);
        Check(match.RevealedDecoy(88088) && !WingHas(match, 88088), "gh is logoff, not dc/unreveal");
        game.Accept(Frame(mid, Event("bot", 88088, "Synthetic Bot")), 1.7);
        Check(match.LiveRows.Single(row => row.Id == 88088).Name == "Synthetic Bot"
            && !match.LiveRows.Single(row => row.Id == 88088).Human
            && game.Ships[88088].Human == false && !WingHas(match, 88088),
            "admitted bot identity changes but does not invent decoy reversal");
        game.Accept(Frame(mid - 1, Event("rem", 88088), Event("dc", new JArray(6))), 1.8);
        Check(game.Ships.ContainsKey(88088) && match.RevealedDecoy(88088), "wrong MID event cannot mutate actors");
        game.Session.Incoming.Enqueue(new InboundFrame(game.Generation - 1,
            Frame(mid, Event("dc", new JArray(8888)))));
        game.Pump(1.85);
        Check(!match.RevealedDecoy(8888) && game.Ships.ContainsKey(88088),
            "old transport generation frame never reaches accepted dc");
        match.RevealDecoys(new JArray(7777), game.Generation - 1, game.WorldEpoch, mid);
        match.RevealDecoys(new JArray(7777), game.Generation, game.WorldEpoch - 1, mid);
        Check(!match.RevealedDecoy(7777), "prior generation and epoch cannot classify decoys");
        var malformed = new JArray(7777, "bad");
        Reject(() => match.RevealDecoys(malformed, game.Generation, game.WorldEpoch, mid), "atomic malformed dc");
        Reject(() => match.RevealDecoys(new JArray(you), game.Generation, game.WorldEpoch, mid), "own pilot cannot become decoy");
        Reject(() => match.RevealDecoys(new JArray(2.5), game.Generation, game.WorldEpoch, mid), "fractional dc id");
        Reject(() => match.RevealDecoys(new JArray(true), game.Generation, game.WorldEpoch, mid), "boolean dc id");
        Reject(() => match.RevealDecoys(new JObject { ["id"] = 7 }, game.Generation, game.WorldEpoch, mid), "dc requires array");
        Check(!match.RemoveActor(new JValue(you), game.Generation, game.WorldEpoch, mid)
            && !match.BotActor(new JValue(you), new JValue("Fake bot"), game.Generation, game.WorldEpoch, mid),
            "local pilot cannot be replaced by rem/bot score identity");
        Reject(() => match.RevealDecoys(new JArray(100000000000L), game.Generation, game.WorldEpoch, mid), "oversized actor id");
        Check(!match.RevealedDecoy(7777) && WingHas(match, you), "rejected dc leaves current pilot/rows intact");
        game.Accept(Frame(mid, Event("rem", 88088)), 1.9);
        Check(!game.Ships.ContainsKey(88088) && !match.RevealedDecoy(88088)
            && !match.LiveRows.Any(row => row.Id == 88088), "rem retires identity and classification");
        game.Accept(Frame(mid, Event("add", newcomer)), 2);
        Check(WingHas(match, 88088) && match.LiveRows.Single(row => row.Id == 88088).Human,
            "reused id without new dc is not permanently decoy");
        var duplicate = CopyActor(remote, 88088, "Not accepted same-id add");
        game.Accept(Frame(mid, Event("add", duplicate)), 2.1);
        Check(match.LiveRows.Single(row => row.Id == 88088).Name == "Synthetic rival",
            "same-id add cannot replace admitted scoreboard identity");
        var badBot = new JArray("bot", 88088, JValue.CreateNull());
        Reject(() => match.BotActor(badBot[1], badBot[2], game.Generation, game.WorldEpoch, mid), "bot requires exact name");
        Check(match.LiveRows.Single(row => row.Id == 88088).Human, "bad bot cannot mutate identity");
        match.RevealDecoys(new JArray(88088), game.Generation, game.WorldEpoch, mid);
        game.Accept((JObject)record["fullEnd"], 2.2);
        Check(match.Finished != null && match.LiveRows == null && !match.RevealedDecoy(88088)
            && !game.Playing, "actual original Node over clears decoy and returns accepted result");
        Check(!match.RevealDecoys(new JArray(88088), game.Generation, game.WorldEpoch, mid),
            "late dc cannot reopen a finished result");
        var left = new CompetitiveMatchState(); left.Reset(2);
        left.Begin((JObject)record["fullMatch"], 2, 5, mid, you);
        left.RevealDecoys(new JArray(88088), 2, 5, mid);
        left.Abandon(); Check(left.LiveRows == null && !left.RevealedDecoy(88088), "left clears dc");
        Check(!left.RevealDecoys(new JArray(88088), 2, 5, mid), "left refuses later dc");
        left.Begin((JObject)record["fullMatch"], 2, 6, mid, you);
        Check(!left.RevealedDecoy(88088), "new match resets classifications");
        left.Reset(3); Check(!left.RevealedDecoy(88088), "reconnect resets dc");
        // Inbound malformed current-match event must fail closed at the installed
        // Game/Pump boundary, not leave previous flight or score permission live.
        using var badSession = new Session("http://127.0.0.1:19192", 9);
        badSession.Generation = 1; badSession.Connected = true;
        var badGame = new Game(badSession); badGame.Pump(0);
        badGame.Accept((JObject)record["welcome"], 1);
        badGame.Accept((JObject)record["fullMatch"], 1.1);
        foreach (JObject frame in (JArray)record["world"]) badGame.Accept(frame, 1.2);
        badGame.Accept((JObject)record["self"], 1.3);
        badSession.Incoming.Enqueue(new InboundFrame(1,
            Frame(badGame.MatchMid, Event("dc", new JArray(7777, "not an id")))));
        badGame.Pump(3);
        Check(badGame.Fatal && !badGame.Playing && badGame.Matches.LiveRows == null
            && !badGame.Matches.RevealedDecoy(7777), "malformed current dc fails closed via Game/Pump");
        using var defaultSession = new Session("http://127.0.0.1:19192", 2);
        Check(defaultSession.RequestedMinor == 2, "default2 remains distinct from opt-in match9");
        if (args.Length == 3) count += OrderChecks.Run(args[2]);
        Console.WriteLine("PASS " + count + " actual installed Game scoped dc/add/rem/bot and browser order checks");
    }
}
