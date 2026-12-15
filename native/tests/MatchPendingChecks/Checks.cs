using System;
using System.Collections.Concurrent;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class Checks
{
    static int checks;
    static void Ok(bool valid, string label)
    { checks++; if (!valid) throw new Exception(label); }
    static void Set(Game game, string name, object value)
    {
        var type = typeof(Game);
        var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (field != null) { field.SetValue(game, value); return; }
        type.GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .GetSetMethod(true).Invoke(game, new[] { value });
    }
    static int Count(Session session) =>
        ((ConcurrentQueue<string>)typeof(Session).GetField("outgoing", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(session)).Count;
    static JObject Lobby(string mode, int n = 1, bool cancel = false) =>
        new JObject { ["t"] = "lobby", ["mode"] = mode, ["n"] = n, ["in"] = 0, ["cancel"] = cancel };
    static JObject Offer(string id, bool incoming = true) => new JObject { ["t"] = "dueloffer",
        ["offer"] = new JObject { ["id"] = id, ["from"] = incoming ? "Other" : "Synthetic", ["to"] = incoming ? "Synthetic" : "Other",
            ["incoming"] = incoming } };
    static void Main()
    {
        using var session = new Session("http://127.0.0.1:19192", 9); // no connect, request or socket
        session.Generation = 1; session.Connected = true;
        var game = new Game(session); game.Pump(0);
        Set(game, "CompetitiveSupported", true);
        Set(game, "LocalAlive", true);
        Set(game, "matchMid", 42); Set(game, "worldEpoch", 7L);
        game.Welcomed = true; game.Playing = true; game.Callsign = "Synthetic";
        game.Sector = "hub"; game.World.Ready = true;
        game.Matches.Reset(1);
        int n = Count(session);
        Ok(game.MatchControl("queue", "tdm", requestNow: 0), "first queue send");
        Ok(Count(session) == ++n && game.Matches.PendingAction == "queue" && !game.Matches.Queued,
            "pending is never a queued fact");
        Ok(!game.MatchControl("queue", "tdm", requestNow: .01) && !game.MatchControl("practice", "tdm", requestNow: .1)
            && Count(session) == n, "rapid input emits only once");
        game.Matches.AcknowledgeLobby(Lobby("tdm"), 0, 7, 42);
        game.Matches.AcknowledgeLobby(Lobby("tdm"), 1, 6, 42);
        game.Matches.AcknowledgeLobby(Lobby("tdm"), 1, 7, 41);
        Ok(game.Matches.PendingAction == "queue", "stale scopes cannot clear pending");
        game.Accept(Lobby("dom"), .2);
        Ok(game.Matches.PendingAction == "queue", "mismatched mode cannot resolve queue");
        game.Accept(Lobby("tdm"), .3);
        Ok(game.Matches.Queued && game.Matches.PendingAction == null, "authoritative queued receipt resolves");
        Ok(!game.MatchControl("queue", "tdm") && !game.MatchControl("practice", "tdm")
            && Count(session) == n, "already queued cannot queue or practice again");
        Ok(game.MatchControl("cancel", requestNow: 1) && Count(session) == ++n, "cancel one send");
        Ok(!game.MatchControl("cancel", requestNow: 1.1) && Count(session) == n, "cancel held suppresses duplicates");
        game.Accept(Lobby("tdm"), 1.2);
        Ok(game.Matches.PendingAction == "cancel", "stale queued lobby not cancel receipt");
        game.Accept(Lobby(null, 0, true), 1.3);
        Ok(!game.Matches.Queued && game.Matches.PendingAction == null, "cancel receipt retires local flight");
        Ok(game.MatchControl("practice", "dom", requestNow: 2) && Count(session) == ++n,
            "practice one request");
        game.Accept(new JObject { ["t"] = "note", ["msg"] = "Other ordinary station note" }, 2.1);
        Ok(game.Matches.PendingAction == "practice", "unrelated note cannot release pending");
        game.Accept(new JObject { ["t"] = "note", ["msg"] = "Practice takes parties of up to 5." }, 2.2);
        Ok(game.Matches.PendingAction == null && !game.Matches.InMatch, "exact practice refusal not invented match");
        Ok(game.MatchControl("queue", "solo", requestNow: 10) && Count(session) == ++n, "new solo request");
        Ok(!game.MatchControl("retry", requestNow: 17.99) && Count(session) == n, "no premature retry");
        Ok(game.MatchControl("retry", requestNow: 18.01) && Count(session) == ++n
            && game.Matches.PendingRetries == 1, "one explicit bounded retry");
        Ok(!game.MatchControl("retry", requestNow: 27) && Count(session) == n, "no second retry");
        game.Accept(new JObject { ["t"] = "note", ["msg"] = "Leave your party to search for ranked 1v1." }, 27.1);
        Ok(game.Matches.PendingAction == null && !game.Matches.Queued, "solo refusal retires pending only");
        var target = new RemoteShip { Id = 9, Name = "Other", Human = true, SnapshotFlags = 1 };
        game.Ships[target.Id] = target;
        Ok(game.MatchControl("duelchallenge", pilot: 9, requestNow: 30) && Count(session) == ++n,
            "challenge one send");
        Ok(!game.MatchControl("duelchallenge", pilot: 9, requestNow: 30.1) && Count(session) == n,
            "challenge repeated input refused");
        game.Accept(new JObject { ["t"] = "note", ["msg"] = "That pilot is no longer available." }, 30.2);
        Ok(game.Matches.PendingAction == null && game.Matches.Challenge == null, "challenge refusal");
        Ok(game.MatchControl("duelchallenge", pilot: 9, requestNow: 31) && Count(session) == ++n,
            "challenge can send after refusal");
        var mismatched = Offer("aaaaaaaaaaaaaaaaaaaaaaaa", incoming: false);
        mismatched["offer"]["to"] = "Unrelated";
        game.Accept(mismatched, 31.1);
        Ok(game.Matches.PendingAction == "duelchallenge", "other pilot offer cannot clear pending");
        game.Accept(Offer("bbbbbbbbbbbbbbbbbbbbbbbb", incoming: false), 31.2);
        Ok(game.Matches.PendingAction == null && game.Matches.Challenge != null,
            "matching outgoing offer from Node resolves");
        Ok(game.MatchControl("duelcancel", requestNow: 32) && Count(session) == ++n, "cancel offer one send");
        Ok(!game.MatchControl("duelcancel", requestNow: 32.1) && Count(session) == n, "cancel offer duplicate blocked");
        game.Accept(new JObject { ["t"] = "dueloffer", ["offer"] = JValue.CreateNull(),
            ["msg"] = "Challenge declined or cancelled." }, 32.2);
        Ok(game.Matches.PendingAction == null && game.Matches.Challenge == null, "matching offer cancellation");
        game.Accept(Offer("cccccccccccccccccccccccc", incoming: true), 33);
        Ok(game.MatchControl("duelaccept", requestNow: 33.1) && Count(session) == ++n, "accept duel one send");
        game.Accept(new JObject { ["t"] = "dueloffer", ["offer"] = JValue.CreateNull(), ["msg"] = "" }, 33.2);
        Ok(game.Matches.PendingAction == "duelaccept", "empty clearDuel is not an accepted match");
        Ok(!game.MatchControl("duelaccept", requestNow: 33.3) && Count(session) == n,
            "duel accept duplicate blocked while awaiting match");
        game.Matches.Abandon();
        Ok(game.Matches.PendingAction == null, "world/scope reset clears local flight");
        Ok(game.MatchControl("queue", "tdm", requestNow: 40), "new scope request");
        session.Generation = 2; game.Pump(40.1);
        Ok(game.Matches.PendingAction == null && !game.MatchControl("retry", requestNow: 60),
            "disconnect/new generation invalidates old local request");
        Console.WriteLine("PASS match pending fake-session sends/scopes " + checks + " assertions, no network");
    }
}
