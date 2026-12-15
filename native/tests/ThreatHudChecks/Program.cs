using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class Program
{
    static int checks;
    static void Check(bool v, string r) { checks++; if (!v) throw new Exception(r); }
    static void Main()
    {
        var t = new ThreatHud();
        Check(t.Warning(true, false) == "", "quiet");
        t.AcceptSelf(JArray.Parse("[3]"), JValue.CreateString("x"));
        Check(t.Warning(true, false) == "LOCKED ON", "single lock");
        t.AcceptSelf(JArray.Parse("[3,4]"), new JValue(9));
        Check(t.Warning(true, false) == "LOCKED ON ×2" && t.OwnLock == 9, "multi lock + own lock");
        Check(t.Warning(false, false) == "" && t.Warning(true, true) == "", "dead/tutorial suppressed");
        t.AcceptSelf(null, null);
        Check(t.LockCount == 2, "absent fields keep state");
        t.AcceptSelf(new JArray(), null);
        Check(t.Warning(true, false) == "", "empty clears");
        t.OwnHit(true, 10);
        Check(t.HitWeak && t.HitUntil == 10 + ThreatHud.HitSeconds && t.HitSerial == 1, "hit marker");
        t.RequestShake(.15); t.RequestShake(.05);
        Check(t.TakeShake() == .15 && t.TakeShake() == 0, "shake");
        var s = new DamageCameraShake();
        s.Raise(.15);
        var scope = new DamageCameraShake.Scope(1, 1, 1, 1, 1);
        s.Frame(scope, true, false, 100, 100, .01, false, false);
        Check(s.Intensity > .1, "raised shake applied");
        t.Reset();
        Check(!t.Missile && t.LockCount == 0, "reset");

        // Coalesced damage event updates an earlier entry (not Count - 1) and must still fire OwnHit.
        var session = new Session("http://127.0.0.1:1", 4) { Generation = 2, Connected = true };
        var game = new Game(session);
        void Deliver(JObject packet, double now)
        {
            session.Incoming.Enqueue(new InboundFrame(session.Generation, packet));
            game.Pump(now);
        }
        var welcome4 = new JObject
        {
            ["t"] = "welcome", ["id"] = "p1",
            ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = 4,
                ["features"] = new JArray("hub-flight", "account-cookie", "world-chunks", "ack-replay", "hub-docking", "hub-services", "account-naming", "sector-travel", "combat-fire") },
            ["prof"] = new JObject { ["callsign"] = "P1", ["credits"] = 0, ["tradeSeq"] = 0, ["cargo"] = new JObject(), ["vault"] = new JObject(), ["lo"] = new JObject { ["hull"] = "fighter", ["wep"] = "laser", ["wep2"] = "laser", ["shd"] = "adaptive", ["paint"] = 0, ["trim"] = 0, ["gearPaint"] = 0, ["eng"] = 0, ["skin"] = "", ["trail"] = "" } }
        };
        Deliver(welcome4, 1);
        var lo = new JObject { ["hull"] = "fighter", ["wep"] = "kinetic", ["wep2"] = "laser", ["shd"] = "deflector", ["paint"] = 0, ["trim"] = 0, ["gearPaint"] = 0, ["eng"] = 0, ["skin"] = "", ["trail"] = "" };
        var match4 = new JObject
        {
            ["t"] = "match", ["mid"] = 1, ["mode"] = "haven", ["sector"] = "haven", ["you"] = 7, ["seed"] = 1, ["sc"] = new JArray(0, 0), ["time"] = 0, ["cd"] = 0, ["goal"] = 0,
            ["nativeFlight"] = new JObject { ["speed"] = 76, ["turn"] = 2.35, ["radius"] = 3.8, ["handling"] = new JObject { ["brake"] = 1, ["turn"] = 1 }, ["hub"] = false, ["free"] = 0, ["boosting"] = false, ["landingHeight"] = 3.8 },
            ["ships"] = new JArray(
                new JObject { ["id"] = 7, ["team"] = 0, ["name"] = "P1", ["sp"] = 1, ["lo"] = lo.DeepClone(), ["p"] = new JArray(0, 0, 0), ["v"] = new JArray(0, 0, 0), ["q"] = new JArray(0, 0, 0, 1), ["alive"] = true, ["thr"] = 0 },
                new JObject { ["id"] = 9, ["team"] = 1, ["name"] = "Target", ["sp"] = 1, ["lo"] = lo.DeepClone(), ["p"] = new JArray(100, 0, 0), ["v"] = new JArray(0, 0, 0), ["q"] = new JArray(0, 0, 0, 1), ["alive"] = true, ["thr"] = 0, ["st"] = new JObject { ["hp"] = 500, ["mhp"] = 500, ["sh"] = 300, ["msh"] = 300 } }
            )
        };
        Deliver(match4, 2);
        game.World.Ready = true; game.Playing = true;
        Deliver(new JObject { ["t"] = "s", ["ts"] = 3000, ["sc"] = new JArray(0, 0), ["tm"] = 0, ["cd"] = 0,
            ["s"] = new JArray(
                new JArray(7, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 500, 300, 1, 0, 0),
                new JArray(9, 100, 0, 0, 0, 0, 0, 1, 0, 0, 0, 500, 300, 1, 0, 0)) }, 3);
        Deliver(new JObject { ["t"] = "e", ["e"] = new JArray { new JArray("dm", 7, 9, 17, 0) } }, 3.10);
        Deliver(new JObject { ["t"] = "e", ["e"] = new JArray { new JArray("dm", 7, 9, 19, 1) } }, 3.15);
        long serialBefore = game.Threat.HitSerial;
        Check(game.DamageNumbers.Count == 2 && serialBefore == 2, "two distinct slot damage popups");
        Deliver(new JObject { ["t"] = "e", ["e"] = new JArray { new JArray("dm", 7, 9, 21, 0) } }, 3.25);
        Check(game.DamageNumbers.Count == 2 && game.Threat.HitSerial == serialBefore + 1
            && game.Threat.HitUntil == 3.25 + ThreatHud.HitSeconds && game.Threat.HitWeak,
            "coalesced earlier popup still triggers OwnHit with weak color");
        session.Dispose();
        Console.WriteLine("ThreatHudChecks OK " + checks);
    }
}
