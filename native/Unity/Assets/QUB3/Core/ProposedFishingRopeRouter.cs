using System;
using System.Collections.Generic;

namespace Qub3.Native.ProposedFishingRope
{
    // PROPOSED, NOT INSTALLED. Client presentation state, never authoritative rope/catch state.
    // Route is a seed/input as well as the last successful (or over-budget) result.
    public sealed class ProposedFishingRopeState
    {
        public List<V3> Route;
        public double Length;
        public bool Blocked;
        public bool Stale;
        // Preserved on early search/max-count failure; cleared on completed routing, as in source.
        // No clock writes this value: the browser never enables the server rope CPU cap.
        public double SourceWait;
    }

    // Untimed browser fishRope/fishRopeDetour, not fishTow, physics authority or a NavMesh route.
    // Scene must be a coherent known-scene snapshot. Caller owns lifecycle/readiness/identity.
    public static class ProposedFishingRopeRouter
    {
        const double Radius = 0.4;
        const double Margin = Radius + 0.02;
        const double Step = 1.5;
        const int MaxPoints = 96;

        public static List<V3> Update(ProposedFishingRopeState state, V3 start, V3 end,
            IFishingRopeScene scene, double budget = 300, bool moving = false)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (scene == null) throw new ArgumentNullException(nameof(scene));
            var points = state.Route != null && state.Route.Count > 1
                ? new List<V3>(state.Route) : new List<V3> { start, end };
            bool shipSweep = moving && scene.HasMovingShip;
            if (shipSweep || DistanceSquared(points[0], start) > 1e-8 ||
                DistanceSquared(points[points.Count - 1], end) > 1e-8)
            {
                var swept = new List<V3> { start };
                for (int i = 1; i < points.Count; i++)
                {
                    V3 a = points[i - 1], b = points[i];
                    V3 na = i == 1 ? start : a, nb = i == points.Count - 1 ? end : b;
                    int count = Math.Max(1, (int)Math.Ceiling(Distance(a, b) / 2));
                    for (int j = 1; j <= count; j++)
                    {
                        V3 p = Lerp(a, b, (double)j / count), want = Lerp(na, nb, (double)j / count);
                        V3 q = scene.Move(p, want, shipSweep, Margin);
                        if (j == count || DistanceSquared(q, want) > 1e-6) swept.Add(q);
                    }
                }
                points = swept;
            }
            points[0] = start;
            points[points.Count - 1] = end;
            for (int i = 1; i < points.Count - 1; i++)
            {
                V3 mid = (points[i - 1] + points[i + 1]) * 0.5;
                V3 p = scene.Move(points[i], mid, false, Margin);
                if (Clear(scene, points[i - 1], p) && Clear(scene, p, points[i + 1])) points[i] = p;
                if (Distance(p, mid) < 0.01 && Clear(scene, points[i - 1], points[i + 1]))
                {
                    points.RemoveAt(i);
                    i--;
                }
            }
            for (int i = 1; i < points.Count; i++)
            {
                if (!Clear(scene, points[i - 1], points[i]))
                {
                    // Client cap is Infinity: no clock/cap/defer/starve branch or server fallback.
                    var route = Detour(points[i - 1], points[i], scene, budget);
                    if (route == null) { state.Blocked = true; return null; }
                    points.RemoveRange(i - 1, 2);
                    points.InsertRange(i - 1, route);
                    i += route.Count - 2;
                    if (points.Count > MaxPoints) { state.Blocked = true; return null; }
                }
            }
            if (points.Count > MaxPoints) { state.Blocked = true; return null; }
            state.SourceWait = 0;
            state.Stale = false;
            state.Route = points;
            state.Length = Length(points);
            state.Blocked = state.Length > budget;
            return state.Blocked ? null : points;
        }

