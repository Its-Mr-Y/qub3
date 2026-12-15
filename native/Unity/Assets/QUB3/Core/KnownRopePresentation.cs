// PROPOSED, NOT INSTALLED. Numerical right-handed presentation only.
// Source contract and the mandatory collision/routing boundary are in REPORT.md.
using System;
using System.Collections.Generic;

namespace Qub3.Native.ProposedFishing
{
    public sealed class RopeFrame
    {
        public bool Alive = true, Hidden, IsLocal;
        public V3 Position, LocalVPosition, Camera;
        public Q4 Rotation = Q4.Identity, LocalVRotation = Q4.Identity;
        public string Hull, Skin, Winch, LocalPhase;
        public double Dt;
    }

    public sealed class RopeState
    {
        public bool Removed, Started, GroupVisible = true, LinksVisible = true, LineVisible = true;
        public V3 SmoothedTarget, Target, MountPosition, BobPosition;
        public Q4 MountRotation = Q4.Identity, BobRotation = Q4.Identity;
        public double Age, DrumX;
        public V3[] Path, Route;
        // The original InstancedMesh starts with 768 identity matrices, not count zero.
        public int LinkCount = 768, DrawCount;
        public readonly float[] LinePositions = new float[96 * 3];
        public readonly float[] Lengths = new float[96];
        public readonly float[] LinkMatrices = new float[768 * 16]; // Three column-major Float32 instanceMatrix
        // Flexible multi-node Verlet chain simulation (client presentation)
        public const int SimNodeCount = 24;
        internal readonly V3[] SimPos = new V3[SimNodeCount];
        internal readonly V3[] SimPrev = new V3[SimNodeCount];
        internal bool SimInitialized;
        internal double SimTime;
        internal RopeState()
        {
            for (int i = 0; i < 768; i++)
                for (int j = 0; j < 4; j++) LinkMatrices[i * 16 + j * 5] = 1;
        }
    }

    public sealed class RopePlan
    {
        public V3 ShipPosition, Anchor, Down, PreviousBob, DesiredBob;
        public Q4 Rotation;
        public V3[] Base;
        public double Cast, Ease, Distance, Dt;
        public bool Hidden, Near, Reel, Retrieve, Bite;
        internal bool HasPath;
    }

    public sealed class ChainMesh
    {
        public float[] Positions, Normals, UV;
        public int[] Indices;
    }

    public static class KnownRopePresentation
    {
        public const int RopeMax = 96, LinkMax = 768;
        public const double CastTime = 1.3;
        public const int LineColor = 0x819da8, ChainColor = 0xb5c6cf, WinchColor = 0x344551;
        public const double LineOpacity = .7, ChainMetalness = .65, ChainRoughness = .38;
        // No tension input exists in the original fishLines layout. Materials are fixed.
        public static readonly V3 HousingSize = new V3(1.4, .55, 1.1);
        public static readonly V3 DrumLocalPosition = new V3(0, -.35, 0);
        public const double DrumRadius = .36, DrumHeight = 1, DrumZ = Math.PI / 2;
        public const int DrumRadialSegments = 10;
        // Static bob art recipe from fishLine; this leaf emits poses/recipe, not a TubeGeometry renderer.
        public static readonly V3[] HookCurve = new[] { new V3(0, .6, 0), new V3(0, -.35, 0),
            new V3(.1, -1, 0), new V3(.65, -1.2, 0), new V3(1, -.8, 0), new V3(.85, -.25, 0) };
        public const int HookTubularSegments = 14, HookRadialSegments = 5, TipRadialSegments = 5;
        public const double HookRadius = .13, TipRadius = .18, TipHeight = .48, TipZ = .3;
        public static readonly V3 TipPosition = new V3(.83, -.13, 0);
        public static readonly V3 LightSize = new V3(.3, .25, .3), LightPosition = new V3(0, .45, 0);
        public const int HookLightColor = 0xffc56a;

