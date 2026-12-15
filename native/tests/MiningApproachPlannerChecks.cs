using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Proposed;
using Qub3.Native.Proposed.MiningAdapter;

// Original source-generated 424242 Haven fixture; only read-only Core World.Read publication.
// No player, service, Unity, mining command, ore/position injection, RNG modification or server.
static class MiningApproachPlannerChecks
{
    static int checks;
    static void Check(bool pass, string reason) { checks++; if (!pass) throw new Exception(reason); }
    static World Load(JObject data, bool sphere = false)
    {
        var rocks = (JArray)data["rocks"];
        int integers = rocks.Sum(r => ((JArray)r["vox"]).Count);
        var w = new World { StrictSector = true };
        w.BeginSectorEpoch(1, 18);
        w.Read(new JObject { ["begin"] = true, ["mid"] = 18, ["sector"] = "haven",
            ["mode"] = "haven", ["clouds"] = new JArray(), ["gates"] = new JArray(),
            ["bound"] = 2600, ["voxelSize"] = 1.5,
            ["torus"] = new JObject { ["R"] = 81, ["r"] = 13 },
            ["bodyCount"] = rocks.Count + (sphere ? 1 : 0), ["voxelIntegers"] = integers });
        foreach (JObject rock in rocks)
        {
            int id = (int)rock["id"]; var vox = (JArray)rock["vox"];
            w.Read(new JObject { ["mid"] = 18, ["body"] = new JObject {
                ["id"] = id, ["kind"] = "voxels", ["sourceKind"] = "asteroid",
                ["sourceId"] = id, ["tint"] = (int)rock["tint"],
                ["p"] = rock["p"].DeepClone(), ["r"] = (double)rock["r"],
                ["voxelIntegers"] = vox.Count } });
            for (int at = 0; at < vox.Count; at += 4096)
                w.Read(new JObject { ["mid"] = 18, ["id"] = id, ["offset"] = at,
                    ["vox"] = new JArray(vox.Skip(at).Take(4096)) });
        }
        if (sphere) w.Read(new JObject { ["mid"] = 18, ["body"] = new JObject {
            ["id"] = rocks.Count, ["kind"] = "sphere", ["sourceKind"] = "station",
            ["sourceId"] = -1, ["p"] = new JArray(1200, 0, 0), ["r"] = 12 } });
        w.Read(new JObject { ["mid"] = 18, ["end"] = true });
        return w;
    }
    static double SegmentDistance(V3 a, V3 b, V3 center)
    {
        V3 d = b - a;
        double t = d.Dot(d) > 0 ? Math.Max(0, Math.Min(1, (center - a).Dot(d) / d.Dot(d))) : 0;
        return (center - a - d * t).Length;
    }
    static long Alloc() => GC.GetAllocatedBytesForCurrentThread();
    static double Elapsed(long t) => (Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency;
    static void Main(string[] args)
    {
        var data = JObject.Parse(File.ReadAllText(args[0]));
        var w = Load(data);
        Check(w.Edits.FieldCount == 100 && w.Edits.TotalCells == 364114,
            "original source Haven 424242/100 fields/364114 cells");
        V3 start = FlightState.Vector(data["start"]);
        Check(start.Z == -1680 && start.Y == 60, "original sectorSpot haven via hub");
        Check(!NativeMiningApproachPlanner.TryStart(w, start, double.NaN, out _)
            && !NativeMiningApproachPlanner.TryStart(w, start, -1, out _)
            && !NativeMiningApproachPlanner.TryStart(w, new V3(double.NaN, 0, 0), 3.8, out _),
            "nonfinite/negative hull and origin refuse");
        long t = Stopwatch.GetTimestamp(), alloc = Alloc();
        Check(NativeMiningApproachPlanner.TryStart(w, start, 3.8, out var plan), "source Haven capture");
        Console.WriteLine($"start ms={Elapsed(t):F2} bytes={Alloc()-alloc}");
        NativeMiningApproachPlanner.Selection selected = null;
        NativeMiningApproachPlanner.Progress state = NativeMiningApproachPlanner.Progress.Searching;
        t = Stopwatch.GetTimestamp(); alloc = Alloc();
        while (state == NativeMiningApproachPlanner.Progress.Searching && plan.Calls < 1024)
        {
            int rays = plan.Rays, attempts = plan.Attempts;
            state = plan.Advance(w, start, 3.8, out selected);
            Check(plan.Rays - rays <= 1 && plan.Attempts - attempts <= 1,
                "one ray and one ferrite candidate maximum per render call");
        }
        Console.WriteLine($"advance ms={Elapsed(t):F2} bytes={Alloc()-alloc} calls={plan.Calls} attempts={plan.Attempts} rays={plan.Rays}");
        Check(state == NativeMiningApproachPlanner.Progress.Found && selected != null
            && plan.Calls > 1 && plan.Attempts == 217 && plan.Rays == 217
            && selected.FieldId == 34 && selected.Ordinal == 0,
            "original Haven found same source ordinal with multi-frame progress");
        var dir = selected.Cell - selected.Stand;
        var hit = ProposedMiningRay.Evaluate(w, selected.Stand, dir / dir.Length, 170);
        Check(hit.Status == ProposedMiningRay.Outcome.Hit && hit.Hit.BodyId == 34
            && hit.Hit.SourceOrdinal == 0 && hit.Hit.Ore == 0, "actual unsorted original Core ray");
        Check(!plan.Current(new World(), start, 3.8) && !plan.Current(w, start, 0)
            && !plan.Current(w, start + new V3(2,0,0), 3.8), "world/radius/motion invalidate");
        Check(w.Mine(selected.FieldId, selected.Ordinal, true), "accepted source vx changed occupancy");
        Check(plan.Advance(w,start,3.8,out _) == NativeMiningApproachPlanner.Progress.Stale,
            "edit witness retires old candidate");
        Check(NativeMiningApproachPlanner.TryStart(w,start,3.8,out var editPlan), "fresh vx capture");
        Check(w.Mine(selected.FieldId,selected.Ordinal,false)
            && editPlan.Advance(w,start,3.8,out _) == NativeMiningApproachPlanner.Progress.Stale,
            "accepted vr retires old candidate");
        Check(NativeMiningApproachPlanner.TryStart(w,start,3.8,out var bodyPlan), "fresh body capture");
        w.Bodies[0].Position += new V3(1,0,0);
        Check(bodyPlan.Advance(w,start,3.8,out _) == NativeMiningApproachPlanner.Progress.Stale,
            "direct body position tamper rejected");
        var other = Load(data, true);
        other.Bodies[100].Radius = double.NaN;
        Check(!NativeMiningApproachPlanner.TryStart(other,start,3.8,out _), "invalid nonasteroid obstacle radius rejected");
        other.Bodies[100].Radius = 12;
        Check(NativeMiningApproachPlanner.TryStart(other,start,3.8,out var obstaclePlan), "valid nonasteroid obstacle");
        other.Bodies[100].Radius = -1;
        Check(obstaclePlan.Advance(other,start,3.8,out _) == NativeMiningApproachPlanner.Progress.Stale,
            "invalid changed obstacle radius rejects path");
        var zeroLOD = Load(data);
        foreach (var b in zeroLOD.Bodies) b.Radius = 0; // streamed LOD is NOT current voxel bounds
        Check(NativeMiningApproachPlanner.TryStart(zeroLOD,start,3.8,out var lodPlan),
            "current source bounds independent of streamed LOD");
        for (int i=0; i<1024 && (state=lodPlan.Advance(zeroLOD,start,3.8,out selected))
            == NativeMiningApproachPlanner.Progress.Searching;i++) { }
        Check(state == NativeMiningApproachPlanner.Progress.Found && selected.FieldId == 34
            && selected.Ordinal == 0, "radius LOD cannot change selected original ray");
        // Published nonasteroid geometry still blocks movement to an otherwise valid
        // ferrite ray. Never assert success merely because the ray is unobstructed.
        var blocked = Load(data, true);
        var blocker = blocked.Bodies[100];
        blocker.Position = (start + selected.Stand) * .5;
        blocker.Radius = 35;
        Check(NativeMiningApproachPlanner.TryStart(blocked,start,3.8,out var blockedPlan),
            "source obstacle fixture captured");
        NativeMiningApproachPlanner.Selection safe = null;
        NativeMiningApproachPlanner.Progress blockedState = NativeMiningApproachPlanner.Progress.Searching;
        for (int i=0; i<1024 && blockedState == NativeMiningApproachPlanner.Progress.Searching; i++)
            blockedState = blockedPlan.Advance(blocked,start,3.8,out safe);
        Check(blockedState == NativeMiningApproachPlanner.Progress.Refused || safe != null
            && SegmentDistance(start,safe.Stand,blocker.Position) >= blocker.Radius + 3.8 + 12,
            "blocked path must never be reported clear");
        var packed = Load(data);
        Check(NativeMiningApproachPlanner.TryStart(packed,start,3.8,out var packedPlan),
            "fresh packed source capture");
        // Authored cells cannot be mutated via a public/castable List anymore.
        bool denied=false;
        try { ((System.Collections.Generic.IList<int>)packed.Bodies[0].Voxels)[0] += 1; }
        catch (NotSupportedException) { denied=true; }
        Check(denied,"public packed voxel alias cannot mutate a published world");
        packed.Bodies[0].SourceId += 1; // tracked authoritative source identity revision
        NativeMiningApproachPlanner.Progress corrupt = NativeMiningApproachPlanner.Progress.Searching;
        for (int i=0; i<1024 && corrupt == NativeMiningApproachPlanner.Progress.Searching; i++)
            corrupt = packedPlan.Advance(packed,start,3.8,out _);
        Check(corrupt == NativeMiningApproachPlanner.Progress.Stale,
            "final planner capture refuses tracked source identity corruption");
        var epochPlan = lodPlan;
        zeroLOD.BeginSectorEpoch(2,19);
        Check(epochPlan.Advance(zeroLOD,start,3.8,out _) == NativeMiningApproachPlanner.Progress.Stale,
            "MID/epoch/witness retirement");
        Console.WriteLine("PASS actual Core/source Haven planner " + checks + " assertions");
    }
}
