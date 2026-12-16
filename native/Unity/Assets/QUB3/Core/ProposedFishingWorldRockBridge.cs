// OUTPUT ONLY. No Game/Host/input/renderer integration or fishing authority.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native.ProposedFishingRope
{
    public enum WorldRockFailure
    {
        None, MissingWorld, MissingCallerScopeGuard, CallerScopeRetired, CallerScopeGuardThrew,
        InvalidDeclaredBodyCount, WorldNotPublishedStrict, InvalidWorldMetadata,
        EditsNotPublishedForWorld, IncompleteWorldStream, ChangedWorldScope,
        ChangedWorldMetadata, ChangedBodyCount, InvalidBodyIdentityOrOrder,
        ChangedBodyMetadata, UnsupportedShape, InvalidBodyGeometry, UnexpectedVoxelData,
        InvalidSourceIdentity, InvalidFieldIdentity, InvalidPackedLength, InvalidPackedCell,
        PackedNotSortedUnique, ChangedPackedCells, ChangedRemovals, InvalidOccupancy,
        IncompleteFieldPublication, InvalidHulkRadius, Retired
    }

    public static class ProposedFishingWorldRockBridge
    {
        /// <summary>
        /// Same-thread only. publishedBodyCount is the accepted declared strict begin count,
        /// not an inferred current List.Count. Guard must bind actual Game.World/generation
        /// and retire on every accepted edit/publication revision, even changes later undone.
        /// No callback exceptions escape as successful admission. No source is modified.
        /// </summary>
        public static bool TryCapture(World world, int publishedBodyCount, Func<bool> callerScopeCurrent,
            out FishingWorldRockCapture capture, out WorldRockFailure failure)
        {
            capture = null;
            if (world == null) { failure = WorldRockFailure.MissingWorld; return false; }
            if (callerScopeCurrent == null) { failure = WorldRockFailure.MissingCallerScopeGuard; return false; }
            if (publishedBodyCount < 0 || publishedBodyCount > 512)
            { failure = WorldRockFailure.InvalidDeclaredBodyCount; return false; }
            var candidate = new FishingWorldRockCapture(world, publishedBodyCount, callerScopeCurrent);
            if (!candidate.Initialize(out failure)) return false;
            capture = candidate;
            return true;
        }
    }

    /// <summary>
    /// Immutable rocks plus an exact, terminal currentness guard. IsCurrent/TryGetRocks do
    /// full cell and occupancy scans; no constant-time or frame-budget claim. Returned DTOs
    /// can be retained as history, but MUST NOT be consumed as current after guard failure.
    /// Cannot observe edits undone between calls: required caller revision guard covers them.
    /// </summary>
    public sealed class FishingWorldRockCapture
    {
        sealed class Entry
        {
            internal Body Body;
            internal SectorVoxelEdits.Field Field;
            internal int Id, SourceId, Tint;
            internal string Kind, SourceKind;
            internal V3 Position, Half;
            internal double Radius;
            internal int[] Packed;
            internal bool[] Removed;
            internal FishingRock Rock;
        }
        readonly Func<bool> callerScopeCurrent;
        readonly int publishedBodyCount;
        readonly string sector;
        readonly double bound, voxelSize, torusRadius, torusTube;
        readonly long declaredIntegers, receivedIntegers;
        readonly JArray gates, clouds;
        readonly string gatesBytes, cloudsBytes;
        readonly object worldWriterWitness, worldChangeWitness, editsChangeWitness;
        bool ownedFastLease;
        Entry[] entries;
        ReadOnlyCollection<FishingRock> rocks;
        WorldRockFailure retired;
        public World World { get; }
        public long Epoch { get; }
        public int Mid { get; }
        public bool IsCurrent => Validate(out _);
        public IReadOnlyList<FishingRock> Rocks
        {
            get
            {
                if (!TryGetRocks(out var result, out var failure))
                    throw new InvalidOperationException("Retired fishing world rocks: " + failure);
                return result;
            }
        }
        internal FishingWorldRockCapture(World world, int count, Func<bool> guard)
        {
            World = world; publishedBodyCount = count; callerScopeCurrent = guard;
            Epoch = world.Edits.WorldEpoch; Mid = world.Mid; sector = world.Sector;
            bound = world.Bound; voxelSize = world.VoxelSize;
            torusRadius = world.TorusRadius; torusTube = world.TorusTube;
            declaredIntegers = world.DownloadVoxelIntegersExpected;
            receivedIntegers = world.DownloadVoxelIntegersReceived;
            gates=world.Gates; clouds=world.Clouds;
            gatesBytes=gates?.ToString(Formatting.None); cloudsBytes=clouds?.ToString(Formatting.None);
            worldWriterWitness = world.WriterWitness;
            worldChangeWitness = world.ChangeWitness;
            editsChangeWitness = world.Edits.ChangeWitness;
        }
        bool FastWitnessCurrent() => ownedFastLease
            && World.HasValidatedOwnedPublication
            && ReferenceEquals(World.WriterWitness, worldWriterWitness)
            && ReferenceEquals(World.ChangeWitness, worldChangeWitness)
            && ReferenceEquals(World.Edits.ChangeWitness, editsChangeWitness);
        public void Retire() { if (retired == WorldRockFailure.None) retired = WorldRockFailure.Retired; }
        bool Fail(WorldRockFailure value, out WorldRockFailure failure)
        {
            if (retired == WorldRockFailure.None) retired = value;
            failure = retired; return false;
        }
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static bool Vector(V3 p) => Finite(p.X) && Finite(p.Y) && Finite(p.Z)
            && Math.Abs(p.X) <= 10000000 && Math.Abs(p.Y) <= 10000000 && Math.Abs(p.Z) <= 10000000;
        // Byte-sensitive doubles, including signed zero. No radius/count-only fingerprint.
        static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);
        static bool Same(V3 a, V3 b) => Same(a.X,b.X) && Same(a.Y,b.Y) && Same(a.Z,b.Z);
        bool Published(out WorldRockFailure failure, bool invokeScope = true, bool skipJsonCheck = false)
        {
            if (retired != WorldRockFailure.None) { failure = retired; return false; }
            if (invokeScope)
            {
                bool current;
                try { current = callerScopeCurrent(); }
                catch { return Fail(WorldRockFailure.CallerScopeGuardThrew, out failure); }
                if (!current) return Fail(WorldRockFailure.CallerScopeRetired, out failure);
            }
            if (!World.StrictSector || !World.Ready)
                return Fail(WorldRockFailure.WorldNotPublishedStrict, out failure);
            if (World.Sector != "hub" && World.Sector != "quarry" && World.Sector != "haven" && World.Sector != "abyss"
                && World.Sector != "drift" && World.Sector != "foundry" && World.Sector != "reach" && World.Sector != "rim"
                && World.Sector != "gravlab"
                || !Finite(World.Bound) || World.Bound <= 0 || World.Bound > 10000000
                || World.VoxelSize != 1.5 || !Finite(World.TorusRadius) || World.TorusRadius <= 0
                || World.TorusRadius > 10000000 || !Finite(World.TorusTube) || World.TorusTube <= 0 || World.TorusTube > 10000000)
                return Fail(WorldRockFailure.InvalidWorldMetadata, out failure);
            var edits = World.Edits;
            if (!edits.IsValid || !edits.Ready || edits.PendingCount != 0 || edits.WorldEpoch <= 0 || edits.MatchId != World.Mid)
                return Fail(WorldRockFailure.EditsNotPublishedForWorld, out failure);
            if (World.Mid != Mid || edits.WorldEpoch != Epoch || World.Sector != sector)
                return Fail(WorldRockFailure.ChangedWorldScope, out failure);
            if (gates == null || clouds == null || !ReferenceEquals(World.Gates,gates) || !ReferenceEquals(World.Clouds,clouds)
                || (!skipJsonCheck && (gates.ToString(Formatting.None) != gatesBytes || clouds.ToString(Formatting.None) != cloudsBytes))
                || !Same(World.Bound,bound) || !Same(World.VoxelSize,voxelSize)
                || !Same(World.TorusRadius,torusRadius) || !Same(World.TorusTube,torusTube))
                return Fail(WorldRockFailure.ChangedWorldMetadata, out failure);
            if (declaredIntegers < 0 || declaredIntegers != receivedIntegers
                || World.DownloadVoxelIntegersExpected != declaredIntegers || World.DownloadVoxelIntegersReceived != receivedIntegers)
                return Fail(WorldRockFailure.IncompleteWorldStream, out failure);
            if (World.Bodies.Count != publishedBodyCount)
                return Fail(WorldRockFailure.ChangedBodyCount, out failure);
            failure = WorldRockFailure.None; return true;
        }
        internal bool Initialize(out WorldRockFailure failure)
        {
            if (!Published(out failure)) return false;
            entries = new Entry[publishedBodyCount];
            var result = new FishingRock[publishedBodyCount];
            for (int i=0; i<entries.Length; i++)
            {
                var b = World.Bodies[i];
                if (b == null || b.Id != i) return Fail(WorldRockFailure.InvalidBodyIdentityOrOrder, out failure);
                entries[i] = new Entry { Body=b, Field=b.Field, Id=b.Id, SourceId=b.SourceId, Tint=b.Tint,
                    Kind=b.Kind, SourceKind=b.SourceKind, Position=b.Position, Half=b.Half, Radius=b.Radius,
                    Packed=new List<int>(b.Voxels).ToArray(), Removed=new bool[b.Voxels.Count/4] };
            }
            // The second external scope call precedes the LAST complete cell scan.
            // A caller mutating public voxels/solids inside its guard cannot change
            // them after validation and still publish this capture as current.
            if (!Published(out failure) || !CheckEntries(true, out failure)) return false;
            for (int i=0; i<entries.Length; i++) result[i] = entries[i].Rock;
            rocks = Array.AsReadOnly(result);
            if (!Published(out failure, false)) return false;
            ownedFastLease = World.HasValidatedOwnedPublication
                && ReferenceEquals(World.WriterWitness, worldWriterWitness)
                && ReferenceEquals(World.ChangeWitness, worldChangeWitness)
                && ReferenceEquals(World.Edits.ChangeWitness, editsChangeWitness);
            return true;
        }
        bool CheckEntries(bool initialize, out WorldRockFailure failure)
        {
            var asteroidIds = new HashSet<int>();
            var hulkIds = new HashSet<int>();
            int fields=0, fieldCells=0; long integers=0;
            for (int i=0; i<entries.Length; i++)
            {
                var e = entries[i]; var b = World.Bodies[i];
                if (b == null || !ReferenceEquals(b,e.Body) || b.Id != e.Id || b.Id != i)
                    return Fail(WorldRockFailure.InvalidBodyIdentityOrOrder, out failure);
                if (b.Kind != e.Kind || b.SourceKind != e.SourceKind || b.SourceId != e.SourceId || b.Tint != e.Tint
                    || !Same(b.Position,e.Position) || !Same(b.Half,e.Half) || !Same(b.Radius,e.Radius))
                    return Fail(WorldRockFailure.ChangedBodyMetadata, out failure);
                if (!Vector(b.Position) || !Vector(b.Half) || !Finite(b.Radius) || b.Radius < 0 || b.Radius > 10000000)
                    return Fail(WorldRockFailure.InvalidBodyGeometry, out failure);
                if (!ReferenceEquals(b.Field,e.Field)) return Fail(WorldRockFailure.InvalidFieldIdentity, out failure);
                FishingRockKind kind;
                switch (b.Kind)
                {
                    case "sphere": kind=FishingRockKind.Sphere; break;
                    case "box": kind=FishingRockKind.Box; break;
                    case "halo": kind=FishingRockKind.HubHalo; break;
                    case "core": kind=FishingRockKind.HubCore; break;
                    case "ring": kind=FishingRockKind.HubRing; break;
                    case "voxels": kind=FishingRockKind.Voxels; break;
                    default: return Fail(WorldRockFailure.UnsupportedShape, out failure);
                }
                integers += b.Voxels.Count;
                if (kind != FishingRockKind.Voxels)
                {
                    if (b.Field != null || b.Voxels.Count != 0 || b.Solid.Count != 0 || b.SourceKind != null || b.SourceId != -1)
                        return Fail(WorldRockFailure.UnexpectedVoxelData, out failure);
                    // Actual source boxes have strictly positive authored half extents. Missing half
                    // is collapsed to zero by World.Read; do not bless that as a known box.
                    if (kind == FishingRockKind.Box && (b.Half.X <= 0 || b.Half.Y <= 0 || b.Half.Z <= 0))
                        return Fail(WorldRockFailure.InvalidBodyGeometry, out failure);
                    if (initialize) e.Rock = new FishingRock(kind,b.Position,b.Radius,kind==FishingRockKind.Box ? b.Half : (V3?)null);
                    continue;
                }
                bool hulk = b.SourceKind == "hulk";
                if ((!hulk && b.SourceKind != "asteroid") || b.SourceId < 0
                    || !(hulk ? hulkIds : asteroidIds).Add(b.SourceId) || !hulk && (b.SourceId >= 512 || b.Tint < 0 || b.Tint > 3))
                    return Fail(WorldRockFailure.InvalidSourceIdentity, out failure);
                if (b.Voxels.Count == 0 || b.Voxels.Count % 4 != 0 || b.Voxels.Count != e.Packed.Length)
                    return Fail(WorldRockFailure.InvalidPackedLength, out failure);
                var f = b.Field;
                if (hulk)
                {
                    if (f != null) return Fail(WorldRockFailure.InvalidFieldIdentity, out failure);
                }
                else
                {
                    if (f == null || !f.IsCurrent || f.FieldId != b.SourceId || f.WireBodyId != b.Id
                        || !World.Edits.TryGetField(b.SourceId,out var owned) || !ReferenceEquals(owned,f)
                        || f.Packed.Count != e.Packed.Length || f.CellCount != e.Removed.Length)
                        return Fail(WorldRockFailure.InvalidFieldIdentity, out failure);
                    // RegisterField attaches the exact Body.Solid set to Field. This
                    // identity proof makes the two per-cell solid lookups identical;
                    // do NOT skip either occupancy membership or packed comparison.
                    if (!b.OwnsSolid(f)) return Fail(WorldRockFailure.InvalidOccupancy, out failure);
                    fields++; fieldCells += f.CellCount;
                }
                int previous=-1, live=0, removedCount=0; double maxSquared=0;
                var removedOrdinals = initialize ? new List<int>() : null;
                for (int vi=0; vi<e.Removed.Length; vi++)
                {
                    int k=vi*4, x=e.Packed[k], y=e.Packed[k+1], z=e.Packed[k+2], material=e.Packed[k+3];
                    for(int j=0;j<4;j++)
                        if (b.Voxels[k+j] != e.Packed[k+j] || !hulk && f.Packed[k+j] != e.Packed[k+j])
                            return Fail(WorldRockFailure.ChangedPackedCells, out failure);
                    if (x < -128 || x > 127 || y < -128 || y > 127 || z < -128 || z > 127
                        || material < 0 || material > (hulk ? 4 : 3))
                        return Fail(WorldRockFailure.InvalidPackedCell, out failure);
                    int key=((x+128)<<16)|((y+128)<<8)|(z+128);
                    if (key <= previous) return Fail(WorldRockFailure.PackedNotSortedUnique, out failure);
                    previous=key;
                    // The field's exact ownership/epoch was checked above; Removed is
                    // its read-only HashSet adapter, never a mutable cached snapshot.
                    bool removed=!hulk && f.Removed.Contains(vi);
                    if (initialize) e.Removed[vi]=removed;
                    else if (removed != e.Removed[vi]) return Fail(WorldRockFailure.ChangedRemovals, out failure);
                    if (removed) { removedCount++; if(initialize) removedOrdinals.Add(vi); }
                    else { live++; maxSquared=Math.Max(maxSquared,x*x+y*y+z*z); }
                    if (b.Solid.Contains((x,y,z)) == removed)
                        return Fail(WorldRockFailure.InvalidOccupancy, out failure);
                }
                if (b.Solid.Count != live || !hulk && f.Mined.Count != removedCount)
                    return Fail(WorldRockFailure.InvalidOccupancy, out failure);
                double radius=live>0 ? (Math.Sqrt(maxSquared)+.6)*1.5 : 0;
                // Source hulk constructors call astRadius(h,null) once; goneOf ignores all
                // mining on hulks. Preserve and audit that original fixed radius, not asteroid edits.
                if (hulk && !Same(radius,b.Radius)) return Fail(WorldRockFailure.InvalidHulkRadius, out failure);
                if (initialize) e.Rock = new FishingRock(kind,b.Position,hulk ? b.Radius : radius,
                    packedVoxels:e.Packed,removedSourceOrdinals:removedOrdinals,hulk:hulk);
            }
            if (fields != World.Edits.FieldCount || fieldCells != World.Edits.TotalCells)
                return Fail(WorldRockFailure.IncompleteFieldPublication, out failure);
            if (integers != receivedIntegers) return Fail(WorldRockFailure.IncompleteWorldStream, out failure);
            failure=WorldRockFailure.None; return true;
        }
        bool Validate(out WorldRockFailure failure)
        {
            // Fast O(1) lease for sealed parser-owned worlds whose immutable witnesses have
            // not changed across both scope observations; avoids rescanning ~670k voxels/frame.
            if (FastWitnessCurrent())
            {
                if (!Published(out failure, true, true) || !Published(out failure, true, true)) return false;
                if (FastWitnessCurrent() && Published(out failure, false, true)) return true;
                return CheckEntries(false, out failure) && Published(out failure, false);
            }
            // Preserve BOTH external scope observations, but run the complete source
            // scan AFTER the last potentially reentrant caller callback. Only pure
            // metadata checks (no callback) follow the scan on this same thread.
            return Published(out failure) && Published(out failure)
                && CheckEntries(false,out failure) && Published(out failure, false);
        }
        public bool TryGetRocks(out IReadOnlyList<FishingRock> result, out WorldRockFailure failure)
        {
            result=null;
            if (!Validate(out failure)) return false;
            result=rocks; return true;
        }
    }
}
