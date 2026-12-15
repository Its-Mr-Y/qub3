using System;
using Qub3.Native;

static class Test
{
    static int n;
    static void Check(bool pass, string name) { if (!pass) throw new Exception(name); n++; }
    static void Main()
    {
        var p = new FishingEventParticlePolicy();
        var a = new FishingEventParticlePolicy.Scope(3, 9, 12, 4);
        var stale = new FishingEventParticlePolicy.Scope(3, 8, 12, 4);
        var hook = new V3(1, 2, -3);
        Check(!p.TrySplash(a, 0, true, true, true, hook, false, out _), "unbound");
        p.Bind(a);
        Check(!p.TrySplash(a, 0, true, true, true, null, true, out _), "missing hook");
        Check(!p.TrySplash(a, 0, true, false, true, hook, true, out _), "unadmitted actor");
        Check(!p.TrySplash(a, 0, true, true, false, hook, true, out _), "replaced owner");
        Check(!p.TrySplash(stale, 0, true, true, true, hook, true, out _), "stale epoch");
        Check(p.TrySplash(a, 0, true, true, true, hook, false, out var weak), "weak");
        Check(weak.Count == 6 && weak.SpeedMin == 5 && weak.SpeedMax == 5 && weak.LifeMin == .3 && weak.LifeMax == .7 && weak.SizeMin == .3 && weak.SizeMax == .6 && weak.Drag == 1.5 && weak.Colors[0] == 0xbff6ff && !weak.NormalizeDirection, "weak source values");
        p.Bind(a);
        Check(!p.TrySplash(a, 0, true, true, true, hook, false, out _), "same scope duplicate");
        Check(p.TrySplash(a, 1, true, true, true, hook, true, out var strong) && strong.Count == 12 && strong.SpeedMin == 12 && strong.SpeedMax == 12, "strong source values");
        Check(!p.TryCatch(a, 1, true, "haven_peachskip", hook, out _), "catch duplicate");
        Check(!p.TryCatch(a, 2, true, "not_a_fish", hook, out _), "unknown species");
        Check(!p.TryCatch(a, 2, true, "haven_peachskip", new V3(double.NaN, 0, 1), out _), "invalid point");
        Check(p.TryCatch(a, 2, true, "haven_peachskip", hook, out var caught) && caught.Count == 18 && caught.SpeedMin == 6 && caught.SpeedMax == 20 && caught.LifeMin == .4 && caught.LifeMax == 1 && caught.SizeMin == .4 && caught.SizeMax == 1 && caught.Drag == 1.2 && caught.NormalizeDirection, "catch source values");
        Check(!p.TryCatch(a, 1, true, "haven_peachskip", hook, out _), "out of order");
        Check(!p.TryCatch(a, 3, false, "haven_peachskip", hook, out _), "field replacement");
        Check(p.TryCatch(a, 3, true, "junk_cargo_tab", hook, out var junk) && junk.Colors.Length == 2 && junk.Colors[0] == 0xd7c9a5, "junk source palette");
        p.Retire();
        Check(!p.TryCatch(a, 4, true, "haven_peachskip", hook, out _), "retired");
        p.Bind(new FishingEventParticlePolicy.Scope(4, 10, 13, 5));
        Check(!p.TryCatch(a, 5, true, "haven_peachskip", hook, out _), "reconnect stale");
        Check(FishingEventParticlePolicy.Capacity == 1600, "source pool cap");
        Console.WriteLine("PASS " + n + " scoped policy assertions; no host or player integration");
    }
}
