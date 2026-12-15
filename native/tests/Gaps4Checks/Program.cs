using System;
using Qub3.Native;

static class Program
{
    static int checks;
    static void Check(bool ok, string what) { ++checks; if (!ok) throw new Exception("FAIL: " + what); }

    static void Main()
    {
        var d = new DeathPresentation();
        d.Match(1, 1, 7, 1, true);
        d.Other(8, true);
        d.AllyOf = id => id == 8 ? false : (bool?)null;
        d.Kill(7, 8, "Me", "Rook", null, 10);
        Check(d.Feed.Count == 1 && d.Feed[0].Text == "Me destroyed Rook", "one feed line per kill");
        Check(d.Feed[0].Rich == "<color=#3ee8d2><b>Me</b></color> destroyed <color=#ff5a4c>Rook</color>",
            "own name bold ally, enemy coloured");
        Check(d.TryTakeCue(out var cue) && cue.Big == "Kill" && cue.Small == "Rook" && cue.Seconds == 1.2, "kill confirm");
        Check(!d.TryTakeCue(out _), "cue consumed");
        d.BeaconCaptured(0, true);
        d.BeaconCaptured(2, false);
        d.BeaconNeutralized(1);
        d.BeaconNeutralized(9);
        Check(d.TryTakeCue(out cue) && cue.Big == "Beacon A captured" && cue.Sound == 1, "captured");
        Check(d.TryTakeCue(out cue) && cue.Big == "Beacon C lost" && cue.Sound == -1, "lost");
        Check(d.TryTakeCue(out cue) && cue.Big == "Beacon B neutralized" && cue.Sound == 0, "neutralized");
        Check(!d.TryTakeCue(out _), "unknown beacon ignored");
        d.Arrived(9, "Nova", "Haven", 11);
        Check(d.Feed[0].Text == "Nova arrived in Haven", "sector arrival");
        d.Arrived(11, "<size=99>", null, 11);
        Check(d.Feed[0].Rich == "\u2039size=99> joined the match", "server name cannot open a tag");
        d.Arrived(10, "Vex", null, 11);
        Check(d.Feed[0].Text == "Vex joined the match", "match join");
        d.BotTookOver(9, "Nova", 12);
        Check(d.Feed[0].Text == "Nova left; an AI pilot took over", "bot takeover");
        d.BeaconNeutralized(0);
        d.Reset();
        Check(!d.TryTakeCue(out _), "reset drops cues");

        var dock = CockpitDockGuidance.Compute(540, 60, 0, 30, 0, 0, 0, 0, false, false, false, false, false, "N", "X");
        Check(dock != null && dock.Phase == "brake" && dock.Hint == "X · Brake below 12 m/s", "brake phase");
        Check(dock.TargetX == 540 && dock.TargetY == 20 && dock.TargetZ == 0, "marker over the ring under the ship");
        dock = CockpitDockGuidance.Compute(0, 60, 300, 0, 0, 0, 0, 0, false, false, false, true, false, "N", "X");
        Check(dock.Phase == "approach" && dock.TargetZ == 540 && dock.TargetY == 55, "approach target on ring centreline");
        Check(CockpitDockGuidance.Compute(0, 60, 0, 0, 0, 0, 0, 0, false, false, false, false, false, "N", "X") == null, "no cargo, far away: no marker");
        Console.WriteLine("PASS Gaps4Checks " + checks);
    }
}
