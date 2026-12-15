using System;
using Qub3.Native;
static class Checks
{
    static int Main()
    {
        int bad = 0;
        // Browser skillFx sfx names mapped for every remote skill key (vent is silent).
        string[] keys = { "flare","repair","dash","ram","overcharge","shift","cloak","phantom","siege","emp","deploy","mines","tether","wall","bulwark","recall","scan" };
        foreach (var k in keys) if (!SourceSkillAudioCatalog.TrySound(k, out _)) { Console.WriteLine("missing " + k); bad++; }
        if (SourceSkillAudioCatalog.TrySound("vent", out _)) { Console.WriteLine("vent must be silent"); bad++; }
        // Gate: same sound within .035s suppressed regardless of actor; world-scoped.
        var w = new SkillAudioWorld(1, 0, 0); var a = new SkillAudioActor(w, 5, 1); var b = new SkillAudioActor(w, 6, 1);
        var g = new SourceSkillAudioGate(); g.SetWorld(w);
        if (!g.TryPlay("dash", a, a, 1.0, out _)) bad++;
        if (g.TryPlay("ram", b, b, 1.02, out _)) { Console.WriteLine("gate failed"); bad++; }
        if (!g.TryPlay("ram", b, b, 1.05, out _)) bad++;
        Console.WriteLine(bad == 0 ? "OK" : "FAIL " + bad);
        return bad;
    }
}
