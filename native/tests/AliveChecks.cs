using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class AliveChecks
{
    static int checks;

    static void Check(bool ok, string name)
    {
        checks++;
        if (!ok)
            throw new Exception(name);
    }

    static void Main(string[] args)
    {
        var trace = (JArray)JObject.Parse(File.ReadAllText(args[0]))["trace"];
        JObject match = (JObject)
            trace.Select(x => x["message"]).First(x => (string)x["t"] == "match").DeepClone();
        using var session = new Session("http://127.0.0.1:1");
        var game = new Game(session);
        Check(!game.LocalAlive, "unknown local alive fails silent");
        game.Accept(match, 0);
        Check(game.LocalAlive, "initial match alive does not wait for HP snapshot");
        int you = game.You;
        void Snapshot(int flags, int hp)
        {
            // Full original22-column snapshot; row15 is the authoritative respawn countdown.
            var row = new JArray(
                you,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                0,
                0,
                0,
                hp,
                0,
                flags,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0
            );
            game.Accept(
                new JObject
                {
                    ["t"] = "s",
                    ["s"] = new JArray { row },
                },
                1
            );
        }
        // Sector admission now rejects snapshots until its actual world is assembled.
        Snapshot(0, 700);
        Check(
            game.LocalAlive && game.Hp == 0,
            "loading snapshot must not update old world presentation"
        );
        void LoadRecordedWorld()
        {
            foreach (JObject frame in trace.Select(x => x["message"]).OfType<JObject>())
                if ((string)frame["t"] == "nw")
                    game.Accept((JObject)frame.DeepClone(), .5);
            Check(game.World.Ready, "actual recorded world accepted before snapshot assertions");
        }
        LoadRecordedWorld();
        Snapshot(0, 700);
        Check(!game.LocalAlive && game.Hp == 700, "alive bit clears despite positive HP");
        session.Connected = true; // Synthetic transport, no socket: exercise actual Game.Step gate.
        game.Playing = true;
        long before = game.Predictor.Sequence;
        game.Step(new Command { Throttle = .8 });
        Check(
            game.Predictor.Sequence == before,
            "dead server flag prevents pending-input growth and false reconnect"
        );
        Snapshot(1, 0);
        Check(game.LocalAlive && game.Hp == 0, "alive bit sets despite zero HP");
        game.Step(new Command { Throttle = .8 });
        Check(
            game.Predictor.Sequence == before + 1,
            "authoritative alive flag permits normal prediction despite HP zero"
        );
        Snapshot(129, 0);
        Check(game.LocalAlive, "local cloak does not make local pilot dead");
        void Event(JArray e) =>
            game.Accept(
                new JObject
                {
                    ["t"] = "e",
                    ["e"] = new JArray { e },
                },
                2
            );
        Event(new JArray("k", you, 999));
        Check(game.LocalAlive, "remote kill does not clear local alive");
        Event(new JArray("k", 999, you));
        Check(!game.LocalAlive, "local kill victim is event index2");
        Event(new JArray("sp", you, 0, 0, 0, 0, 0, 0, 1, 2));
        Check(game.LocalAlive, "local spawn restores alive");
        Event(new JArray("rem", you));
        Check(!game.LocalAlive, "local removal clears alive");
        game.Accept(match, 3);
        game.Accept(new JObject { ["t"] = "left" }, 4);
        Check(!game.LocalAlive, "left clears alive");
        foreach (JObject ship in (JArray)match["ships"])
            if ((int)ship["id"] == you)
                ship["alive"] = false;
        game.Accept(match, 5);
        Check(!game.LocalAlive, "dead match initializes false");
        LoadRecordedWorld();
        Snapshot(1, 1);
        Check(game.LocalAlive, "live snapshot before generation reset is nonvacuous");
        game.Pump(6);
        Check(!game.LocalAlive, "transport generation reset clears presentation");
        Console.WriteLine(
            "PASS: "
                + checks
                + " actual Core local alive presentation checks (not predicted death animation)"
        );
    }
}
