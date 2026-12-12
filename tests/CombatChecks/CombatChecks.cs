using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

class CombatChecks
{
    static int checks;

    static void Check(bool ok, string label)
    {
        checks++;
        if (!ok)
            throw new Exception(label);
    }

    static void Near(double x, double y, string label) =>
        Check(Math.Abs(x - y) < 1e-8, label + " " + x + "/" + y);

    static RemoteShip Ship(string weapon) =>
        new RemoteShip
        {
            Id = 9,
            Hull = "fighter",
            Loadout = JObject.Parse(
                "{\"hull\":\"fighter\",\"wep\":\"" + weapon + "\",\"wep2\":\"laser\"}"
            ),
            Samples =
            {
                new RemoteSample
                {
                    Q = Q4.Identity,
                    P = new V3(1e9, 0, 0),
                    Alive = true,
                },
            },
        };

    public static void Run()
    {
        var oracle = JObject.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "combat-oracle.json"))
        );
        foreach (var row in (JArray)oracle["weapons"])
        {
            var w = (string)row["name"];
            var map = new Dictionary<int, RemoteShip> { [9] = Ship(w) };
            var c = new CombatPresentation();
            Check(CombatPresentation.WeaponOf(map[9].Loadout, 0, out var kind), "known " + w);
            var style = CombatPresentation.Styles[(int)kind];
            Check(style.Color == (int)row["color"], "color " + w);
            Near(style.Size, (double)row["size"], "size " + w);
            if (w == "laser")
            {
                Near(CombatPresentation.BeamLife, (double)row["life"], "beam TTL");
                c.Accept(JArray.Parse("[\"bz\",9,0,0,0,-1,850,0]"), 5, map, 100, Q4.Identity);
                Check(c.BeamCount == 1 && c.BoltCount == 0, "beam count");
                c.Accept(JArray.Parse("[\"bz\",9,0,0,0,-1,500,4]"), 5.09, map, 100, Q4.Identity);
                Check(c.BeamCount == 1 && c.GetBeam(0).Hit == 4, "beam replaces by ship/slot");
                c.Tick(5.26);
                Check(c.BeamCount == 1, "refresh TTL");
                c.Tick(5.28);
                Check(c.BeamCount == 0, "beam expires");
                c.Accept(JArray.Parse("[\"bz\",9,0,0,0,-1,850,0]"), 6, map, 100, Q4.Identity);
                c.Clear();
                Check(c.BeamCount == 0, "epoch reset");
            }
            else
            {
                Near(style.Life, (double)row["life"], "life " + w);
                Near(style.Length, (double)row["length"], "length " + w);
                c.Accept(
                    JArray.Parse("[\"f\",9,[1000000000,2,3],[[0,0,-280]],0,42]"),
                    5,
                    map,
                    100,
                    Q4.Identity
                );
                Check(c.BoltCount == 1 && c.GetBolt(0).Target == 42, "event target hint " + w);
                var p = c.GetBolt(0).Position + c.GetBolt(0).Velocity * .5;
                Near(p.X, 1e9, "double origin " + w);
                Near(p.Z, -137, "velocity " + w);
                c.Tick(5 + style.Life - .001);
                Check(c.BoltCount == 1, "shot retained " + w);
                c.Tick(5 + style.Life + 1e-6);
                Check(c.BoltCount == 0, "shot expiry " + w);
            }
        }
        var ships = new Dictionary<int, RemoteShip> { [9] = Ship("kinetic") };
        var pool = new CombatPresentation();
        var eventF = JArray.Parse("[\"f\",9,[0,0,0],[[0,0,-2]],0,0]");
        for (int i = 0; i < CombatPresentation.ProjectileCapacity + 4; i++)
            pool.Accept(eventF, 8, ships, 9, Q4.Identity);
        Check(
            pool.BoltCount == CombatPresentation.ProjectileCapacity && pool.DroppedBolts == 4,
            "bounded drop newest"
        );
        pool.Accept(
            JArray.Parse("[\"f\",9,[0,0,0],[[\"NaN\",0,0]],0,0]"),
            8,
            ships,
            9,
            Q4.Identity
        );
        pool.Accept(JArray.Parse("[\"f\",9,[0,0,0],[[0,0,-2]],7,0]"), 8, ships, 9, Q4.Identity);
        pool.Accept(JArray.Parse("[\"f\",10,[0,0,0],[[0,0,-2]],0,0]"), 8, ships, 9, Q4.Identity);
        pool.Accept(
            JArray.Parse("[\"f\",9223372036854775808,[0,0,0],[[0,0,-2]],0,0]"),
            8,
            ships,
            9,
            Q4.Identity
        );
        pool.Accept(
            JArray.Parse("[\"f\",9,[10000000000000,0,0],[[0,0,-2]],0,0]"),
            8,
            ships,
            9,
            Q4.Identity
        );
        Check(pool.DroppedBolts == 4, "malformed, overflow and absent shooter do not consume pool");
        pool.Clear();
        Check(pool.BoltCount == 0 && pool.DroppedBolts == 0, "clear resets capacity");
        // Locally emitted source event is drawn as received: no fire bits or anticipation added.
        ships[9] = Ship("laser");
        pool.Accept(JArray.Parse("[\"bz\",9,1,0,0,-1,123,0]"), 10, ships, 9, Q4.Identity);
        Check(pool.BeamCount == 1 && pool.GetBeam(0).Slot == 1, "secondary beam");
        var home = (JObject)oracle["rocketHome"];
        var rocket = new CombatPresentation();
        var target = Ship("kinetic");
        target.Id = 42;
        target.Samples.Clear();
        target.Samples.Add(
            new RemoteSample
            {
                Alive = true,
                P = new V3(100, 0, -200),
                Q = Q4.Identity,
            }
        );
        ships[9] = Ship("rocket");
        ships[42] = target;
        rocket.Accept(
            JArray.Parse("[\"f\",9,[0,0,0],[[0,0,-280]],0,42]"),
            1,
            ships,
            9,
            Q4.Identity
        );
        rocket.Tick(1.2, ships, 9, new V3(), true);
        var steered = rocket.GetBolt(0);
        for (int i = 0; i < 3; i++)
            Near(steered.Velocity.Array()[i], (double)home["velocity"][i], "source homeStep " + i);
        Check(steered.Position.X > 0, "homing alters only visual bolt");
        // Beam pool counts distinct ship/slot keys; a repeated key refreshes without consuming capacity.
        var beamPool = new CombatPresentation();
        for (int i = 1; i <= CombatPresentation.BeamCapacity + 2; i++)
            ships[i] = Ship("laser");
        for (int i = 1; i <= CombatPresentation.BeamCapacity + 2; i++)
        {
            var e = JArray.Parse("[\"bz\",9,0,0,0,-1,200,0]");
            e[1] = i;
            beamPool.Accept(e, 12, ships, 999, Q4.Identity);
        }
        Check(
            beamPool.BeamCount == CombatPresentation.BeamCapacity && beamPool.DroppedBeams == 2,
            "bounded beams"
        );
        beamPool.Accept(JArray.Parse("[\"bz\",1,0,0,0,-1,212,0]"), 12.1, ships, 999, Q4.Identity);
        Check(
            beamPool.BeamCount == CombatPresentation.BeamCapacity
                && beamPool.GetBeam(0).Length == 212,
            "refresh at capacity"
        );
        beamPool.Tick(12.29);
        Check(beamPool.BeamCount == 0, "beam pool expires");
        // Source-executed original browser event branches normalize the same wire shapes.
        var fe = (JObject)oracle["fEvent"];
        var be = (JObject)oracle["bzEvent"];
        var eventModel = new CombatPresentation();
        ships[9] = Ship("rocket");
        eventModel.Accept(
            JArray.Parse("[\"f\",9,[1000000000,2,3],[[0,0,-280]],0,42]"),
            20,
            ships,
            100,
            Q4.Identity
        );
        Check(
            eventModel.BoltCount == 1 && eventModel.GetBolt(0).Target == (int)fe["target"],
            "browser branch lock hint"
        );
        Near(eventModel.GetBolt(0).Position.X, (double)fe["origin"][0], "browser origin");
        Near(eventModel.GetBolt(0).Velocity.Z, (double)fe["velocity"][2], "browser velocity");
        Near(
            CombatPresentation.Styles[(int)eventModel.GetBolt(0).Weapon].Life,
            (double)fe["life"],
            "browser event lifetime"
        );
        ships[9] = Ship("laser");
        eventModel.Accept(JArray.Parse("[\"bz\",9,0,0,0,-1,123,0]"), 20, ships, 100, Q4.Identity);
        Check(eventModel.BeamCount == 1, "browser bz branch event");
        Near(eventModel.GetBeam(0).Length, (double)be["length"], "browser beam length");
        Near(
            eventModel.GetBeam(0).LocalDirection.Z,
            (double)be["directionLocal"][2],
            "browser beam local direction"
        );
        Near(CombatPresentation.BeamLife, (double)be["life"], "browser beam life");
        // New regressions: malformed loadout must not throw, hidden target retains samples
        // but may not steer rockets; zero-distance homeStep retains the lock.
        foreach (
            var invalid in new[]
            {
                "{}",
                "{\"wep\":null}",
                "{\"wep\":[]}",
                "{\"wep\":{}}",
                "{\"wep\":23}",
                "{\"wep\":true}",
            }
        )
        {
            var lo = JObject.Parse(invalid);
            Check(!CombatPresentation.WeaponOf(lo, 0, out _), "invalid loadout " + invalid);
            ships[9] = Ship("rocket");
            ships[9].Loadout = lo;
            var bad = new CombatPresentation();
            bad.Accept(
                JArray.Parse("[\"f\",9,[0,0,0],[[0,0,-280]],0,42]"),
                1,
                ships,
                9,
                Q4.Identity
            );
            Check(bad.BoltCount == 0, "malformed weapon skipped " + invalid);
        }
        ships[9] = Ship("rocket");
        ships[42] = target; // Beam capacity test above reused this identity.
        target.Hidden = true;
        var hiddenRocket = new CombatPresentation();
        hiddenRocket.Accept(
            JArray.Parse("[\"f\",9,[0,0,0],[[0,0,-280]],0,42]"),
            1,
            ships,
            9,
            Q4.Identity
        );
        hiddenRocket.Tick(1.2, ships, 9, new V3(), true);
        Check(hiddenRocket.GetBolt(0).Target == 0, "hidden target old samples cannot steer");
        target.Hidden = false;
        target.Samples.Clear();
        target.Samples.Add(
            new RemoteSample
            {
                Alive = true,
                P = new V3(0, 0, 0),
                Q = Q4.Identity,
            }
        );
        var zero = new CombatPresentation();
        zero.Accept(JArray.Parse("[\"f\",9,[0,0,0],[[0,0,-280]],0,42]"), 1, ships, 9, Q4.Identity);
        zero.Tick(1.2, ships, 9, new V3(), true);
        Check(zero.GetBolt(0).Target == 42, "homeStep exact zero retains lock");
        Near(zero.GetBolt(0).Velocity.Z, -280, "homeStep exact zero preserves direction");
        target.Samples[0].P = new V3(.0005, 0, 0);
        zero.Clear();
        zero.Accept(JArray.Parse("[\"f\",9,[0,0,0],[[0,0,-280]],0,42]"), 1, ships, 9, Q4.Identity);
        zero.Tick(1.2, ships, 9, new V3(), true);
        Check(zero.GetBolt(0).Target == 42, "homeStep sub .001 retains lock");
        // Lock hints never grant target authority. Absent, dead, own-dead and hidden
        // actors clear a received rocket lock; a target behind the bolt drops it.
        ships[9] = Ship("rocket");
        foreach (var mode in new[] { "missing", "dead", "own-dead", "behind" })
        {
            ships.Remove(42);
            if (mode == "dead" || mode == "behind")
            {
                target.Hidden = false;
                target.Samples.Clear();
                target.Samples.Add(
                    new RemoteSample
                    {
                        Alive = mode != "dead",
                        P = new V3(0, 0, mode == "behind" ? 200 : -200),
                        Q = Q4.Identity,
                    }
                );
                ships[42] = target;
            }
            var lockTest = new CombatPresentation();
            int hint = mode == "own-dead" ? 9 : 42;
            var e = JArray.Parse("[\"f\",9,[0,0,0],[[0,0,-280]],0,42]");
            e[5] = hint;
            lockTest.Accept(e, 1, ships, 9, Q4.Identity);
            lockTest.Tick(1.2, ships, 9, new V3(0, 0, -200), false);
            Check(lockTest.GetBolt(0).Target == 0, "unusable target clears lock " + mode);
            Check(lockTest.BoltCount == 1, "cleared hint does not erase received bolt " + mode);
        }
        // A live own ship is an allowed position hint, independent of another actor's data.
        var ownRocket = new CombatPresentation();
        var ownEvent = JArray.Parse("[\"f\",9,[0,0,0],[[0,0,-280]],0,9]");
        ownRocket.Accept(ownEvent, 1, ships, 9, Q4.Identity);
        ownRocket.Tick(1.2, ships, 9, new V3(100, 0, -200), true);
        Check(
            ownRocket.GetBolt(0).Target == 9 && ownRocket.GetBolt(0).Velocity.X > 0,
            "live own position hint steers presentation only"
        );
        Console.WriteLine("PASS " + checks + " pure C# checks; oracle=" + oracle["source"]);
    }
}
