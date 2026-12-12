// Native mining presentation only. No client inventory or hit authority.
using System;
using Qub3.Native;

namespace Qub3.Proposed
{
    /// <summary>Single-threaded presentation query over a published strict original world.</summary>
    public static class ProposedMiningRay
    {
        public const double AstV = 1.5;
        public const double BeamWidth = 3.2 * AstV;
        public enum Outcome { UnknownInput, UnavailableWorld, InvalidField, Miss, Hit }

        public sealed class Result
        {
            public Outcome Status { get; }
            public Candidate Hit { get; }
            internal Result(Outcome status, Candidate hit = null) { Status = status; Hit = hit; }
        }

        public sealed class Candidate
        {
            public World World { get; }
            public Body Body { get; }
            public SectorVoxelEdits.Field SourceField { get; }
            public int BodyId { get; }
            public int FieldId { get; }
            public int SourceId { get; }
            public string SourceKind { get; }
            public int SourceOrdinal { get; }
            public double T { get; }
            public int Ore { get; }
            public long Epoch { get; }
            public int Mid { get; }
            readonly V3 position;
            internal Candidate(World world, Body body, int vi, double t)
            {
                World = world; Body = body; SourceField = body.Field;
                BodyId = body.Id; SourceId = body.SourceId; SourceKind = body.SourceKind;
                FieldId = SourceField.FieldId; SourceOrdinal = vi; T = t;
                Ore = SourceField.Packed[vi * 4 + 3];
                Epoch = world.Edits.WorldEpoch; Mid = world.Mid; position = body.Position;
            }
            // Identity/occupancy currentness, NOT a promise this is still the nearest hit.
            // Requery after any edit, pose change or frame. Never send this as a Mine command.
            public bool IsCurrent => Available(World) && World.Mid == Mid
                && World.Edits.WorldEpoch == Epoch && SourceField.IsCurrent
                && ReferenceEquals(Body.Field, SourceField) && Body.Id == BodyId
                && Body.SourceId == SourceId && Body.SourceKind == SourceKind && Body.Kind == "voxels"
                && SourceField.FieldId == FieldId && SourceField.WireBodyId == BodyId
                && Body.Position.X == position.X && Body.Position.Y == position.Y && Body.Position.Z == position.Z
                && BodyId >= 0 && BodyId < World.Bodies.Count && ReferenceEquals(World.Bodies[BodyId], Body)
                && !SourceField.IsRemoved(SourceOrdinal);
        }

        static bool Available(World w) => w != null && w.StrictSector && w.Ready
            && w.VoxelSize == AstV && w.Edits.IsValid && w.Edits.Ready && w.Edits.MatchId == w.Mid;
        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        static bool Bounded(double v) => Finite(v) && Math.Abs(v) <= 10000000;
        // Explicit defensive domain, not a new source gameplay rule. Original callers supply unit aim.
        static bool Input(V3 o, V3 d, double range) => Bounded(o.X) && Bounded(o.Y) && Bounded(o.Z)
            && Finite(d.X) && Finite(d.Y) && Finite(d.Z) && Math.Abs(d.Dot(d) - 1) <= 1e-6
            && Finite(range) && range >= 0 && range <= 10000000;

        public static Result Evaluate(World world, V3 origin, V3 direction, double range)
        {
            if (!Input(origin, direction, range)) return new Result(Outcome.UnknownInput);
            if (!Available(world)) return new Result(Outcome.UnavailableWorld);
            int fields = 0;
            // Validate the complete candidate set before returning even an early hit.
            foreach (var body in world.Bodies)
            {
                if (body == null) return new Result(Outcome.InvalidField);
                if (body.SourceKind != "asteroid") continue; // hulks/stations/gates/capitals are NOT mining fields
                var f = body.Field;
                if (body.Kind != "voxels" || f == null || !f.IsCurrent || f.FieldId != body.SourceId
                    || f.WireBodyId != body.Id || body.Id < 0 || body.Id >= world.Bodies.Count
                    || !ReferenceEquals(world.Bodies[body.Id], body)
                    || !Bounded(body.Position.X) || !Bounded(body.Position.Y) || !Bounded(body.Position.Z))
                    return new Result(Outcome.InvalidField);
                fields++;
            }
            if (fields != world.Edits.FieldCount) return new Result(Outcome.InvalidField);
            Candidate best = null;
            // native-protocol.world streams M.rocks = field.concat(hulks, station bodies).
            // Preserve that asteroid subsequence, never sort by source ID, distance or wire ID.
            foreach (var body in world.Bodies)
            {
                if (body.SourceKind != "asteroid") continue;
                var f = body.Field;
                double r = Radius(f);
                if (r == 0) continue;
                V3 delta = body.Position - origin;
                double t = delta.Dot(direction);
                if (t < -r || t > range + r) continue;
                if (delta.Dot(delta) - t * t > r * r) continue;
                double limit = best == null ? range : best.T;
                var h = Dda(world, body, origin, direction, limit) ?? Near(world, body, origin, direction, limit);
                if (h != null && (best == null || h.T < best.T)) best = h;
            }
            return new Result(best == null ? Outcome.Miss : Outcome.Hit, best);
        }

