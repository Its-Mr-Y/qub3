// Current-source generated authored cells, accepted-edit radius/extent hash at EVERY edit.
// Test-only .NET 8 verifier, not a gameplay, Unity or authority implementation.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.Proposed.MiningAdapter;

static class WorldOwnedPerformanceChecks
{
    static void Check(bool ok, string message)
    { if (!ok) throw new Exception("owned world edit oracle: " + message); }
    static string Hex(byte[] b) => BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
    static string Hash(SectorVoxelEdits.Field f)
    {
        using var stream = new MemoryStream(36);
        using (var w = new BinaryWriter(stream, System.Text.Encoding.ASCII, true))
        {
            w.Write(f.LiveCount); w.Write(f.CenteredRadius);
            foreach (var n in new[] { f.LocalMin.X, f.LocalMin.Y, f.LocalMin.Z,
                f.LocalMax.X, f.LocalMax.Y, f.LocalMax.Z }) w.Write((int)n);
        }
        return Hex(SHA256.HashData(stream.ToArray()));
    }
    static void Main(string[] args)
    {
        var input = JObject.Parse(File.ReadAllText(args[0]));
        var world = new World { StrictSector = true };
        world.BeginSectorEpoch(1, 77);
        foreach (JObject message in (JArray)input["frames"]) world.Read(message);
        Check(world.Ready && world.HasValidatedOwnedPublication && world.Bodies.Count == 1
            && world.Edits.FieldCount == 1, "full original authored publication");
        var b = world.Bodies[0]; var f = b.Field;
        Check(b.SourceId == 0 && f != null && f.IsCurrent && b.OwnsSolid(f), "owned field backing");
        byte[] bytes = b.Voxels.Select(n => unchecked((byte)n)).ToArray();
        Check(Hex(SHA256.HashData(bytes)) == (string)input["authoredCellHash"],
            "original source ordinal/ore packed-byte hash");
        Check(ProposedMiningWorldBridge.TryCaptureForFrame(world, out var lease, out _), "validated initial lease");
        int count = 0;
        foreach (JObject edit in (JArray)input["edits"])
        {
            int ordinal = (int)edit["ordinal"]; bool removed = (bool)edit["removed"];
            Check(world.Mine(0, ordinal, removed), "accepted vx/vr changed at " + count);
            Check(world.HasValidatedOwnedPublication, "accepted writer kept trusted owner seal at " + count);
            Check(Hash(f) == (string)edit["boundsHash"], "original astRadius + extent hash at edit " + count);
            Check(ProposedMiningWorldBridge.TryCaptureForFrame(world, out var latest, out _)
                && latest.TryLiveBoundsForFrame(0, out var bounds, out _)
                && bounds.CurrentCenteredRadius == f.CenteredRadius && bounds.LiveCellCount == f.LiveCount,
                "fresh bounded lease/source bounds at edit " + count);
            if (count == 0) Check(!lease.EnsureBoundedCurrent(out _), "old lease retires on first accepted edit");
            count++;
        }
        Check(count == 20032 && !lease.EnsureBoundedCurrent(out _), "all edits and terminal old lease");
        Console.WriteLine("PASS original source 20032 accepted edits, exact packed cell hash + changing radius/extent hash per edit");
    }
}
