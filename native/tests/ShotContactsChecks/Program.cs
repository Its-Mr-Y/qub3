using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class Program
{
    static int checks;
    static void Yes(bool ok, string what) { checks++; if (!ok) throw new Exception(what); }

    // One sphere rock of radius 10 at z = -100, published through the real World reader.
    static World Rock()
    {
        var w = new World { StrictSector = true };
        w.BeginSectorEpoch(1, 17);
        w.Read(new JObject { ["begin"] = true, ["mid"] = 17, ["sector"] = "drift", ["mode"] = "drift",
            ["clouds"] = new JArray(), ["gates"] = new JArray(), ["bound"] = 3300, ["voxelSize"] = 1.5,
            ["torus"] = new JObject { ["R"] = 2000, ["r"] = 13 }, ["bodyCount"] = 1, ["voxelIntegers"] = 0 });
        w.Read(new JObject { ["mid"] = 17, ["body"] = new JObject { ["id"] = 0, ["kind"] = "sphere",
            ["sourceKind"] = "sphere", ["sourceId"] = 0, ["p"] = new JArray(0, 0, -100), ["r"] = 10 } });
        w.Read(new JObject { ["mid"] = 17, ["end"] = true });
        Yes(w.Ready, "world published");
        return w;
    }

    static void Main()
    {
        var c = new ShotContacts();
        V3 o = new V3(0, 0, 0), far = new V3(0, 0, -200), ahead = new V3(0, 0, -1);
        c.AddShip(1, 0, o, 4);                       // shooter
        c.AddShip(2, 0, new V3(0, 0, -20), 4);       // ally
        c.AddShip(3, 1, new V3(0, 0, -50), 4);       // enemy
        Yes(c.Bolt(o, far, 1, 0, 0) && c.LastShip == 3, "bolt meets enemy");
        Yes(!c.Bolt(o, new V3(0, 0, -40), 1, 0, 0), "bolt passes shooter and ally");
        Yes(!c.Bolt(new V3(5.5, 0, 0), new V3(5.5, 0, -100), 1, 0, 0), "kinetic misses at 5.5");
        Yes(c.Bolt(new V3(5.5, 0, 0), new V3(5.5, 0, -100), 1, 0, 3), "rocket proximity 3");
        Yes(!c.Bolt(o, far, 1, -1, 0), "unknown team never stops on a ship");
        Yes(c.Beam(o, ahead, 850, 1, 0, out bool hit) == 46 && hit, "beam stops on enemy");
        c.AddWall(1, new V3(0, 0, -30), new V3(0, 0, 1), new V3(0, 1, 0));
        Yes(c.Beam(o, ahead, 850, 1, 0, out hit) == 30 && !hit, "beam stops on enemy wall");
        c.AddTurret(9, 1, new V3(0, 0, -10));
        Yes(c.Beam(o, ahead, 850, 1, 0, out hit) == 7 && !hit && c.TurretTeam(9) == 1, "beam stops on turret");

        c.Clear();
        c.World = Rock();
        Yes(c.Bolt(o, far, 1, 0, 0) == false, "sphere test is the bolt end point");
        Yes(c.Bolt(o, new V3(0, 0, -95), 1, 0, 0) && c.LastShip == -1, "bolt ends inside rock");

        var pulse = new ShipShieldPulse();
        pulse.Observe(1, 100, true);
        pulse.Impact(1.1);
        Yes(!pulse.Observe(1.15, 80, true) && pulse.HitAt == 1.1, "server drop keeps the localized bolt ripple");

        // Received bolts: removed on contact, reported once.
        var combat = new CombatPresentation();
        var ships = new Dictionary<int, RemoteShip> { [2] = new RemoteShip { Id = 2, Team = 0,
            Loadout = new JObject { ["wep"] = "kinetic" } } };
        combat.Accept(new JArray("f", 2, new JArray(0, 0, 0), new JArray { new JArray(0, 0, -600) }, 0, 0),
            1, ships, 1, Q4.Identity);
        Yes(combat.BoltCount == 1 && combat.GetBolt(0).MuzzleFlash && combat.GetBolt(0).Team == 0, "bolt born");
        c.Clear();
        c.AddShip(3, 1, new V3(0, 0, -30), 4);
        int reported = 0;
        for (double t = 1; t < 1.2; t += 1.0 / 60)
            combat.Tick(t, ships, 1, o, true, c, _ => reported++);
        Yes(combat.BoltCount == 0 && reported == 1, "received bolt ends on enemy");

        var fx = new WeaponContactPresentation(() => .5);
        Yes(fx.Impact(o, 0xffd27a, true, 0, false, 1, ContactQuality.High) && fx.SparkCount == 4 && fx.FlashCount == 0, "kinetic sparks");
        Yes(fx.Impact(o, 0xff8a3d, true, 10, true, 1, ContactQuality.High) && fx.FlashCount == 1
            && fx.GetFlash(0).Size == 16, "own splash flash");
        Yes(fx.Impact(o, 0xff8a3d, false, 0, true, 1, ContactQuality.High) && fx.GetFlash(1).Size == 20, "rocket flash");
        Console.WriteLine("SHOT CONTACTS PASS " + checks);
    }
}