        static bool Clear(IFishingRopeScene scene, V3 a, V3 b, double radius = Radius) =>
            !scene.LineBlocked(a, b, radius);
        static double DistanceSquared(V3 a, V3 b) { var d = a - b; return d.Dot(d); }
        static double Distance(V3 a, V3 b) => Math.Sqrt(DistanceSquared(a, b));
        static V3 Lerp(V3 a, V3 b, double t) => new V3(
            a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        public static double Length(IReadOnlyList<V3> points)
        {
            double n = 0;
            for (int i = 1; i < points.Count; i++) n += Distance(points[i - 1], points[i]);
            return n;
        }
        // Same source precondition: a nonempty polyline. Negative d extrapolates on first span.
        public static V3 Point(IReadOnlyList<V3> points, double d)
        {
            for (int i = 1; i < points.Count; i++)
            {
                double n = Distance(points[i - 1], points[i]);
                if (d <= n) return Lerp(points[i - 1], points[i], n != 0 ? d / n : 0);
                d -= n;
            }
            return points[points.Count - 1];
        }

        sealed class Node
        {
            public int X, Y, Z, Order;
            public V3 P;
            public double G, F;
            public Node Prev;
            public bool Closed;
        }
        static bool Less(Node a, Node b) => a.F < b.F || (a.F == b.F && a.Order < b.Order);
        static void Push(List<Node> heap, Node n)
        {
            heap.Add(n);
            int i = heap.Count - 1;
            while (i != 0)
            {
                int p = (i - 1) >> 1;
                if (!Less(n, heap[p])) break;
                heap[i] = heap[p]; i = p;
            }
            heap[i] = n;
        }
        static Node Pop(List<Node> heap)
        {
            Node n = heap[0], last = heap[heap.Count - 1];
            heap.RemoveAt(heap.Count - 1);
            if (heap.Count != 0)
            {
                int i = 0;
                while (i * 2 + 1 < heap.Count)
                {
                    int j = i * 2 + 1;
                    if (j + 1 < heap.Count && Less(heap[j + 1], heap[j])) j++;
                    if (!Less(heap[j], last)) break;
                    heap[i] = heap[j]; i = j;
                }
                heap[i] = last;
            }
            return n;
        }
        static readonly int[,] Neighbors = { {1,0,0}, {-1,0,0}, {0,1,0}, {0,-1,0}, {0,0,1}, {0,0,-1} };
        static List<V3> Detour(V3 a, V3 b, IFishingRopeScene fullScene, double budget)
        {
            // Exactly one ellipsoid-cull callback per detour, before any detour line test.
            IFishingRopeScene scene = fullScene.CullForDetour(a, b, budget);
            var heap = new List<Node>();
            var seen = new Dictionary<(int, int, int), Node>();
            int serial = 0;
            var first = new Node { P = a, G = 0, F = Distance(a, b), Order = serial++ };
            Push(heap, first); seen[(0, 0, 0)] = first;
            for (int visits = 0; heap.Count != 0 && visits < 12000; visits++)
            {
                Node n = Pop(heap);
                // Do not merge/skip superseded entries via seen: source closes individual heap nodes.
                // Even already-closed entries consume a visit; f ties use insertion order, not g.
                if (n.Closed) continue;
                n.Closed = true;
                if ((visits % 6 == 0 || Distance(n.P, b) < Step * 2) &&
                    n.G + Distance(n.P, b) <= budget && Clear(scene, n.P, b, Margin))
                {
                    var raw = new List<V3> { b };
                    for (Node p = n; p != null; p = p.Prev) raw.Add(p.P);
                    raw.Reverse();
                    var result = new List<V3> { raw[0] };
                    for (int i = 0; i < raw.Count - 1;)
                    {
                        int j = raw.Count - 1;
                        while (j > i + 1 && !Clear(scene, raw[i], raw[j], Margin)) j--;
                        result.Add(raw[j]); i = j;
                    }
                    return result;
                }
                for (int k = 0; k < 6; k++)
                {
                    int x = n.X + Neighbors[k, 0], y = n.Y + Neighbors[k, 1], z = n.Z + Neighbors[k, 2];
                    var key = (x, y, z);
                    double g = n.G + Step;
                    if (seen.TryGetValue(key, out Node old) && old.G <= g) continue;
                    var p = new V3(a.X + x * Step, a.Y + y * Step, a.Z + z * Step);
                    double h = Distance(p, b);
                    if (g + h > budget || !Clear(scene, n.P, p, Margin)) continue;
                    var next = new Node { X = x, Y = y, Z = z, P = p, G = g,
                        F = g + h * 1.45, Order = serial++, Prev = n };
                    seen[key] = next;
                    Push(heap, next);
                }
            }
            return null;
        }
    }
}
