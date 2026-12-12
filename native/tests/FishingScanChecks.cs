using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.ProposedFishingRope;

static class FishingScanChecks
{
    static int assertions;
    static void Check(bool yes, string reason)
    {
        assertions++;
        if (!yes) throw new Exception("fishing full scan: " + reason);
    }
    static long Bytes() => GC.GetAllocatedBytesForCurrentThread();
#if FISH_SCAN_COUNTER
    static long FullScans() => FishingWorldRockCapture.FullScans;
#else
    static long FullScans() => 0;
#endif
    static FishingWorldRockCapture Take(World world, Func<bool> guard)
    {
        Check(ProposedFishingWorldRockBridge.TryCapture(world,world.DeclaredBodyCount,guard,
            out var capture,out var failure), "published capture refused: " + failure);
        return capture;
    }
    static void Main(string[] args)
    {
        var data=JObject.Parse(File.ReadAllText(args[0]));
        var world=new World { StrictSector=true };
        world.BeginSectorEpoch(1,77);
        foreach(JObject frame in (JArray)data["frames"]) world.Read(frame);
        Check(world.Ready && world.Bodies.Count==113 && world.Edits.FieldCount==110
            && world.Edits.TotalCells==670421,"original generated Drift published");
        object worldWitness=world.ChangeWitness, editWitness=world.Edits.ChangeWitness;
        bool Guard()=>ReferenceEquals(worldWitness,world.ChangeWitness)
            && ReferenceEquals(editWitness,world.Edits.ChangeWitness);
        var capture=Take(world,Guard);
        Check(capture.TryGetRocks(out var rocks,out _) && rocks.Count==113,"initial full validation");
        // Record warm real Core full-validation costs. Baseline retains two scans;
        // new warm one-line view has only the strict cache TryFrame scan.
        for(int i=0;i<2;i++) Check(capture.TryGetRocks(out _,out _),"warmup");
        GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
        long scans=FullScans(),bytes=Bytes();var sw=Stopwatch.StartNew();
        for(int i=0;i<5;i++)
        {
            Check(capture.TryGetRocks(out var valid,out _) && valid.Count==113,"warm draw");
#if BASELINE
            Check(capture.TryGetRocks(out _,out _),"legacy first-line validation");
#endif
        }
        sw.Stop();
        Console.WriteLine("source-Drift warmDraws=5 fullScans="+(FullScans()-scans)
            +" msPerDraw="+(sw.Elapsed.TotalMilliseconds/5).ToString("F3")
            +" bytesPerDraw="+((Bytes()-bytes)/5));
#if !BASELINE
        // Each public read remains strict and observed corruption is terminal.
        var b=world.Bodies[0];var originalPosition=b.Position;
        b.Position+=new V3(1,0,0);
        Check(!capture.TryGetRocks(out _,out _),"direct public body metadata refused");
        b.Position=originalPosition;
        Check(!capture.IsCurrent,"observed metadata+undo does not resurrect capture");
        capture=Take(world,Guard);
        var f=b.Field;var cell=(f.Packed[0],f.Packed[1],f.Packed[2]);
        var fake=(126,126,126);
        Check(b.Solid.Remove(cell) && b.Solid.Add(fake),"same-count public collision swap");
        Check(!capture.TryGetRocks(out _,out _),"same-count false clear refused");
        b.Solid.Remove(fake);b.Solid.Add(cell);
        Check(!capture.IsCurrent,"observed solid+undo cannot resurrect capture");
        capture=Take(world,Guard);
        Check(world.Mine(b.SourceId,0,true),"accepted source edit");
        Check(!capture.TryGetRocks(out _,out _),"accepted edit witness retires capture");
        // Rebind caller guard to the accepted writer revision: removed ordinals
        // must match actual source occupancy, not default to false.
        editWitness=world.Edits.ChangeWitness;
        var mined=Take(world,Guard);
        Check(mined.TryGetRocks(out var live,out _) && live.Count==113,"fresh accepted vx state valid");
        Check(world.Mine(b.SourceId,0,false),"accepted source inverse");
        Check(!mined.IsCurrent,"edit+inverse retires prior capture");
        editWitness=world.Edits.ChangeWitness;
        capture=Take(world,Guard);
        Check(capture.IsCurrent,"fresh full capture after accepted inverse");
        var vox=b.Voxels[0];b.Voxels[0]=vox+1;
        Check(!capture.IsCurrent,"direct public packed source mutation refused");
        b.Voxels[0]=vox;
        Check(!capture.IsCurrent,"observed packed+undo cannot resurrect capture");
        // The external caller guard is invoked TWICE, then a full ordinal scan.
        // Mutating on the SECOND callback used to slip through after scanning.
        capture=Take(world,Guard);
        int calls=0;
        bool MutatingGuard()
        {
            if (++calls==2) { b.Solid.Remove(cell); b.Solid.Add(fake); }
            return Guard();
        }
        Check(!ProposedFishingWorldRockBridge.TryCapture(world,world.DeclaredBodyCount,
            MutatingGuard,out _,out _),"second capture callback mutation refused");
        b.Solid.Remove(fake);b.Solid.Add(cell);
        calls=0;
        Check(ProposedFishingWorldRockBridge.TryCapture(world,world.DeclaredBodyCount,
            Guard,out var callbackCapture,out _),"fresh after callback restore");
        bool MutateOnSecondRead()
        {
            if (++calls==4) { b.Solid.Remove(cell); b.Solid.Add(fake); }
            return Guard();
        }
        // New caller-scope callback for a new capture. The first two guard
        // observations happen in Initialize; mutate on the fourth total call.
        var callback=Take(world,MutateOnSecondRead);
        Check(!callback.TryGetRocks(out _,out _),"second validation callback mutation refused");
        b.Solid.Remove(fake);b.Solid.Add(cell);
        Check(!callback.IsCurrent,"observed callback mutation+undo stays retired");
        Check(callbackCapture.TryGetRocks(out _,out _),"unaffected independent capture current");
        // Original actor/world/MID/witness scopes belong to NativeFishingSceneCache,
        // tested by the existing 44 all-Core checks, not inferred from rock IDs.
#endif
        Console.WriteLine("PASS fishing source-Drift full scan assertions="+assertions);
    }
}