        public static RopeState Create(V3 target, IReadOnlyList<V3> path = null, bool settled = false)
        {
            Check(target);
            return new RopeState { SmoothedTarget = target, Target = target, BobPosition = target,
                Age = settled ? CastTime : 0, Path = CopyPath(path) };
        }

        // Mirrors fishLine's existing-line branch: no age reset; absent/short path does NOT clear old path.
        public static void UpdateTarget(RopeState state, V3 target, IReadOnlyList<V3> path = null)
        {
            Check(target);
            var copy = CopyPath(path);
            state.Target = target;
            if (copy != null) state.Path = copy;
        }

        // Caller supplies accepted presentation poses. This is not a Game/RemoteShip/clock/ingress API.
        // Null means original dead-line removal; do not call AcceptMovedBob/ApplyKnownRoute afterwards.
        public static RopePlan Prepare(RopeState f, RopeFrame frame)
        {
            if (f.Removed) throw new InvalidOperationException("Removed presentation");
            if (!frame.Alive) { f.Removed = true; return null; } // before easing or hidden checks
            if (!Finite(frame.Dt) || frame.Dt < 0) throw new ArgumentOutOfRangeException(nameof(frame.Dt));
            V3 pos = frame.IsLocal ? frame.LocalVPosition : frame.Position;
            Q4 q = frame.IsLocal ? frame.LocalVRotation : frame.Rotation;
            Check(pos); Check(frame.Camera);
            f.SmoothedTarget = Lerp(f.SmoothedTarget, f.Target, 1 - Math.Exp(-frame.Dt * 14));
            V3 anchor = FishingMountCatalog.Anchor(frame.Hull, frame.Skin, frame.Winch, pos, q);
            f.MountPosition = anchor;
            f.MountRotation = q;
            f.Age += frame.Dt;
            double cast = Math.Max(0, Math.Min(1, f.Age / CastTime));
            var basis = f.Path == null ? new[] { anchor, f.SmoothedTarget } : (V3[])f.Path.Clone();
            basis[0] = anchor; basis[basis.Length - 1] = f.SmoothedTarget;
            double distance = RopeLength(basis) * (cast * cast * (3 - 2 * cast));
            var plan = new RopePlan { ShipPosition = pos, Anchor = anchor, Down = q.Rotate(new V3(0, -1, 0)),
                Rotation = q, PreviousBob = f.Started ? f.BobPosition : anchor,
                DesiredBob = RopePoint(basis, distance), Base = basis, Cast = cast,
                Ease = cast * cast * (3 - 2 * cast), Distance = distance, Dt = frame.Dt,
                Hidden = frame.Hidden, Near = (frame.Camera - pos).Length < 500,
                Reel = frame.IsLocal && frame.LocalPhase == "reel",
                Retrieve = frame.IsLocal && frame.LocalPhase == "retrieve",
                Bite = frame.IsLocal && frame.LocalPhase == "bite", HasPath = f.Path != null };
            f.Started = true;
            return plan;
        }

        // REQUIRED external boundary: actual S.fishMove(previous, desired, ...), not a leaf shortcut.
        // Return value is ONLY the original prefix seed; it is NOT collision-tested or a wrapped route.
        // Caller must run actual routing (and any creature presentation) outside this leaf.
        public static V3[] AcceptMovedBob(RopeState f, RopePlan plan, V3 collisionResolvedBob)
        {
            Check(collisionResolvedBob);
            f.BobPosition = collisionResolvedBob;
            f.BobRotation = plan.Rotation;
            if (!plan.HasPath) return null;
            var prefix = new List<V3> { plan.Base[0] };
            double left = plan.Distance;
            for (int i = 1; i < plan.Base.Length; i++)
            {
                double d = (plan.Base[i - 1] - plan.Base[i]).Length;
                if (left >= d) { prefix.Add(plan.Base[i]); left -= d; }
                else { prefix.Add(Lerp(plan.Base[i - 1], plan.Base[i], d != 0 ? left / d : 0)); break; }
            }
            if (prefix.Count < 2) prefix.Add(f.BobPosition);
            return prefix.ToArray();
        }

