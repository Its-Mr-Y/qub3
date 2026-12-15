// Native mining presentation only. No client inventory or hit authority.
using System;
using System.Collections.Generic;
using Qub3.Proposed;

namespace Qub3.Native.Proposed.MiningAdapter
{
    public static class ProposedMiningWorldBridge
    {
        // Production-only synchronous lease. Never conflate with the public strict
        // capture: non-parser/legacy worlds still take the full validation path.
        internal static bool TryCaptureForFrame(World world, out MiningWorldCapture capture, out string reason)
        {
            if (world == null || !world.HasValidatedOwnedPublication)
                return TryCapture(world, out capture, out reason);
            capture = new MiningWorldCapture(world);
            if (capture.EnsureBoundedCurrent(out reason)) return true;
            capture = null;
            return false;
        }

        public static bool TryCapture(World world, out MiningWorldCapture capture, out string reason)
        {
            capture = null;
            if (!MiningWorldCapture.Published(world, out reason)) return false;
            var proposed = new MiningWorldCapture(world);
            if (!proposed.Validate(out reason)) return false;
            capture = proposed;
            return true;
        }
    }

    /// <summary>Single-threaded published scope. Requery every presentation; never a nearest-hit lease.</summary>
    public sealed class MiningWorldCapture
    {
        sealed class Entry
        {
            internal readonly Body Body;
            internal readonly SectorVoxelEdits.Field Field;
            internal readonly int Id, SourceId;
            internal readonly string Kind, SourceKind;
            internal readonly V3 Position;
            internal Entry(Body b)
            {
                Body = b;
                if (b == null) return;
                Field = b.Field; Id = b.Id; SourceId = b.SourceId;
                Kind = b.Kind; SourceKind = b.SourceKind; Position = b.Position;
            }
        }
        readonly Entry[] entries;
        readonly string sector;
        readonly object worldWitness, editWitness;
        public World World { get; }
        public long Epoch { get; }
        public int Mid { get; }
        bool retired;
        public bool IsCurrent => EnsureCurrent(out _);
        // Failed observation is terminal: a public Body list/position/packed/solid
        // mutation must not resurrect this capture after the caller observes it.
        bool EnsureCurrent(out string reason)
        {
            if (retired) return Fail("RetiredMiningWorldCapture", out reason);
            if (Validate(out reason)) return true;
            retired = true;
            return false;
        }

        internal MiningWorldCapture(World world)
        {
            World = world; Epoch = world.Edits.WorldEpoch; Mid = world.Mid; sector = world.Sector;
            worldWitness = world.ChangeWitness; editWitness = world.Edits.ChangeWitness;
            entries = new Entry[world.Bodies.Count];
            for (int i = 0; i < entries.Length; i++) entries[i] = new Entry(world.Bodies[i]);
        }
        static bool Fail(string text, out string reason) { reason = text; return false; }
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
        static bool PositionValid(V3 p) => Finite(p.X) && Finite(p.Y) && Finite(p.Z)
            && Math.Abs(p.X) <= 10000000 && Math.Abs(p.Y) <= 10000000 && Math.Abs(p.Z) <= 10000000;
        static bool Same(V3 a, V3 b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;

        internal static bool Published(World w, out string reason)
        {
            reason = null;
            if (w == null || !w.StrictSector || !w.Ready || w.VoxelSize != ProposedMiningRay.AstV)
                return Fail("WorldNotPublishedStrict", out reason);
            if (!w.Edits.IsValid || !w.Edits.Ready || w.Edits.WorldEpoch <= 0 || w.Edits.MatchId != w.Mid)
                return Fail("EditsNotPublishedForWorld", out reason);
            if (w.DeclaredBodyCount < 0 || w.DeclaredBodyCount != w.Bodies.Count)
                return Fail("IncompleteDeclaredBodies", out reason);
            if (w.DownloadVoxelIntegersExpected < 0 || w.DownloadVoxelIntegersReceived != w.DownloadVoxelIntegersExpected)
                return Fail("IncompleteWorldStream", out reason);
            return true;
        }

        internal bool EnsureBoundedCurrent(out string reason)
        {
            if (retired) return Fail("RetiredMiningWorldCapture", out reason);
            if (BoundedCurrent(out reason)) return true;
            retired = true;
            return false;
        }

        bool BoundedCurrent(out string reason)
        {
            if (!Published(World, out reason)) return false;
            if (!World.HasValidatedOwnedPublication
                || !ReferenceEquals(worldWitness, World.ChangeWitness)
                || !ReferenceEquals(editWitness, World.Edits.ChangeWitness)
                || World.Mid != Mid || World.Edits.WorldEpoch != Epoch || World.Sector != sector
                || World.Bodies.Count != entries.Length) return Fail("ChangedOwnedPublication", out reason);
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i]; var b = World.Bodies[i];
                if (!ReferenceEquals(e.Body, b) || b.Id != e.Id || b.Kind != e.Kind
                    || b.SourceKind != e.SourceKind || b.SourceId != e.SourceId
                    || !Same(b.Position, e.Position) || !PositionValid(b.Position)
                    || !ReferenceEquals(b.Field, e.Field)
                    || e.Field != null && (!e.Field.IsCurrent || !b.OwnsSolid(e.Field)))
                    return Fail("ChangedOwnedBody", out reason);
            }
            reason = null; return true;
        }

