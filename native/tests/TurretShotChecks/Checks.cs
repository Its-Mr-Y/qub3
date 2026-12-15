// Engineer turret 'tf' rows become laser bolts with a sound event, without any ship for the turret id.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static void Need(bool ok, string label) { if (!ok) throw new Exception(label); }

    static void Main()
    {
        var combat = new CombatPresentation();
        var ships = new Dictionary<int, RemoteShip>();
        combat.Accept(JArray.Parse("['tf', 41, [1, 2, 3], [700, 0, 0]]"), 10, ships, 7, Q4.Identity);
        Need(combat.BoltCount == 1 && combat.AcceptedSoundEvents == 1, "one tf row gives one bolt and one sound");
        var bolt = combat.GetBolt(0);
        Need(bolt.Weapon == CombatWeapon.Laser && bolt.Position.X == 1 && bolt.Velocity.X == 700 && bolt.Target == 0, "laser bolt");
        Need(combat.OwnBoltEvents == 0, "not counted as own fire");
        combat.Tick(10.1);
        Need(Math.Abs(combat.GetBolt(0).Position.X - 71) < 1e-6, "bolt travels");
        combat.Tick(11.3);
        Need(combat.BoltCount == 0, "expires after laser life");
        foreach (var bad in new[] { "['tf', 41, [1, 2, 3]]", "['tf', 41, [1, 2], [700, 0, 0]]",
            "['tf', 41, [1, 2, 3], [0, 0, 0]]", "['tf', -1, [1, 2, 3], [700, 0, 0]]" })
            combat.Accept(JArray.Parse(bad), 12, ships, 7, Q4.Identity);
        Need(combat.BoltCount == 0 && combat.AcceptedSoundEvents == 1, "malformed rows ignored");
        Console.WriteLine("Turret shot checks passed");
    }
}
