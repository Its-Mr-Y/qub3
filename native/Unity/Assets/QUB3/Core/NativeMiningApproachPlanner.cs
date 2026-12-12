#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using Qub3.Native.Proposed.MiningAdapter;
using Qub3.Proposed;

namespace Qub3.Native
{
    // Developer observer ONLY: no Game.Step, input permission, authoritative command, or cached ray.
    // One ray maximum and 4096 packed ordinals inspected per render call. Accepted edits
    // invalidate the plan; neither a ray nor an old approach is reusable across world changes.
    public sealed class NativeMiningApproachPlanner
    {
        public enum Progress { Searching, Found, Refused, Stale }
        public sealed class Selection
        {
            public V3 Stand { get; internal set; }
            public V3 Cell { get; internal set; }
            public int FieldId { get; internal set; }
            public int Ordinal { get; internal set; }
        }
        sealed class Obstacle
        {
            internal Body Body;
            internal SectorVoxelEdits.Field Field;
            internal V3 Position;
            internal string Kind, SourceKind;
            internal int SourceId;
            internal double Radius;
        }
        readonly World world;
        readonly MiningWorldCapture capture;
        readonly object worldWitness, editWitness;
        readonly V3 start;
        readonly double hull;
        readonly List<Obstacle> obstacles = new List<Obstacle>();
        readonly List<Obstacle> rocks = new List<Obstacle>();
        int rockIndex, ordinal, fieldProbes;
        public int Attempts { get; private set; }
        public int Rays { get; private set; }
        public int Calls { get; private set; }
        public const int MaxAttempts = 240, MaxFieldProbes = 24, MaxOrdinalsPerCall = 4096;
        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        static bool ValidRadius(double v) => Finite(v) && v >= 0 && v <= 10000000;
        static bool Same(V3 a, V3 b) => a.X == b.X && a.Y == b.Y && a.Z == b.Z;
        static double SegmentDistance(V3 a, V3 b, V3 center)
        {
            V3 d = b - a;
            double t = d.Dot(d) > 0 ? Math.Max(0, Math.Min(1, (center - a).Dot(d) / d.Dot(d))) : 0;
            return (center - a - d * t).Length;
        }
        bool PathClear(V3 from, V3 to, Body selected)
        {
            foreach (var o in obstacles)
                if (o.Body != selected && o.Radius > 0
                    && SegmentDistance(from, to, o.Position) < o.Radius + hull + 12) return false;
            return true;
        }
        // Exactly the source centered astRadius from accepted occupancy. The bridge's full
        // source-ordinal/solid validation runs ONCE at capture and again at final selection,
        // not once for each of 100 asteroid bounds (the former O(fields * total cells) stall).
        static double LiveRadius(SectorVoxelEdits.Field f)
        {
            double max = 0; int live = 0;
            for (int vi = 0; vi < f.CellCount; vi++)
            {
                if (f.IsRemoved(vi)) continue;
                live++;
                int k = vi * 4;
                double x = f.Packed[k], y = f.Packed[k + 1], z = f.Packed[k + 2];
                max = Math.Max(max, x * x + y * y + z * z);
            }
            return live == 0 ? 0 : (Math.Sqrt(max) + .6) * ProposedMiningRay.AstV;
        }
        NativeMiningApproachPlanner(World w, MiningWorldCapture published, V3 origin, double radius)
        {
            world = w; capture = published; worldWitness = w.ChangeWitness;
            editWitness = w.Edits.ChangeWitness; start = origin; hull = radius;
            foreach (var b in w.Bodies)
            {
                var o = new Obstacle { Body = b, Field = b.Field, Position = b.Position, Kind = b.Kind,
                    SourceKind = b.SourceKind, SourceId = b.SourceId,
                    Radius = b.SourceKind == "asteroid" ? LiveRadius(b.Field) : b.Radius };
                obstacles.Add(o);
                if (b.SourceKind == "asteroid") rocks.Add(o);
            }
            rocks.Sort((a, b) => (a.Position - start).Length.CompareTo((b.Position - start).Length));
        }
        public static bool TryStart(World w, V3 origin, double hull, out NativeMiningApproachPlanner plan)
        {
            plan = null;
            if (!ValidRadius(hull) || hull <= 0 || !Finite(origin.X) || !Finite(origin.Y)
                || !Finite(origin.Z) || Math.Abs(origin.X) > 10000000
                || Math.Abs(origin.Y) > 10000000 || Math.Abs(origin.Z) > 10000000
                || !ProposedMiningWorldBridge.TryCapture(w, out var published, out _)) return false;
            var candidate = new NativeMiningApproachPlanner(w, published, origin, hull);
            foreach (var o in candidate.obstacles)
                if (!ValidRadius(o.Radius)) return false;
            if (!candidate.Current(w, origin, hull) || !published.IsCurrent) return false;
            plan = candidate;
            return true;
        }
        // Same-thread witness guards every accepted publication/edit. Also detect direct changes
        // of public body identity/position/radius that do not rotate a publication witness.
        public bool Current(World w, V3 origin, double radius)
        {
            if (!ReferenceEquals(world, w) || !ReferenceEquals(worldWitness, w.ChangeWitness)
                || !ReferenceEquals(editWitness, w.Edits.ChangeWitness)
                || !w.StrictSector || !w.Ready || !w.Edits.IsValid || !w.Edits.Ready
                || w.Mid != capture.Mid || w.Edits.MatchId != capture.Mid || w.Edits.WorldEpoch != capture.Epoch
                || w.Bodies.Count != obstacles.Count || !ValidRadius(radius) || radius != hull
                || !Finite(origin.X) || !Finite(origin.Y) || !Finite(origin.Z)
                || (start - origin).Length > 1) return false;
            for (int i = 0; i < obstacles.Count; i++)
            {
                var o = obstacles[i]; var b = w.Bodies[i];
                if (!ReferenceEquals(b, o.Body) || b.Id != i || !Same(b.Position, o.Position)
                    || !ReferenceEquals(b.Field, o.Field) || b.SourceKind != o.SourceKind
                    || b.Kind != o.Kind || b.SourceId != o.SourceId
                    || o.Field == null && (!ValidRadius(b.Radius) || b.Radius != o.Radius)) return false;
            }
            return true;
        }
        public Progress Advance(World w, V3 origin, double radius, out Selection selected)
        {
            selected = null; Calls++;
            if (!Current(w, origin, radius)) return Progress.Stale;
            int inspected = 0;
            while (rockIndex < rocks.Count && Attempts < MaxAttempts && inspected < MaxOrdinalsPerCall)
            {
                var o = rocks[rockIndex]; var f = o.Field; var body = o.Body;
                if (o.Radius <= 0 || fieldProbes >= MaxFieldProbes || ordinal >= f.CellCount)
                { rockIndex++; ordinal = 0; fieldProbes = 0; continue; }
                int vi = ordinal++, k = vi * 4;
                inspected++;
                if (f.Packed[k + 3] != 0 || f.IsRemoved(vi)) continue;
                Attempts++; fieldProbes++;
                V3 point = body.Position + new V3(f.Packed[k], f.Packed[k + 1], f.Packed[k + 2]) * ProposedMiningRay.AstV;
                V3 away = start - body.Position;
                if (away.Length < 1) return Progress.Searching;
                V3 proposed = body.Position + away / away.Length * Math.Max(o.Radius + hull + 28, 55);
                if (SegmentDistance(start, proposed, body.Position) < o.Radius + hull + 8
                    || !PathClear(start, proposed, body)) return Progress.Searching;
                V3 dir = point - proposed;
                if (dir.Length < 1 || dir.Length > 165) return Progress.Searching;
                // The ORIGINAL ray traverses the ORIGINAL world body order, never rocks' planning order.
                Rays++;
                var ray = ProposedMiningRay.Evaluate(world, proposed, dir / dir.Length, 170);
                if (ray.Status != ProposedMiningRay.Outcome.Hit || ray.Hit?.BodyId != body.Id
                    || ray.Hit.SourceOrdinal != vi || ray.Hit.Ore != 0) return Progress.Searching;
                if (!Current(w, origin, radius) || !capture.IsCurrent
                    || !PathClear(origin, proposed, body)
                    || SegmentDistance(origin, proposed, body.Position) < o.Radius + hull + 8)
                    return Progress.Stale;
                selected = new Selection { Stand = proposed, Cell = point, FieldId = f.FieldId, Ordinal = vi };
                return Progress.Found;
            }
            return rockIndex >= rocks.Count || Attempts >= MaxAttempts ? Progress.Refused : Progress.Searching;
        }
    }
}
#endif