        // Browser astRadius runs on initial mined state and EVERY vx/vr. Native Body.Radius is
        // only streamed once; derive the same radius without mutating shared world/collision state.
        static double Radius(SectorVoxelEdits.Field f)
        {
            double max = 0;
            for (int i = 0; i < f.CellCount; i++)
            {
                if (f.IsRemoved(i)) continue;
                int k = i * 4;
                double x = f.Packed[k], y = f.Packed[k + 1], z = f.Packed[k + 2];
                double m = x * x + y * y + z * z;
                if (m > max) max = m;
            }
            return f.CellCount - f.Mined.Count > 0 ? (Math.Sqrt(max) + .6) * AstV : 0;
        }

        static Candidate Near(World w, Body b, V3 o, V3 d, double range)
        {
            var f = b.Field;
            int best = -1;
            double bt = range;
            double ox = o.X - b.Position.X, oy = o.Y - b.Position.Y, oz = o.Z - b.Position.Z;
            for (int i = 0; i < f.CellCount; i++)
            {
                if (f.IsRemoved(i)) continue;
                double wx = f.Packed[i * 4] * AstV - ox,
                    wy = f.Packed[i * 4 + 1] * AstV - oy,
                    wz = f.Packed[i * 4 + 2] * AstV - oz;
                double t = wx * d.X + wy * d.Y + wz * d.Z;
                if (t < 0 || t > bt) continue;
                if (wx * wx + wy * wy + wz * wz - t * t < BeamWidth * BeamWidth)
                { bt = t; best = i; } // equal t: later packed/source ordinal wins
            }
            return best < 0 ? null : new Candidate(w, b, best, bt);
        }

        static double JsRound(double n) => Math.Floor(n + .5); // Math.round(-.5) is -0, not -1
        static Candidate Dda(World w, Body b, V3 o, V3 d, double range)
        {
            var f = b.Field;
            double px = (o.X - b.Position.X) / AstV, py = (o.Y - b.Position.Y) / AstV,
                pz = (o.Z - b.Position.Z) / AstV, maxT = range / AstV;
            // Doubles avoid overflow for finite distant origins. Lookup only inside strict Int8 bounds.
            double ix = JsRound(px), iy = JsRound(py), iz = JsRound(pz);
            int sx = d.X >= 0 ? 1 : -1, sy = d.Y >= 0 ? 1 : -1, sz = d.Z >= 0 ? 1 : -1;
            double dx = Math.Abs(1 / (d.X == 0 ? 1e-9 : d.X)),
                dy = Math.Abs(1 / (d.Y == 0 ? 1e-9 : d.Y)),
                dz = Math.Abs(1 / (d.Z == 0 ? 1e-9 : d.Z));
            double tx = (sx > 0 ? ix + .5 - px : px - (ix - .5)) * dx,
                ty = (sy > 0 ? iy + .5 - py : py - (iy - .5)) * dy,
                tz = (sz > 0 ? iz + .5 - pz : pz - (iz - .5)) * dz, t = 0;
            for (int n = 0; n < 960 && t <= maxT; n++)
            {
                if (ix > -128 && ix < 127 && iy > -128 && iy < 127 && iz > -128 && iz < 127
                    && f.IndexByCell.TryGetValue(((int)ix, (int)iy, (int)iz), out int vi) && !f.IsRemoved(vi))
                    return new Candidate(w, b, vi, t * AstV);
                if (tx < ty && tx < tz) { ix += sx; t = tx; tx += dx; }
                else if (ty < tz) { iy += sy; t = ty; ty += dy; }
                else { iz += sz; t = tz; tz += dz; } // ties: Z before Y before X
            }
            return null;
        }
    }
}
