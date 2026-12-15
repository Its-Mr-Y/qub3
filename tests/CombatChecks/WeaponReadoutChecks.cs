using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class WorkerWeaponReadoutChecks
{
    static int checks;

    static void Check(bool yes, string message)
    {
        checks++;
        if (!yes)
            throw new Exception("weapon telemetry: " + message);
    }

    public static void Run()
    {
        var w = new WeaponReadout();
        Check(!w.Known, "unknown before authoritative m.w");
        w.Accept(JArray.Parse("[0.35,0.8,3,0.1,0.2,-1,1]"));
        Check(w.Known && w.PrimaryHeat == .35 && w.SecondaryHeat == .8, "authoritative heat");
        Check(
            w.PrimaryHot && w.SecondaryHot && w.PrimaryCooldown == .1 && w.SecondaryCooldown == .2,
            "authoritative hot and cooldown"
        );
        Check(w.PrimarySide == -1 && w.SecondarySide == 1, "authoritative alternating sides");
        w.Accept(null);
        Check(w.Known && w.PrimaryHeat == .35, "optional missing telemetry retains last sample");
        foreach (
            var raw in new[]
            {
                "[]",
                "[0,0,4,0,0,-1,1]",
                "[0,0,0,0,0,0,1]",
                "[\"nan\",0,0,0,0,-1,1]",
                "[-1,0,0,0,0,-1,1]",
            }
        )
        {
            bool failed = false;
            try
            {
                w.Accept(JArray.Parse(raw));
            }
            catch (FormatException)
            {
                failed = true;
            }
            Check(failed, "invalid m.w rejected " + raw);
            Check(
                w.Known && w.PrimaryHeat == .35,
                "invalid sample did not replace last accepted sample"
            );
        }
        w.Reset();
        Check(
            !w.Known && w.PrimaryHeat == 0 && !w.PrimaryHot,
            "teardown clears authoritative telemetry"
        );
        Console.WriteLine("PASS " + checks + " new source weapon-readout checks");
    }
}
