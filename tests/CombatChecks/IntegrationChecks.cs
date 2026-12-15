using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class IntegrationChecks
{
    static int checks;

    static void Check(bool yes, string label)
    {
        checks++;
        if (!yes)
            throw new Exception("game pump: " + label);
    }

    static void Pump(Session s, Game g, JObject frame, double now)
    {
        s.Incoming.Enqueue(new InboundFrame(s.Generation, frame));
        g.Pump(now);
        Check(!g.Fatal, "accepted " + frame["t"] + " " + g.ProtocolFault);
    }

    public static void Run()
    {
        var fixture = JObject.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "session-fixture.json"))
        );
        using (var s = new Session("http://127.0.0.1:18092", 4))
        {
            s.Connected = true;
            var g = new Game(s);
            Pump(s, g, (JObject)fixture["welcome"], 1);
            Check(g.CombatFireSupported, "1.4 capability from welcome");
            Pump(s, g, (JObject)fixture["match"], 2);
            Check(
                g.Death.HasShip && g.You == 7 && !g.Playing,
                "match identity without flight readiness"
            );
            // The recorded session omits voxel download. Mark just the world as downloaded,
            // then exercise the real Game.Pump dispatch; not a socket/server simulation.
            g.World.Ready = true;
            foreach (JObject row in (JArray)fixture["beforeSnapshot"])
                Pump(s, g, row, 3);
            Check(
                g.Combat.BoltCount == 0 && g.Combat.BeamCount == 0,
                "no fire fabricated before server events"
            );
            g.Playing = true;
            Pump(s, g, (JObject)fixture["aliveSnapshot"], 4);
            Check(g.LocalAlive && !g.Death.Show, "alive sample read from server");
            Check(
                g.ShotMilliseconds(4) == 199870,
                "first accepted snapshot sets history timestamp"
            );
            Pump(s, g, (JObject)fixture["events"], 4.1);
            Check(
                g.Combat.BoltCount == 1 && g.Combat.BeamCount == 1,
                "server f/bz events accepted after match"
            );
            Check(
                g.Death.Killer == "Rival" && !g.Death.HasCountdown,
                "kill waits for server timer"
            );
            Pump(s, g, (JObject)fixture["snapshot"], 4.2);
            Check(
                g.Death.Show && g.Death.Seconds == 5.01,
                "timer from server dead row, never locally decremented"
            );
            Pump(s, g, (JObject)fixture["spawn"], 4.3);
            Check(
                g.Death.Alive
                    && !g.Death.Show
                    && g.Combat.BoltCount == 0
                    && g.Combat.BeamCount == 0,
                "own sp clears visuals and death presentation"
            );
            Pump(s, g, (JObject)fixture["staleSpawn"], 4.4);
            Check(
                g.Death.Alive && g.Death.Spawn == 2,
                "old spawn cannot restore stale presentation"
            );
            Pump(s, g, (JObject)fixture["left"], 5);
            Check(!g.Playing && !g.Death.HasShip && g.Combat.BoltCount == 0, "left teardown");
        }
        Console.WriteLine(
            "PASS " + checks + " recorded 1.4 frame pump assertions (download scaffold; no socket)"
        );
    }
}
