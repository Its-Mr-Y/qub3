using System;
using Qub3.Native;
using Qub3.Native.AudioPreview;

internal static class Program
{
    static int checks;
    static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) throw new InvalidOperationException(label);
    }
    static FishingAudioStateFact F(FishingAudioScope s, FishingAudioPhase? before,
        FishingAudioPhase? after, string why = null, bool beforeKnown = true, bool afterKnown = true) =>
        new FishingAudioStateFact(s, beforeKnown, before, afterKnown, after, why);
    static void AssertPhase(SourceFishingAudioEdges e, FishingAudioStateFact f,
        FishingAudioScope now, FishingAudioCue? wanted, string label)
    {
        bool played = e.TryPhase(f, now, out var cue);
        Check(played == wanted.HasValue && (!played || cue == wanted), label);
    }
    static void AssertCatch(SourceFishingAudioEdges e, FishingAudioScope issued, FishingAudioScope now,
        string id, int count, string rarity, bool junk, FishingAudioCue? wanted, string label)
    {
        bool played = e.TryCatch(new FishingAudioCatchFact(issued, id, count, rarity, junk), now, out var cue);
        Check(played == wanted.HasValue && (!played || cue == wanted), label);
    }
    static void Main()
    {
        var s = new FishingAudioScope(3, 9, 17, 4);
        var next = new FishingAudioScope(4, 10, 18, 5);
        var e = new SourceFishingAudioEdges();
        AssertPhase(e, F(s, null, FishingAudioPhase.Wait), s, FishingAudioCue.Cast, "first accepted wait casts");
        AssertPhase(e, F(s, FishingAudioPhase.Wait, FishingAudioPhase.Wait), s, null, "repeated wait silent");
        AssertPhase(e, F(s, FishingAudioPhase.Wait, FishingAudioPhase.Bite), s, FishingAudioCue.Bite, "bite entry");
        AssertPhase(e, F(s, FishingAudioPhase.Bite, FishingAudioPhase.Bite), s, null, "bite refresh silent");
        AssertPhase(e, F(s, FishingAudioPhase.Bite, FishingAudioPhase.Reel), s, FishingAudioCue.Locked, "reel lock entry");
        AssertPhase(e, F(s, FishingAudioPhase.Reel, null, "reel"), s, null, "ordinary reel end silent");
        AssertPhase(e, F(s, FishingAudioPhase.Reel, null, "snap"), s, FishingAudioCue.Snap, "line broke");
        foreach (var reason in new[] { "snag", "hit", "far", "late", "gun" })
            AssertPhase(e, F(s, FishingAudioPhase.Bite, null, reason), s, FishingAudioCue.Snap,
                "source break reason " + reason);
        AssertPhase(e, F(s, null, null, "snap"), s, FishingAudioCue.Snap, "source repeats ended snap; voice debounces");
        AssertPhase(e, F(s, FishingAudioPhase.Wait, FishingAudioPhase.Wait, "miss"), s, null,
            "miss notice is not cast or break");
        AssertPhase(e, F(s, null, FishingAudioPhase.Wait, "miss"), s, null, "first miss no cast");
        AssertPhase(e, F(s, FishingAudioPhase.Retrieve, FishingAudioPhase.Wait), s, null,
            "returning wait does not recast");
        AssertPhase(e, F(s, null, FishingAudioPhase.Bite, beforeKnown:false), s, null,
            "unknown prior state not fabricated bite");
        AssertPhase(e, F(s, null, (FishingAudioPhase)99), s, null, "invalid enum refused");
        AssertCatch(e, s, s, "haven_peachskip", 1, "common", false, FishingAudioCue.Kill, "ordinary");
        AssertCatch(e, s, s, "haven_peachskip", 1, "common", false, null, "same receipt replay");
        AssertCatch(e, s, s, "drift_mottlefork", 1, "rare", false, FishingAudioCue.Cap, "rare cap");
        AssertCatch(e, s, s, "rim_farwake", 1, "legendary", false, FishingAudioCue.Cap, "legendary cap");
        AssertCatch(e, s, s, "junk_cargo_tab", 1, "junk", true, FishingAudioCue.Ui, "junk UI wins");
        AssertCatch(e, s, s, "haven_peachskip", 3, "common", false, FishingAudioCue.Kill,
            "per-species count advanced");
        AssertCatch(e, s, s, "haven_peachskip", 2, "common", false, null, "out of order refused");
        AssertCatch(e, s, s, "new", 1, "unknown", false, null, "unknown rarity refused");
        AssertCatch(e, s, next, "rim_farwake", 2, "legendary", false, null,
            "old issuance cannot cross reconnect");
        AssertPhase(e, F(s, null, FishingAudioPhase.Wait), next, null, "old phase cannot cross reconnect");
        AssertPhase(e, F(next, null, FishingAudioPhase.Wait), next, FishingAudioCue.Cast,
            "new accepted life may cast");
        e.Retire();
        AssertPhase(e, F(next, null, FishingAudioPhase.Wait), new FishingAudioScope(), null,
            "invalid current life silent");
        Check(SourceFishingAudioCatalog.LocalParts.Length == 3, "exact three fishing-only clips");
        var cast = SourceFishingAudioCatalog.LocalParts[0];
        Check(cast.Length == 2 && cast[0].Wave == SoundWave.Noise && cast[0].Filter == SoundFilter.Bandpass
            && cast[0].From == 900 && cast[0].To == 2600 && cast[0].Seconds == .3 && cast[0].Q == 2 && cast[0].Send == .3,
            "original cast noise");
        Check(SourceFishingAudioCatalog.LocalParts[1][1].Delay == .09
            && SourceFishingAudioCatalog.LocalParts[1][1].From == 1760, "bite stagger");
        Check(SourceFishingAudioCatalog.LocalParts[2][0].Filter == SoundFilter.Highpass
            && SourceFishingAudioCatalog.LocalParts[2][0].To == 6000
            && SourceFishingAudioCatalog.LocalParts[2][0].Send == .3, "break noise");
        Check(SourceFishingAudioCatalog.TryShared(FishingAudioCue.Kill, out var shared)
            && shared == FishingSharedSound.Kill, "shared kill typed");
        Check(!SourceFishingAudioCatalog.TryShared(FishingAudioCue.Cast, out _), "local is not shared");
        foreach (var parts in SourceFishingAudioCatalog.LocalParts)
        {
            var pcm = CombatSfxDsp.RenderParts(parts, 48000);
            double sum = 0;
            foreach (float sample in pcm)
            {
                Check(!float.IsNaN(sample) && !float.IsInfinity(sample), "finite dry sample");
                sum += Math.Abs(sample);
            }
            Check(sum > 1, "nonzero dry fishing sound");
        }
        Console.WriteLine("PASS " + checks + " scoped fishing audio transition/catalog/dry assertions");
    }
}
