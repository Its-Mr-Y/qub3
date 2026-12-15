using System;
using Qub3.Native;

static class Program
{
    static int fails;
    static void Need(bool ok, string name) { if (!ok) { fails++; Console.WriteLine("FAIL " + name); } }
    static int Main()
    {
        Func<string, string> key = a => "[" + a + "]";
        Need(NativeTutorialPrompts.Text(0, key, null, null).Contains("Hold [thrUp] to accelerate"), "step0 key");
        Need(NativeTutorialPrompts.Text(1, key, null, null).Contains("Hold [brake]"), "step1 key");
        Need(NativeTutorialPrompts.Text(2, key, null, null).Contains("hold [fire1]"), "step2 key");
        string s3 = NativeTutorialPrompts.Text(3, key, "Flares", "flare");
        Need(s3.StartsWith("Press [skill] for Flares. Breaks every lock"), "step3 blurb");
        Need(NativeTutorialPrompts.Text(4, key, null, null).Contains("arena match"), "step4");
        foreach (var k in SkillPresentation.Catalog.Keys) Need(NativeTutorialPrompts.Blurbs.ContainsKey(k), "blurb " + k);
        var t = new ThreatHud();
        Need(t.LockCount == 0, "threat starts unlocked");
        Console.WriteLine(fails == 0 ? "HudTutorialChecks OK" : "HudTutorialChecks FAILED " + fails);
        return fails;
    }
}