        // Exact post-S.fishRope layout over a KNOWN route. Null is blocked/no route; retained buffers
        // and drum are untouched. Hidden non-null routes STILL update geometry and drum.
        public static void ApplyKnownRoute(RopeState f, RopePlan plan, IReadOnlyList<V3> route)
        {
            if (route != null && (route.Count < 2 || route.Count > RopeMax))
                throw new ArgumentOutOfRangeException(nameof(route), "Known route requires 2..96 points");
            if (route != null) for (int i = 0; i < route.Count; i++) Check(route[i]);
            f.GroupVisible = route != null && !plan.Hidden;
            if (route == null) return;
            f.DrumX += plan.Dt * (plan.Cast < 1 ? 8 : plan.Reel || plan.Retrieve ? 6 : .1);
            f.Route = new V3[route.Count];
            for (int i = 0; i < route.Count; i++) f.Route[i] = route[i];

            // Build flexible Verlet chain over the authoritative route so the line swings,
            // sags with natural catenary slack when idle, whips during cast, shudders on bite,
            // and pulls taut under tension when reeling — instead of acting like a rigid stick.
            double baseArc = RopeLength(route);
            V3 startPt = route[0];
            V3 endPt = route[route.Count - 1];
            const int N = RopeState.SimNodeCount;
            double dt = Math.Max(0.004, Math.Min(0.05, plan.Dt));
            f.SimTime += dt;

            bool resetSim = !f.SimInitialized
                || (f.SimPos[0] - startPt).Length > 45.0
                || (f.SimPos[N - 1] - endPt).Length > 45.0;
            if (resetSim)
            {
                for (int k = 0; k < N; k++)
                {
                    double u = (double)k / (N - 1);
                    V3 p = RopePoint(route, u * baseArc);
                    f.SimPos[k] = p;
                    f.SimPrev[k] = p;
                }
                f.SimInitialized = true;
            }
            else
            {
                bool taut = plan.Reel || plan.Retrieve;
                double damping = taut ? 0.88 : 0.945;
                // Gentle downward droop + subtle transverse drift in space currents
                double droopAccel = taut ? 2.2 : (plan.Cast < 1.0 ? 5.5 : 9.5);
                V3 downDir = new V3(0, -1, 0);
                // Blend slightly with ship-down near the winch so banking visibly swings the chain
                V3 sagDir = NormalizeThree(downDir * 0.78 + plan.Down * 0.22);
                bool wrapped = route.Count > 2;
                double wrapPull = wrapped ? 0.28 : 0.0;
                double dtSq = dt * dt;

                for (int k = 1; k < N - 1; k++)
                {
                    double u = (double)k / (N - 1);
                    double sinArc = Math.Sin(u * Math.PI);
                    V3 cur = f.SimPos[k];
                    V3 vel = (cur - f.SimPrev[k]) * damping;
                    f.SimPrev[k] = cur;

                    // Subtle living chain sway; sharp tug vibration on bite
                    double wavePhase = f.SimTime * (plan.Bite ? 18.0 : 2.2) + u * 5.2;
                    double swayAmp = plan.Bite ? 14.0 : (taut ? 0.6 : 1.8);
                    V3 sway = new V3(Math.Sin(wavePhase) * swayAmp, 0, Math.Cos(wavePhase * 0.83) * swayAmp);

                    V3 next = cur + vel + (sagDir * droopAccel + sway) * (sinArc * dtSq);
                    if (wrapped)
                    {
                        V3 guide = RopePoint(route, u * baseArc);
                        next = Lerp(next, guide, wrapPull);
                    }
                    f.SimPos[k] = next;
                }

                f.SimPos[0] = startPt;
                f.SimPos[N - 1] = endPt;

                // Distance-constraint relaxation: loose hanging catenary slack when idle, taut when reeling
                double slackFactor = taut ? 1.006 : (plan.Cast < 1.0 ? 1.035 : 1.085);
                double segLen = Math.Max(0.15, (baseArc * slackFactor) / (N - 1));
                int iters = taut ? 8 : 6;
                for (int it = 0; it < iters; it++)
                {
                    f.SimPos[0] = startPt;
                    f.SimPos[N - 1] = endPt;
                    for (int k = 0; k < N - 1; k++)
                    {
                        V3 a = f.SimPos[k];
                        V3 b = f.SimPos[k + 1];
                        V3 diff = b - a;
                        double dist = diff.Length;
                        if (dist < 1e-6) continue;
                        double err = (dist - segLen) / dist;
                        if (k == 0)
                            f.SimPos[k + 1] = b - diff * err;
                        else if (k + 1 == N - 1)
                            f.SimPos[k] = a + diff * err;
                        else
                        {
                            V3 corr = diff * (err * 0.5);
                            f.SimPos[k] = a + corr;
                            f.SimPos[k + 1] = b - corr;
                        }
                    }
                }
                f.SimPos[0] = startPt;
                f.SimPos[N - 1] = endPt;
            }

            double arc = 0;
            for (int i = 0; i < N; i++)
            {
                if (i != 0) arc += (f.SimPos[i - 1] - f.SimPos[i]).Length;
                f.Lengths[i] = (float)arc;
                f.LinePositions[i * 3] = (float)f.SimPos[i].X;
                f.LinePositions[i * 3 + 1] = (float)f.SimPos[i].Y;
                f.LinePositions[i * 3 + 2] = (float)f.SimPos[i].Z;
            }
            f.DrawCount = N;
            f.GroupVisible = !plan.Hidden;
            f.LinksVisible = plan.Near; f.LineVisible = !plan.Near;
            if (!plan.Near) return; // Retain count/matrices exactly as original does.
            int n = Math.Min(768, Math.Max(4, (int)Math.Ceiling(arc / 0.47)));
            f.LinkCount = n;
            int j = 1;
            for (int i = 0; i < n; i++)
            {
                double d = ((i + 0.5) / n) * arc;
                while (j < N - 1 && f.Lengths[j] < d) j++;
                V3 p = BufferPoint(f.LinePositions, j - 1), next = BufferPoint(f.LinePositions, j);
                V3 tangent = NormalizeThree(next - p); // Not V3.Unit's epsilon cutoff.
                p = Lerp(p, next, (d - f.Lengths[j - 1]) / Math.Max(.001, (double)f.Lengths[j] - f.Lengths[j - 1]));
                Q4 rotation = FromY(tangent);
                double twist = i % 2 != 0 ? Math.PI / 2 : 0;
                rotation = rotation * new Q4(0, Math.Sin(twist / 2), 0, Math.Cos(twist / 2));
                Compose(f.LinkMatrices, i * 16, p, rotation);
            }
        }

