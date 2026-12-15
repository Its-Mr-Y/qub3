// Package-free actual Core Game + Newtonsoft fixture: no Unity Editor, socket or player.
using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Program
{
    static int checks;
    static void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
    // Exact source32 Editor helper spelling. JArray(JArray) is COPY, not nested!
    static JObject Envelope(Game game, JArray row) => new JObject
    {
        ["t"] = "e", ["mid"] = game.MatchMid, ["e"] = new JArray { row }
    };
    static JObject Info(int id, JObject lo) => new JObject
    {
        ["id"] = id, ["team"] = 107, ["name"] = "Actor dispatch " + id,
        ["alive"] = true, ["sp"] = 1, ["p"] = new JArray(id,0,0),
        ["v"] = new JArray(0,0,0), ["q"] = new JArray(0,0,0,1),
        ["thr"] = 0, ["lo"] = lo.DeepClone(),
        ["st"] = new JObject { ["hp"] = 100, ["sh"] = 0, ["visualHp"] = 100 },
    };
    static void Snapshot(Game game, double seconds)
    {
        var rows = new JArray();
        foreach (int id in new[] { 41, 42, 43 })
            rows.Add(new JArray(id, id,0,0, 0,0,0,1, 0,0,0,100,0,1, 0,0,0,0,0,0,0,0));
        game.Accept(new JObject { ["t"] = "s", ["ts"] = seconds * 1000,
            ["s"] = rows }, seconds);
    }
    static void Main()
    {
        using var session = new Session("http://127.0.0.1:1",4);
        session.Connected = true; // offline scaffold; never Connect
        var world = new World { Ready = true, Sector = "hub" };
        var game = new Game(session); game.Pump(1);
        game.Accept(new JObject
        {
            ["t"] = "welcome", ["pid"] = "editor-fixture", ["prof"] = new JObject { ["callsign"] = "Editor" },
            ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = 4,
                ["features"] = new JArray("hub-docking","sector-travel","combat-fire") },
        },1);
        var lo = new JObject { ["hull"] = "fighter", ["wep"] = "laser",
            ["paint"] = 2, ["trim"] = 6, ["eng"] = 0 };
        game.Accept(new JObject
        {
            ["t"] = "match", ["mid"] = 20261212, ["mode"] = "hub", ["sector"] = "hub",
            ["you"] = 41, ["ships"] = new JArray { Info(41,lo), Info(42,lo), Info(43,lo) },
            ["nativeFlight"] = new JObject { ["speed"] = 80, ["turn"] = 1, ["radius"] = 3,
                ["hub"] = true, ["boosting"] = false, ["free"] = 0,
                ["handling"] = new JObject { ["turn"] = 1, ["brake"] = 1 } },
        },1);
        game.World = world; game.Predictor.World = world; game.Playing = true;
        Snapshot(game,2);
        Check(game.TryRemotePose(42,2.01,out _),"pre-event current remote pose");
        var changed = (JObject)lo.DeepClone(); changed["trim"] = 22;
        var limits = new JObject { ["hp"] = 100, ["sh"] = 0, ["visualHp"] = 100 };
        var cases = new[]
        {
            new JArray("lo",42,changed.DeepClone(),null,null,limits),
            new JArray("livery",42,"skill-mining"),
            new JArray("add",Info(42,lo)),
        };
        foreach (var row in cases)
        {
            var oldFlat = new JArray(row);
            var correct = (JArray)Envelope(game,row)["e"];
            Check(oldFlat[0] is JValue && correct.Count == 1 && correct[0] is JArray,
                "actual Newtonsoft old copy vs new nested row " + row[0]);
            bool rejected = false;
            try { foreach (JArray e in oldFlat) { } }
            catch (InvalidCastException) { rejected = true; }
            Check(rejected,"actual Game event-loop JArray row cast rejects flat old constructor " + row[0]);
            int visited = 0;
            foreach (JArray e in correct) { Check(ReferenceEquals(e,row),"actual nested row identity"); visited++; }
            Check(visited==1,"exactly one well-formed event row");
        }
        game.Accept(Envelope(game,cases[0]),2.76);
        Check(JToken.DeepEquals(game.Ships[42].Loadout,changed)
            && game.Ships[42].Hp==-1 && !game.TryRemotePose(42,2.76,out _),
            "actual Game Core accepted lo and invalidated prior remote pose");
        Snapshot(game,2.765);
        Check(game.TryRemotePose(42,2.767,out _),"fresh typed snapshot restored scoped remote pose");
        game.Accept(Envelope(game,new JArray("lo",42,lo.DeepClone(),null,null,limits)),2.78);
        Check(JToken.DeepEquals(game.Ships[42].Loadout,lo) && game.Ships[42].Hp==-1,
            "actual Game Core accepted original lo restore");
        Snapshot(game,2.785);
        game.Accept(Envelope(game,cases[1]),2.82);
        Check(game.Ships[42].Livery=="skill-mining","actual Game Core accepted livery");
        game.Accept(Envelope(game,new JArray("livery",42,null)),2.84);
        Check(game.Ships[42].Livery==null,"actual Game Core accepted livery clear");
        var prior=game.Ships[42];
        game.Accept(Envelope(game,cases[2]),2.87);
        Check(!ReferenceEquals(prior,game.Ships[42]) && game.Ships[42].ScopeMid==game.MatchMid,
            "actual Game Core current-MID same-id add establishes NEW scoped actor");
        Snapshot(game,2.88);
        Check(game.TryRemotePose(42,2.89,out _),"new admitted same-id actor has a typed scoped pose");
        Console.WriteLine("PASS source32 actual Newtonsoft envelopes + Core Game accepted lo/livery/add: "
            + checks + " assertions; old flat copy constructor rejected; no Unity Editor/player/network");
    }
}
