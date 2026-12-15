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
    static void Close(double actual, double wanted, string label) =>
        Check(!double.IsNaN(actual) && Math.Abs(actual - wanted) < 1e-9, label);
    static MiningHarvestScope scope = new MiningHarvestScope(3, 8, 11, 13);
    static int[] packed = { -128, 127, 0, 0, 2, -2, 1, 1, 0, 1, -1, 2, -1, 0, 1, 3, 127, -128, 127, 4 };

    static void Main()
    {
        var world = new object(); var field = new object(); var oldWriter = new object();
        var acceptedWriter = new object();
        Check(MiningHarvestFeedback.ParticleCapacity == 128, "bounded particle capacity");
        Check(MiningHarvestFeedback.Count(false) == 7 && MiningHarvestFeedback.Count(true) == 3,
            "source high/low emission count");
        int[] colors = { 0x9a8f84, 0x5ff7e6, 0xff8c33, 0xb45cff, 0x5ff7e6 };
        for (int i = 0; i < 5; i++)
        {
            Check(MiningHarvestFeedback.TryBefore(scope, 4, i, 33, 33, new V3(10,20,30),
                packed, true, false, world, field, oldWriter, out var before),
                "real preimage ordinal " + i);
            Check(before.Material == i && before.OwnMiner, "source material + own " + i);
            Close(before.WorldPoint.X, 10 + packed[i*4]*1.5, "source x " + i);
            Close(before.WorldPoint.Y, 20 + packed[i*4+1]*1.5, "source y " + i);
            Close(before.WorldPoint.Z, 30 + packed[i*4+2]*1.5, "source z " + i);
            Check(MiningHarvestFeedback.TryAfter(before, scope, world, field,
                acceptedWriter, true, true, out var cut), "accepted changed+removed " + i);
            Check(cut.WorldIdentity == world && cut.FieldIdentity == field
                && cut.WriterWitness == acceptedWriter, "exact accepted writer " + i);
            Check(MiningHarvestFeedback.TryParticle(cut,0,1,.25,0,1,out var p),
                "finite particle distribution " + i);
            Close(p.Position.X, before.WorldPoint.X, "pre-removal point " + i);
            Close(p.Velocity.X, -9, "lower velocity " + i);
            Close(p.Velocity.Y, 9, "upper velocity " + i);
            Close(p.Velocity.Z, -4.5, "half velocity " + i);
            Close(p.Life, .5, "lower life " + i);
            Close(p.Size, .9, "upper size " + i);
            Close(p.Drag, 1.5, "source drag " + i);
            Check(p.ColorHex == colors[i], "ore/fallback color " + i);
            Check(MiningHarvestAudioCatalog.ForMaterial(i)
                == (i == 0 ? MiningHarvestSound.Mine : MiningHarvestSound.MineL),
                "own source sound choice " + i);
        }
        Check(!MiningHarvestFeedback.TryBefore(scope, 4, 5, 33, 33, new V3(), packed,
            true,false,world,field,oldWriter,out _), "invalid edge index");
        Check(!MiningHarvestFeedback.TryBefore(scope, 4, -1, 33, 33, new V3(), packed,
            true,false,world,field,oldWriter,out _), "negative index");
        Check(!MiningHarvestFeedback.TryBefore(scope, 4, 0, 33, 33, new V3(), packed,
            true,true,world,field,oldWriter,out _), "duplicate already removed suppressed");
        Check(!MiningHarvestFeedback.TryBefore(scope, 4, 0, 33, 33, new V3(), packed,
            false,false,world,field,oldWriter,out _), "stale field suppressed");
        Check(!MiningHarvestFeedback.TryBefore(new MiningHarvestScope(),4,0,33,33,
            new V3(),packed,true,false,world,field,oldWriter,out _), "unknown scope suppressed");
        Check(!MiningHarvestFeedback.TryBefore(scope,4,0,33,33,
            new V3(double.PositiveInfinity,0,0),packed,true,false,world,field,oldWriter,out _),
            "nonfinite center refused, never fall back to rock origin");
        var bad = (int[])packed.Clone(); bad[3] = 5;
        Check(!MiningHarvestFeedback.TryBefore(scope,4,0,33,33,new V3(),bad,
            true,false,world,field,oldWriter,out _), "invalid material refused");
        bad = (int[])packed.Clone(); bad[0] = 128;
        Check(!MiningHarvestFeedback.TryBefore(scope,4,0,33,33,new V3(),bad,
            true,false,world,field,oldWriter,out _), "invalid voxel coordinate refused");
        Check(MiningHarvestFeedback.TryBefore(scope, 4, 1, 42, 33, new V3(10,20,30),packed,
            true,false,world,field,oldWriter,out var prior), "remote preimage valid");
        Check(!prior.OwnMiner, "remote miner cannot trigger local sound");
        Check(!MiningHarvestFeedback.TryAfter(prior,scope,world,field,acceptedWriter,
            false,true,out _), "unchanged world not a cut");
        Check(!MiningHarvestFeedback.TryAfter(prior,scope,world,field,acceptedWriter,
            true,false,out _), "voxel must actually be removed");
        Check(!MiningHarvestFeedback.TryAfter(prior,scope,world,new object(),acceptedWriter,
            true,true,out _), "other field rejected");
        Check(!MiningHarvestFeedback.TryAfter(prior,new MiningHarvestScope(4,8,11,13),world,field,acceptedWriter,
            true,true,out _), "stale generation rejected");
        Check(!MiningHarvestFeedback.TryAfter(prior,scope,world,field,oldWriter,
            true,true,out _), "writer must advance");
        Check(MiningHarvestFeedback.TryAfter(prior,scope,world,field,acceptedWriter,
            true,true,out var remote), "accepted remote debris without sound");
        int savedX = (int)remote.WorldPoint.X;
        packed[4] = 90; // source allocation is intentionally not owned/mutable at runtime.
        Check((int)remote.WorldPoint.X == savedX, "post-removal point is preimage value");
        Check(!MiningHarvestFeedback.TryParticle(remote,-.1,0,0,0,0,out _), "invalid random refused");
        Check(MiningHarvestAudioCatalog.Parts.Length == 2, "two source sound families");
        var mine = MiningHarvestAudioCatalog.Parts[0];
        Check(mine[0].Wave == SoundWave.Noise && mine[0].Filter == SoundFilter.Bandpass
            && mine[0].From == 1400 && mine[0].To == 700 && mine[0].Q == 4
            && mine[0].Seconds == .07 && mine[0].Send == .3, "mine noise");
        Check(mine[1].Wave == SoundWave.Triangle && mine[1].From == 520 && mine[1].To == 380,
            "mine triangle");
        Check(MiningHarvestAudioCatalog.Parts[1][0].From == 1800
            && MiningHarvestAudioCatalog.Parts[1][0].To == 900
            && MiningHarvestAudioCatalog.Parts[1][1].Wave == SoundWave.Sine
            && MiningHarvestAudioCatalog.Parts[1][1].From == 880,
            "mineL source sounds");
        foreach (var parts in MiningHarvestAudioCatalog.Parts)
        {
            var pcm = CombatSfxDsp.RenderParts(parts, 48000);
            double energy = 0;
            foreach (float value in pcm)
            { Check(!float.IsNaN(value) && !float.IsInfinity(value), "finite dry PCM"); energy += Math.Abs(value); }
            Check(energy > 1, "nonzero dry PCM");
        }
        Console.WriteLine("PASS " + checks + " mining pre/post-accepted ore-cut and dry audio assertions");
    }
}