        internal bool Validate(out string reason)
        {
            if (!Published(World, out reason)) return false;
            if (!ReferenceEquals(worldWitness, World.ChangeWitness)
                || !ReferenceEquals(editWitness, World.Edits.ChangeWitness))
                return Fail("WorldOrVoxelWitnessChanged", out reason);
            if (World.Mid != Mid || World.Edits.WorldEpoch != Epoch || World.Sector != sector)
                return Fail("RetiredWorldScope", out reason);
            if (World.Bodies.Count != entries.Length) return Fail("ChangedBodyPublication", out reason);
            var ids = new HashSet<int>();
            var fields = new HashSet<SectorVoxelEdits.Field>();
            int count = 0, cells = 0;
            long integers = 0;
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i]; var b = World.Bodies[i];
                if (b == null || !ReferenceEquals(b, e.Body) || b.Id != i || b.Id != e.Id
                    || b.Kind != e.Kind || b.SourceKind != e.SourceKind || b.SourceId != e.SourceId
                    || !Same(b.Position, e.Position) || !PositionValid(b.Position))
                    return Fail("ChangedBodyIdentityOrOrder", out reason);
                integers += b.Voxels.Count;
                if (b.SourceKind != "asteroid")
                {
                    if (b.Field != null) return Fail("NonAsteroidFieldAlias", out reason);
                    continue;
                }
                var f = b.Field;
                if (b.Kind != "voxels" || f == null || !ReferenceEquals(f, e.Field) || !f.IsCurrent
                    || f.FieldId != b.SourceId || f.WireBodyId != b.Id
                    || !World.Edits.TryGetField(b.SourceId, out var owned) || !ReferenceEquals(owned, f)
                    || !ids.Add(b.SourceId) || !fields.Add(f))
                    return Fail("InvalidFieldIdentity", out reason);
                if (f.CellCount <= 0 || f.Packed.Count != b.Voxels.Count || f.Packed.Count != f.CellCount * 4)
                    return Fail("ChangedPackedLength", out reason);
                // RegisterField attaches the exact same solid HashSet to the field.
                // Check that alias once before reading packed ordinals; the two
                // ContainsSolid/Body.Solid lookups were duplicates for each cell.
                if (!b.OwnsSolid(f)) return Fail("ChangedFieldSolidBacking", out reason);
                int live = 0;
                for (int vi = 0; vi < f.CellCount; vi++)
                {
                    int k = vi * 4;
                    for (int j = 0; j < 4; j++)
                        if (b.Voxels[k + j] != f.Packed[k + j]) return Fail("ChangedPackedSourceOrdinal", out reason);
                    int x = f.Packed[k], y = f.Packed[k + 1], z = f.Packed[k + 2];
                    // Removed is a read-only HashSet adapter; this field's current
                    // ownership, epoch and witness were checked above. One lookup
                    // per cell still validates FULL authoritative occupancy.
                    bool occupied = !f.Removed.Contains(vi);
                    if (b.Solid.Contains((x, y, z)) != occupied)
                        return Fail("NonAuthoritativeOccupancy", out reason);
                    if (occupied) live++;
                }
                if (b.Solid.Count != live || live != f.CellCount - f.Mined.Count)
                    return Fail("NonAuthoritativeOccupancyCount", out reason);
                count++; cells += f.CellCount;
            }
            if (count != World.Edits.FieldCount || cells != World.Edits.TotalCells)
                return Fail("IncompleteAsteroidPublication", out reason);
            if (integers != World.DownloadVoxelIntegersReceived)
                return Fail("ChangedWorldPackedCount", out reason);
            reason = null;
            return true;
        }

        public bool TryQuery(V3 origin, V3 direction, double range, out ProposedMiningRay.Result result, out string reason)
        {
            result = null;
            if (!EnsureCurrent(out reason)) return false;
            var observation = ProposedMiningRay.Evaluate(World, origin, direction, range);
            if (observation.Status != ProposedMiningRay.Outcome.Hit && observation.Status != ProposedMiningRay.Outcome.Miss)
                return Fail("Ray" + observation.Status, out reason);
            result = observation;
            reason = null;
            return true;
        }

        // Synchronous same-thread query + map. A single full publication validation
        // covers the adjacent Core ray/map transaction: neither step invokes user
        // code, Pump, an edit callback or Unity. Standalone TryQuery/TryMap remain
        // independently strict and continue to validate on EVERY public call.
        internal bool TryQueryMapped(V3 origin, V3 direction, double range,
            out ProposedMiningRay.Result result, out MiningTargetHit hit, out string reason)
        {
            result = null; hit = null;
            if (!EnsureCurrent(out reason)) return false;
            result = ProposedMiningRay.Evaluate(World, origin, direction, range);
            if (result.Status != ProposedMiningRay.Outcome.Hit && result.Status != ProposedMiningRay.Outcome.Miss)
                return Fail("Ray" + result.Status, out reason);
            if (result.Status == ProposedMiningRay.Outcome.Hit)
                return MapValidated(result, out hit, out reason);
            reason = null;
            return true;
        }

        internal bool TryQueryMappedForFrame(V3 origin, V3 direction, double range,
            out ProposedMiningRay.Result result, out MiningTargetHit hit, out string reason)
        {
            result = null; hit = null;
            if (!EnsureBoundedCurrent(out reason)) return false;
            result = ProposedMiningRay.Evaluate(World, origin, direction, range);
            if (result.Status != ProposedMiningRay.Outcome.Hit && result.Status != ProposedMiningRay.Outcome.Miss)
                return Fail("Ray" + result.Status, out reason);
            if (result.Status == ProposedMiningRay.Outcome.Hit)
                return MapValidated(result, out hit, out reason);
            reason = null; return true;
        }

        public bool TryMap(ProposedMiningRay.Result result, out MiningTargetHit hit, out string reason)
        {
            hit = null;
            if (!EnsureCurrent(out reason)) return false;
            return MapValidated(result, out hit, out reason);
        }

        bool MapValidated(ProposedMiningRay.Result result, out MiningTargetHit hit, out string reason)
        {
            hit = null;
            if (result == null || result.Status != ProposedMiningRay.Outcome.Hit || result.Hit == null)
                return Fail("NotKnownHit", out reason);
            var c = result.Hit;
            if (!ReferenceEquals(c.World, World) || c.Epoch != Epoch || c.Mid != Mid || !c.IsCurrent
                || c.BodyId < 0 || c.BodyId >= entries.Length || !ReferenceEquals(entries[c.BodyId].Body, c.Body)
                || !ReferenceEquals(entries[c.BodyId].Field, c.SourceField)
                || c.FieldId != c.SourceId || c.SourceId != c.Body.SourceId
                || c.SourceOrdinal < 0 || c.SourceOrdinal >= c.SourceField.CellCount
                || c.SourceField.Packed[c.SourceOrdinal * 4 + 3] != c.Ore
                || c.Ore < 0 || c.Ore > 3 || !Finite(c.T) || c.T < 0)
                return Fail("StaleOrForeignCandidate", out reason);
            hit = new MiningTargetHit(c.Ore, c.T);
            reason = null;
            return true;
        }

        public bool TryLiveBounds(int sourceFieldId, out MiningLiveBounds bounds, out string reason) =>
            Bounds(sourceFieldId, false, out bounds, out reason);

        internal bool TryLiveBoundsForFrame(int sourceFieldId, out MiningLiveBounds bounds, out string reason) =>
            Bounds(sourceFieldId, true, out bounds, out reason);

        bool Bounds(int sourceFieldId, bool bounded, out MiningLiveBounds bounds, out string reason)
        {
            bounds = null;
            if (!(bounded ? EnsureBoundedCurrent(out reason) : EnsureCurrent(out reason))) return false;
            foreach (var e in entries)
            {
                if (e.SourceKind != "asteroid" || e.SourceId != sourceFieldId) continue;
                var f = e.Field;
                bounds = new MiningLiveBounds(e.Body, f, f.CenteredRadius,
                    f.LiveCount, f.LocalMin, f.LocalMax);
                reason = null;
                return true;
            }
            return Fail("UnknownSourceField", out reason);
        }
    }

    /// <summary>Fresh observation of original centered astRadius, not mesh/LOD/collision replacement.</summary>
    public sealed class MiningLiveBounds
    {
        public double CurrentCenteredRadius { get; }
        public int LiveCellCount { get; }
        public Body Body { get; }
        public SectorVoxelEdits.Field Field { get; }
        public int SourceId => Field.FieldId;
        public int WireBodyId => Field.WireBodyId;
        public bool HasOccupiedExtents => LiveCellCount > 0;
        // Remaining original local voxel-center extents, not surface extents or metres.
        public V3 LocalMin { get; }
        public V3 LocalMax { get; }
        internal MiningLiveBounds(Body body, SectorVoxelEdits.Field field, double radius, int live, V3 min, V3 max)
        { Body = body; Field = field; CurrentCenteredRadius = radius; LiveCellCount = live; LocalMin = min; LocalMax = max; }
    }
}
