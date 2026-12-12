using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.ProposedFishingRope;

static class FishingPerformanceChecks
{
    static long Alloc() => GC.GetAllocatedBytesForCurrentThread();
    static void Main(string[] args)
    {
        if (args.Length == 4 && args[1] == "core-cache")
        { CacheChecks.Run(args[0], args[2], args[3]); return; }
        var data = JObject.Parse(File.ReadAllText(args[0]));
        var world = new World { StrictSector=true }; world.BeginSectorEpoch(1,77);
        foreach (JObject frame in (JArray)data["frames"]) world.Read(frame);
        if (!world.Ready || world.Bodies.Count != 113 || world.Edits.FieldCount != 110)
            throw new InvalidOperationException("Original Drift wire did not publish 113 bodies/110 fields");
        object worldWitness = world.ChangeWitness, editsWitness = world.Edits.ChangeWitness;
        bool Guard() => world.Ready && ReferenceEquals(worldWitness,world.ChangeWitness)
            && ReferenceEquals(editsWitness,world.Edits.ChangeWitness);
        const int iterations=5;
        // Baseline emulates original Draw capture+view guard+one rope line guard;
        // optimized mode keeps same checks and current per-draw poses but reuses immutable DTO/index.
        var mode = args.Length > 1 ? args[1] : "baseline";
        var reusable = mode != "baseline";
        FishingWorldRockCapture cached=null;
        for (int i=0; i<2; i++) Step(); // JIT warmup (not measured).
        if (!reusable && cached != null) {cached.Retire(); cached=null;}
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var starts=Alloc(); var sw=Stopwatch.StartNew();
        for(int i=0; i<iterations; i++) Step();
        sw.Stop();
        Console.WriteLine("mode="+mode+" world=source-Drift"+
            " bodies="+world.Bodies.Count+" fields="+world.Edits.FieldCount+" cells="+world.Edits.TotalCells+
            " iterations="+iterations+" elapsed_ms="+sw.Elapsed.TotalMilliseconds.ToString("F3")+
            " ms_per_draw="+(sw.Elapsed.TotalMilliseconds/iterations).ToString("F3")+
            " allocated_bytes="+(Alloc()-starts)+" bytes_per_draw="+((Alloc()-starts)/iterations));
        void Step()
        {
            FishingWorldRockCapture capture;
            if (!reusable || cached == null)
            {
                if (!ProposedPublishedFishingWorldBridge.TryCapture(world, Guard, out capture,out var failure))
                    throw new InvalidOperationException("Drift capture rejected: " + failure);
                if (reusable) cached=capture;
            }
            else capture=cached;
            if (mode == "one")
            {
                if (!capture.TryGetRocks(out var one,out _) || one.Count != 113)
                    throw new InvalidOperationException("Drift draw rejected");
            }
            else if (mode == "two")
            {
                if (!capture.TryGetRocks(out var first,out _) || !capture.TryGetRocks(out _,out _) || first.Count != 113)
                    throw new InvalidOperationException("Drift draw rejected");
            }
            else if (!capture.IsCurrent || !capture.TryGetRocks(out var rocks,out _)
                || !capture.TryGetRocks(out _,out _) || rocks.Count != 113)
                throw new InvalidOperationException("Drift draw rejected");
        }
    }
}
