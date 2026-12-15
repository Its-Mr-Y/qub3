using System;
using System.Reflection;
using Qub3.Native;

static class Program
{
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); Console.WriteLine("ok " + why); }
    static LocalFirePresentation Make(LocalFirePresentation.Bolt b)
    {
        var p = new LocalFirePresentation();
        var f = typeof(LocalFirePresentation);
        ((LocalFirePresentation.Bolt[])f.GetField("bolts", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(p))[0] = b;
        f.GetProperty("BoltCount").SetValue(p, 1);
        return p;
    }
    static void Main()
    {
        // pure homing math
        V3 vel = new V3(0, 0, 100);
        Check(SourceProjectileVisualPolicy.HomeStep(new V3(), ref vel, new V3(100, 0, 100), .1), "target ahead steers");
        Check(Math.Abs(vel.Length - 100) < 1e-9 && vel.X > 0 && vel.Z > 0, "speed kept, turned toward target");
        V3 v2 = new V3(0, 0, 100);
        Check(!SourceProjectileVisualPolicy.HomeStep(new V3(), ref v2, new V3(0, 0, -50), .1) && v2.Z == 100, "target behind: false, velocity untouched");
        // bolt stepping
        var b = new LocalFirePresentation.Bolt { Muzzle = new V3(), Velocity = new V3(0, 0, 100), Born = 0, Life = 5, HomeId = 7, LastStep = 0, Pos = new V3(), Vel = new V3(0, 0, 100) };
        var p = Make(b);
        V3? target = new V3(300, 0, 400);
        for (int i = 1; i <= 20; i++) p.Step(id => id == 7 ? target : (V3?)null, i * .05);
        var s = p.GetBolt(0);
        Check(s.HomeId == 7 && s.Vel.X > 5 && s.Pos.X > 0, "homes after delay toward target x=" + s.Vel.X.ToString("F1"));
        // delay: first 0.12s straight
        p = Make(b);
        p.Step(id => target, .05); p.Step(id => target, .1);
        Check(Math.Abs(p.GetBolt(0).Vel.X) < 1e-9, "no turn within HOME_DELAY");
        // target lost -> ballistic
        p = Make(b);
        for (int i = 1; i <= 6; i++) p.Step(id => target, i * .05);
        var before = p.GetBolt(0);
        p.Step(id => null, .35);
        var lost = p.GetBolt(0);
        Check(lost.HomeId == 0, "target lost clears homing");
        Check((lost.Vel - before.Vel).Length < 1e-9, "velocity frozen after loss");
        p.Step(id => target, .40);
        Check((p.GetBolt(0).Vel - before.Vel).Length < 1e-9, "stays ballistic when target reappears");
        // ballistic bolt matches closed form; large dt is bounded for homing
        var plain = Make(new LocalFirePresentation.Bolt { Muzzle = new V3(1, 2, 3), Velocity = new V3(0, 0, 10), Born = 0, Life = 5 });
        plain.Step(null, 2);
        Check((plain.GetBolt(0).Pos - new V3(1, 2, 23)).Length < 1e-9, "ballistic closed form");
        p = Make(b); p.Step(id => target, 100);
        Check(p.GetBolt(0).Pos.Z <= 100 * .1 + 1e-6, "dt bounded");
    }
}
