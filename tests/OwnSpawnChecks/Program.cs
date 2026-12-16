using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Program
{
    static int assertions, scenarios, steps, packets;
    public static void Need(bool yes, string message)
    {
        assertions++;
        if (!yes) throw new InvalidOperationException(message);
    }
    static void Lifecycle(int minor, int seed)
    {
        using var h = new Fixture(minor);
        h.Aligned(1, "initial");
        h.Self(3, 0);
        h.Aligned(3, "higher self m");
        h.Spawn(1, 3);
        h.Aligned(3, "duplicate event");
        h.Spawn(1, 2);
        h.Aligned(3, "stale event after m");
        h.Spawn(1, 4);
        h.Aligned(4, "accepted spawn event");
        Need(h.Game.LocalAlive && h.Game.Playing && h.Game.World.Ready, "new spawn retains already admitted readiness");
        h.Self(4, 0);
        h.Snapshot();
        for (int i = 0; i < 36; i++)
        {
            long previous = h.Game.Predictor.Sequence;
            h.Step(Math.Sin(seed * .1 + i * .03) * .01);
            long seq = h.Game.Predictor.Sequence;
            Need(seq > previous, "ordinary step admitted");
            steps++;
            if (i % 3 == 0) h.Self(4, seq);
            else if (i % 3 == 1) h.Self(4, seq + 1); // Future ACK must not admit a new identity.
            else h.Self(3, 0);
            if (i % 4 == 0) h.Spawn(1, 4);
            if (i % 9 == 0) h.Spawn(1, 1);
            h.Aligned(4, "steady rejected/duplicate lifecycle");
        }
        h.Spawn(2, 55);
        Need(h.Game.Ships[2].ScopeSpawn == 55, "remote spawn policy unchanged");
        h.Events(new JArray("k", 2, 1));
        long deadSeq = h.Game.Predictor.Sequence;
        h.Step(0);
        Need(h.Game.Predictor.Sequence == deadSeq && !h.Game.LocalAlive, "dead input not admitted");
        h.Self(6, 0);
        h.Aligned(6, "new self m while dead");
        Need(!h.Game.LocalAlive, "metadata does not grant life");
        h.Spawn(1, 7);
        h.Aligned(7, "new spawn after death");
        Need(h.Game.LocalAlive && h.Game.Playing && h.Game.World.Ready, "respawn retains already admitted readiness");
        h.Self(7, 0);
        h.Snapshot();
        h.Step(.01);
        steps++;
        h.Match(10, false);
        h.Self(11, 0);
        h.Aligned(10, "world unready rejects m");
        h.World();
        h.Self(11, 0);
        h.Aligned(11, "world ready admits m");
        h.Put(h.Message(99, 0), h.Session.Generation - 1);
        h.Aligned(11, "old generation ignored");
        h.Events(new JArray("rem", 1));
        h.Self(12, 0);
        Need(!h.Game.Ships.ContainsKey(1), "missing own actor not synthesized");
        h.Session.Generation++;
        h.Pump();
        Need(h.Game.Ships.Count == 0 && !h.Game.LocalAlive && !h.Game.Playing, "generation reset clears state");
        h.Welcome();
        h.Match(20, true);
        h.Self(20, 0);
        h.Aligned(20, "new generation");
        packets += h.InputPackets;
        scenarios++;
    }
    static void ReadinessGuards(int minor)
    {
        using var h = new Fixture(minor);
        h.Match(10, false);
        Need(!h.Game.Playing && !h.Game.World.Ready, "new match waits for world and self state");
        h.Spawn(1, 11);
        Need(h.Game.LocalAlive && !h.Game.Playing, "spawn alone does not grant readiness");
        long seq = h.Game.Predictor.Sequence;
        int sent = h.InputPackets;
        h.Step(.01);
        Need(h.Game.Predictor.Sequence == seq && h.InputPackets == sent,
            "unready world blocks prediction and serialized input after spawn");
        h.Self(11, 0);
        Need(!h.Game.Playing, "self state before world cannot grant readiness");
        h.World();
        h.Step(.01);
        Need(!h.Game.Playing && h.Game.Predictor.Sequence == seq && h.InputPackets == sent,
            "world completion still waits for accepted self state");
        h.Self(11, 0);
        Need(h.Game.Playing && h.Game.LocalAlive, "world plus accepted self state grants readiness");
        h.Step(.01);
        Need(h.Game.Predictor.Sequence > seq && h.InputPackets > sent,
            "ordinary input resumes only after both readiness facts");
        steps++;
        packets += h.InputPackets;
        scenarios++;
    }
    static void RegistrationGuards(int minor)
    {
        foreach (string kind in new[] { "actor-reference", "world-reference", "generation", "epoch", "mid",
            "actor-id", "unknown-spawn", "contradictory-spawn", "after-rem" })
        {
            using var h = new Fixture(minor);
            var old = h.Game.Ships[1];
            // Deliberate typed public-fixture corruption, NOT accepted network provenance.
            switch (kind)
            {
                case "actor-reference":
                    h.Game.Ships[1] = new RemoteShip
                    {
                        Id = 1, Team = 0, Hull = old.Hull, Loadout = old.Loadout,
                        ScopeGeneration = old.ScopeGeneration, ScopeWorldEpoch = old.ScopeWorldEpoch,
                        ScopeMid = old.ScopeMid, ScopeSpawn = 1
                    };
                    break;
                case "world-reference":
                    h.Game.World = new World { Ready = true };
                    h.Game.Predictor.World = h.Game.World;
                    break;
                case "generation": old.ScopeGeneration++; break;
                case "epoch": old.ScopeWorldEpoch++; break;
                case "mid": old.ScopeMid++; break;
                case "actor-id": old.Id = 2; break;
                case "unknown-spawn": old.ScopeSpawn = -1; break;
                case "contradictory-spawn": old.ScopeSpawn = 9; break;
                case "after-rem":
                    h.Events(new JArray("rem", 1));
                    h.Game.Ships[1] = old;
                    break;
            }
            var actor = h.Game.Ships[1];
            int retained = actor.ScopeSpawn;
            h.Self(3, 0);
            Need(h.Game.Predictor.Spawn == 3, "existing m admission under fixture corruption");
            Need(actor.ScopeSpawn == retained, "registration guard " + kind);
            scenarios++;
        }
        using (var h = new Fixture(minor))
        {
            h.Game.Ships[1].ScopeSpawn = 9;
            h.Self(1, 0);
            Need(h.Game.Ships[1].ScopeSpawn == 9, "same-spawn ACK is not a hot corruption repair");
            scenarios++;
        }
        using (var h = new Fixture(minor))
        {
            h.Events(new JArray("rem", 1));
            h.Events(new JArray("add", Fixture.Info(1, 3)));
            h.Self(3, 0);
            h.Aligned(3, "actual own re-add at incoming spawn");
            h.Self(4, 0);
            h.Aligned(4, "re-add registers future bind");
            scenarios++;
        }
        foreach (bool idAsString in new[] { false, true })
        {
            using var h = new Fixture(minor);
            h.Events(new JArray("rem", 1));
            var info = Fixture.Info(1, 1);
            if (idAsString) info["id"] = "1";
            else info["sp"] = "1";
            if (idAsString && minor >= 3)
            {
                h.Session.Incoming.Enqueue(new InboundFrame(h.Session.Generation,
                    new JObject { ["t"] = "e", ["e"] = new JArray(new JArray("add", info)) }));
                h.Game.Pump(30);
                Need(h.Game.Fatal && !h.Game.Playing, "typed actor-id boundary rejects string on minors3–5");
                scenarios++;
                continue;
            }
            h.Events(new JArray("add", info));
            int before = h.Game.Ships[1].ScopeSpawn;
            h.Self(3, 0);
            Need(h.Game.Predictor.Spawn == 3, "legacy parse remains accepted");
            Need(h.Game.Ships[1].ScopeSpawn == before, "untyped registration not upgraded to known provenance");
            scenarios++;
        }
    }
    static int Main()
    {
        try
        {
            foreach (int minor in new[] { 2, 3, 4, 5 })
            {
                for (int seed = 0; seed < 12; seed++) Lifecycle(minor, seed);
                ReadinessGuards(minor);
                RegistrationGuards(minor);
            }
            Console.WriteLine($"PASS OwnSpawnChecks: {assertions} assertions, {scenarios} scenarios, {steps} admitted steps, {packets} serialized inputs");
            Console.WriteLine("Actual installed all-Core sources; controlled offline frames, not Unity/server/browser/player acceptance.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
