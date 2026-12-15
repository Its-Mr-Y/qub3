using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class HapticGameChecks
{
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static void Main(string[] args)
    {
        var trace = (JArray)JObject.Parse(File.ReadAllText(args[0]))["trace"];
        using var session = new Session("http://127.0.0.1:1"); // never connect
        var game = new Game(session);
        game.Pump(0); // initialize accepted session generation without a socket
        var match = (JObject)trace.Select(x => x["message"]).First(x => (string)x["t"] == "match").DeepClone();
        game.Accept(match, 0);
        Check(game.Haptics.Current(game.Generation, game.WorldEpoch, game.MatchMid, game.You),
            "only accepted match establishes identity");
        int you = game.You;
        int remote = (int)((JArray)match["ships"]).OfType<JObject>().First(x => (int)x["id"] != you && (bool)x["alive"])["id"];
        JObject snap(int hp, bool alive, int? mid = null)
        {
            var frame = new JObject {
            ["t"] = "s", ["s"] = new JArray {
                new JArray(you,0,0,0,0,0,0,1,0,0,0,hp,0,alive ? 1 : 0,0,0,0,0,0,0,0,0)
            }
            };
            if (mid.HasValue) frame["mid"] = mid.Value;
            return frame;
        }
        var loading = snap(100, true);
        game.Accept(loading, .2);
        Check(game.Haptics.Pending == 0, "loading frame never enqueues haptic");
        foreach (JObject frame in trace.Select(x => x["message"]).OfType<JObject>())
            if ((string)frame["t"] == "nw") game.Accept((JObject)frame.DeepClone(), .5);
        Check(game.World.Ready, "real recorded world accepted");
        game.Accept(snap(100, true), 2.1);
        game.Accept(snap(40, true), 2.2);
        game.Accept(snap(100, true), 2.3);
        Check(game.Haptics.Pending == 1, "per-snapshot 100→40→100 does not erase accepted damage");
        Check(game.Haptics.TryTake(game.Generation, game.WorldEpoch, game.MatchMid, you, out var damaged)
            && damaged.Kind == "damage" && damaged.DurationMs == 120, "damage pulse admitted");
        game.Accept(snap(0, false, game.MatchMid + 1), 2.31);
        Check(game.Haptics.Pending == 0, "stale MID pulse suppressed even if original Game accepts snapshot");
        game.Accept(snap(100, true), 2.4);
        game.Accept(snap(0, false), 2.5);
        Check(game.Haptics.TryTake(game.Generation, game.WorldEpoch, game.MatchMid, you, out var fatalDamage)
            && fatalDamage.Kind == "damage", "fatal damage first");
        Check(game.Haptics.TryTake(game.Generation, game.WorldEpoch, game.MatchMid, you, out var death)
            && death.Kind == "death" && death.DurationMs == 500, "fatal death second");
        JObject kill(int killer, int victim, int? mid = null)
        {
            var frame = new JObject { ["t"] = "e", ["e"] = new JArray { new JArray("k", killer, victim) } };
            if (mid.HasValue) frame["mid"] = mid.Value;
            return frame;
        }
        game.Accept(kill(remote, you), 2.6);
        Check(game.Haptics.Pending == 0, "duplicate kill after dead snapshot cannot pulse");
        // Fresh accepted match renews scope and remote life; independent remote kill uses Death.Kill return.
        game.Accept((JObject)match.DeepClone(), 3);
        foreach (JObject frame in trace.Select(x => x["message"]).OfType<JObject>())
            if ((string)frame["t"] == "nw") game.Accept((JObject)frame.DeepClone(), 3.1);
        Check(game.World.Ready, "new match world ready");
        game.Accept(kill(you, remote, game.MatchMid + 1), 4);
        Check(game.Haptics.Pending == 0, "wrong-MID kill cannot pulse");
        // The legacy game consumes this remote's life, so refresh remote via authoritative match.
        game.Accept((JObject)match.DeepClone(), 5);
        foreach (JObject frame in trace.Select(x => x["message"]).OfType<JObject>())
            if ((string)frame["t"] == "nw") game.Accept((JObject)frame.DeepClone(), 5.1);
        game.Accept(kill(you, remote), 6);
        Check(game.Haptics.TryTake(game.Generation, game.WorldEpoch, game.MatchMid, you, out var win)
            && win.Kind == "kill" && win.DurationMs == 150, "accepted own remote kill");
        game.Accept(kill(you, remote), 6.1);
        Check(game.Haptics.Pending == 0, "Death.Kill duplicate guard prevents second pulse");
        game.Accept(snap(100, true), 6.2);
        game.Accept(kill(you, you), 6.3);
        Check(game.Haptics.TryTake(game.Generation, game.WorldEpoch, game.MatchMid, you, out var selfWin)
            && selfWin.Kind == "kill" && selfWin.DurationMs == 150, "self kill starts original kill pulse");
        Check(game.Haptics.TryTake(game.Generation, game.WorldEpoch, game.MatchMid, you, out var selfLoss)
            && selfLoss.Kind == "death" && selfLoss.DurationMs == 500, "self kill then death pulse");
        game.Accept(kill(you, you), 6.4);
        Check(game.Haptics.Pending == 0, "duplicate self kill has no pulse");
        game.Accept((JObject)match.DeepClone(), 7);
        foreach (JObject frame in trace.Select(x => x["message"]).OfType<JObject>())
            if ((string)frame["t"] == "nw") game.Accept((JObject)frame.DeepClone(), 7.1);
        game.Accept(snap(100, true), 8);
        game.Accept(snap(40, true), 8.1);
        Check(game.Haptics.Pending == 1, "accepted old-life damage pending");
        game.Accept(new JObject { ["t"] = "e", ["e"] = new JArray {
            new JArray("sp", you, 0, 0, 0, 0, 0, 0, 0, 2) } }, 8.2);
        Check(game.Predictor.Spawn == 2 && game.Haptics.OwnSpawn == 2 && game.Haptics.Pending == 0,
            "accepted own spawn retires previous life pending presentation");
        game.Accept(snap(100, true), 8.3);
        Check(game.Haptics.Pending == 0, "fresh spawn cannot play old damage");
        game.Accept(new JObject { ["t"] = "left" }, 9);
        Check(game.Haptics.Pending == 0, "left teardown clears pending pulses");
        Console.WriteLine("PASS actual Game accepted match/world/snapshot/kill hooks without socket or device");
    }
}
