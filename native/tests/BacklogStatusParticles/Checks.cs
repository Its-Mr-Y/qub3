using System;
using Qub3.Native;
using static Qub3.Native.SourceStatusParticlePolicy;

class Checks
{
    sealed class ZeroRandom : Random { public override double NextDouble() => 0; public override int Next(int max) => 0; }
    static int count;
    static void Yes(bool actual, string what) { count++; if (!actual) throw new Exception(what); }
    static void Near(double actual, double expected, string what)
        => Yes(Math.Abs(actual - expected) < 1e-7, what + ": " + actual + " expected " + expected);
    static void Frame(SourceStatusParticleField f, object actor, int id = 17,
        int stage = 3, bool visible = true, V3? velocity = null, double? siege = null,
        double? repair = null, double? bulwark = null, int spawn = 8, string geometry = "hull/3")
    {
        f.BeginFrame(.05);
        f.Offer(id, actor, 4, 6, 9, spawn, geometry, stage, true, visible, 5,
            new V3(2, 4, 6), new V3(10, 20, 30), velocity,
            false, siege, repair, bulwark);
        f.EndFrame();
    }
    static void Main()
    {
        Near(SmokeRate(3, false), 28, "damage severe");
        Near(SmokeRate(2, true), 4.8, "low quality moderate");
        Near(SmokeRate(1, false), 0, "light damage disabled");
        Near(SiegeRate(null), 0, "remote missing siege timer");
        Near(SiegeRate(1), 10, "accepted siege");
        Near(RepairRate(null, null, false), 0, "remote missing repair/bulwark");
        Near(RepairRate(1, null, true), 6, "low repair");
        Near(RepairRate(null, 1, false), 16, "bulwark normal");
        Near(Scale(.8, .5, 1), .64, "source life fade");
        Yes(SmokeColor(3, .39) == 0xff8a3d && SmokeColor(3, .4) == 0x55595f,
            "40 percent severe sparks");
        Yes(RepairColor(2) == 0x5fb4ff && RepairColor(null) == 0x6dffa0,
            "bulwark over repair colors");
        var actor = new object();
        // Seeded visual-only random. Source .05*28=1.4 always births one smoke per frame.
        var field = new SourceStatusParticleField(new ZeroRandom());
        Frame(field, actor, velocity: new V3(4, 0, -2));
        Yes(field.Count == 1 && field.Get(0).Color == 0xff8a3d ||
            field.Count == 1 && field.Get(0).Color == 0x55595f, "severe smoked");
        var p = field.Get(0);
        Near(p.Max - p.Life, .05, "newborn aged exactly one browser frame");
        Yes(p.Position.X > -1 && p.Position.X < 5 && p.Position.Z > 3 && p.Position.Z < 9,
            "smoke near authoritative snapshot, not predicted skill position");
        Frame(field, actor, stage: 3); // no velocity, cannot fabricate smoke.
        Yes(field.Count == 1 && field.Get(0).Life < p.Life, "missing velocity stops new smoke but ages old");
        Frame(field, actor, stage: 2);
        Yes(field.Count == 0, "remesh damage stage retires previous effects");
        Frame(field, actor, stage: 2, visible: false);
        Yes(field.Count == 0, "hidden enemy actor retires effects");
        // Siege needs accepted timer, and repairs need velocity as source data.
        var skills = new SourceStatusParticleField(new ZeroRandom());
        Frame(skills, actor, stage: 0, siege: 2, repair: 2);
        Yes(skills.Count == 1 && skills.Get(0).Color == 0xff9a3d, "siege without velocity, no invented repair");
        skills.Clear();
        Frame(skills, actor, stage: 0, siege: 2, repair: 2, velocity: new V3(2, 4, 6));
        Yes(skills.Count == 2, "accepted siege and repair");
        bool green = false;
        foreach (int i in new[] { 0, 1 }) if (skills.Get(i).Color == 0x6dffa0) green = true;
        Yes(green, "repair color from accepted timer");
        skills.Hide(17); Yes(skills.Count == 0, "death/explicit hide retires effects");
        Frame(skills, actor, stage: 0, siege: 2);
        Frame(skills, new object(), stage: 0); // id reuse cannot inherit previous motes.
        Yes(skills.Count == 0, "actor reference identity retires reused ID");
        Frame(skills, actor, stage: 0, siege: 2);
        Frame(skills, actor, stage: 0, spawn: 9);
        Yes(skills.Count == 0, "spawn epoch retires previous owner");
        Frame(skills, actor, stage: 0, siege: 2);
        skills.BeginFrame(.05); skills.EndFrame();
        Yes(skills.Count == 0, "unseen actor retires on frame end");
        try { skills.BeginFrame(.5); throw new Exception("invalid dt accepted"); }
        catch (ArgumentOutOfRangeException) { Yes(true, "frame cap enforced"); }
        Console.WriteLine("PASS " + count + " scoped status particle assertions");
    }
}