        public static double RopeLength(IReadOnlyList<V3> points)
        {
            double n = 0;
            for (int i = 1; i < points.Count; i++) n += (points[i - 1] - points[i]).Length;
            return n;
        }
        public static V3 RopePoint(IReadOnlyList<V3> points, double d)
        {
            for (int i = 1; i < points.Count; i++)
            {
                double n = (points[i - 1] - points[i]).Length;
                if (d <= n) return Lerp(points[i - 1], points[i], n != 0 ? d / n : 0);
                d -= n;
            }
            return points[points.Count - 1];
        }
        static V3[] CopyPath(IReadOnlyList<V3> path)
        {
            if (path == null || path.Count < 2) return null;
            if (path.Count > RopeMax) throw new ArgumentOutOfRangeException(nameof(path));
            var a = new V3[path.Count];
            for (int i = 0; i < a.Length; i++) { Check(path[i]); a[i] = path[i]; }
            return a;
        }
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static void Check(V3 p)
        {
            if (!Finite(p.X) || !Finite(p.Y) || !Finite(p.Z)) throw new ArgumentOutOfRangeException(nameof(p));
        }
        static V3 BufferPoint(float[] a, int i) => new V3(a[i * 3], a[i * 3 + 1], a[i * 3 + 2]);
        static V3 Lerp(V3 a, V3 b, double t) => a + (b - a) * t;
        static V3 NormalizeThree(V3 v) { double n = v.Length; return v / (n != 0 ? n : 1); }
        static Q4 FromY(V3 t)
        {
            double r = t.Y + 1;
            // Three r187 setFromUnitVectors((0,1,0),t), including antiparallel/zero tangent.
            return r < 1e-8 ? new Q4(0, 0, 1, 0) : new Q4(t.Z, 0, -t.X, r).Normalized;
        }
        static void Compose(float[] a, int k, V3 p, Q4 q)
        {
            double x2 = q.X + q.X, y2 = q.Y + q.Y, z2 = q.Z + q.Z;
            double xx = q.X * x2, xy = q.X * y2, xz = q.X * z2;
            double yy = q.Y * y2, yz = q.Y * z2, zz = q.Z * z2;
            double wx = q.W * x2, wy = q.W * y2, wz = q.W * z2;
            a[k] = (float)(1 - (yy + zz)); a[k + 1] = (float)(xy + wz); a[k + 2] = (float)(xz - wy); a[k + 3] = 0;
            a[k + 4] = (float)((xy - wz) * 1.4); a[k + 5] = (float)((1 - (xx + zz)) * 1.4);
            a[k + 6] = (float)((yz + wx) * 1.4); a[k + 7] = 0;
            a[k + 8] = (float)(xz + wy); a[k + 9] = (float)(yz - wx); a[k + 10] = (float)(1 - (xx + yy)); a[k + 11] = 0;
            a[k + 12] = (float)p.X; a[k + 13] = (float)p.Y; a[k + 14] = (float)p.Z; a[k + 15] = 1;
        }

