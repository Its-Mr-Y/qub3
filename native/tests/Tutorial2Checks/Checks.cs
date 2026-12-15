using System;
using Qub3.Native;

static class Tutorial2Checks
{
    static int Main()
    {
        int fail = 0;
        void Need(bool ok, string name) { if (!ok) { fail++; Console.WriteLine("FAIL " + name); } }
        var l = new NativeTutorialLesson();
        l.Begin(new V3(0, 0, 0), new Q4(0, 0, 0, 1));
        Need(l.Step == 0 && l.Active, "begin");
        Need((l.Marker - new V3(0, 0, -160)).Length < 1e-6, "marker 160m ahead");
        l.Motion(l.Marker, new V3(), true, true);
        Need(l.Step == 1, "ring reached");
        l.ObserveBrake(true); l.Motion(l.Marker, new V3(), true, true);
        Need(l.Step == 2, "brake stop");
        l.Kill(true, true);
        Need(l.Step == 3, "drone kill");
        l.Cooldown(0); l.Cooldown(5);
        Need(l.Complete, "skill used");
        Need(NativeTutorialPrompts.Text(3, a => "K", "Flare", "flare").Contains("Breaks every lock"), "skill blurb");
        Console.WriteLine(fail == 0 ? "Tutorial2Checks OK" : "Tutorial2Checks FAILED");
        return fail;
    }
}