        // Original CHAIN_GEO = Three r187 TorusGeometry(.2,.055,4,8), without coordinate reflection.
        public static ChainMesh BuildChainMesh()
        {
            var mesh = new ChainMesh { Positions = new float[45 * 3], Normals = new float[45 * 3],
                UV = new float[45 * 2], Indices = new int[4 * 8 * 6] };
            int k = 0;
            for (int j = 0; j <= 4; j++)
            {
                double v = ((double)j / 4) * (Math.PI * 2);
                for (int i = 0; i <= 8; i++, k++)
                {
                    double u = (double)i / 8 * (Math.PI * 2);
                    V3 vertex = new V3((.2 + .055 * Math.Cos(v)) * Math.Cos(u),
                        (.2 + .055 * Math.Cos(v)) * Math.Sin(u), .055 * Math.Sin(v));
                    V3 normal = NormalizeThree(vertex - new V3(.2 * Math.Cos(u), .2 * Math.Sin(u), 0));
                    mesh.Positions[k * 3] = (float)vertex.X; mesh.Positions[k * 3 + 1] = (float)vertex.Y; mesh.Positions[k * 3 + 2] = (float)vertex.Z;
                    mesh.Normals[k * 3] = (float)normal.X; mesh.Normals[k * 3 + 1] = (float)normal.Y; mesh.Normals[k * 3 + 2] = (float)normal.Z;
                    mesh.UV[k * 2] = (float)i / 8; mesh.UV[k * 2 + 1] = (float)j / 4;
                }
            }
            k = 0;
            for (int j = 1; j <= 4; j++) for (int i = 1; i <= 8; i++)
            {
                int a = 9 * j + i - 1, b = 9 * (j - 1) + i - 1, c = 9 * (j - 1) + i, d = 9 * j + i;
                mesh.Indices[k++] = a; mesh.Indices[k++] = b; mesh.Indices[k++] = d;
                mesh.Indices[k++] = b; mesh.Indices[k++] = c; mesh.Indices[k++] = d;
            }
            return mesh;
        }
    }
}
