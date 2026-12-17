using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Original shared.js hackGen/hackEval: display-only. Node retains the seed, time,
    // result, partial extraction, failure burn, XP, and cargo authority.
    public sealed class NativeHackPuzzle
    {
        public int Width, Height, Source;
        public int[] Mask, Rotation, Nodes;
        public double Time;
        uint random;
        double Next()
        {
            unchecked
            {
                random += 0x6d2b79f5u;
                uint t = (random ^ (random >> 15)) * (1u | random);
                t = (t + ((t ^ (t >> 7)) * (61u | t))) ^ t;
                return (t ^ (t >> 14)) / 4294967296d;
            }
        }
        public static int Rotate(int mask, int turns)
        {
            turns &= 3;
            return ((mask << turns) | (mask >> (4 - turns))) & 15;
        }
        public static NativeHackPuzzle Generate(int seed, bool container, int level, int stacks)
        {
            if (seed < 1 || level < 1 || level > 60 || stacks < 1 || stacks > 4096)
                return null;
            var p = new NativeHackPuzzle { Width = container ? 6 : 5, Height = container ? 6 : 5, random = (uint)seed };
            int w = p.Width, h = p.Height, n = w * h;
            p.Time = (container ? 80 : 55) + level * .25;
            p.Source = (h >> 1) * w;
            p.Mask = new int[n];
            p.Rotation = new int[n];
            var inside = new bool[n];
            var front = new List<int[]>();
            Action<int> add = i =>
            {
                inside[i] = true;
                int x = i % w, y = i / w;
                if (y > 0 && !inside[i - w]) front.Add(new[] { i, i - w, 1, 4 });
                if (x + 1 < w && !inside[i + 1]) front.Add(new[] { i, i + 1, 2, 8 });
                if (y + 1 < h && !inside[i + w]) front.Add(new[] { i, i + w, 4, 1 });
                if (x > 0 && !inside[i - 1]) front.Add(new[] { i, i - 1, 8, 2 });
            };
            add(p.Source);
            while (front.Count > 0)
            {
                int k = (int)(p.Next() * front.Count);
                int[] edge = front[k];
                front.RemoveAt(k);
                if (inside[edge[1]]) continue;
                p.Mask[edge[0]] |= edge[2];
                p.Mask[edge[1]] |= edge[3];
                add(edge[1]);
            }
            p.Mask[p.Source] |= 8;
            var leaves = new List<int>();
            for (int i = 0; i < n; i++)
            {
                int bits = p.Mask[i], count = 0;
                for (int b = 1; b <= 8; b <<= 1) if ((bits & b) != 0) count++;
                if (i != p.Source && count == 1) leaves.Add(i);
            }
            for (int i = leaves.Count - 1; i > 0; i--)
            {
                int j = (int)(p.Next() * (i + 1));
                int tmp = leaves[i]; leaves[i] = leaves[j]; leaves[j] = tmp;
            }
            int nodeCount = Math.Max(1, Math.Min(stacks, leaves.Count));
            p.Nodes = leaves.GetRange(0, nodeCount).ToArray();
            var order = new List<int>();
            for (int i = 0; i < n; i++) if (i != p.Source) order.Add(i);
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = (int)(p.Next() * (i + 1));
                int tmp = order[i]; order[i] = order[j]; order[j] = tmp;
            }
            int rotated = (int)Math.Floor(((container ? .82 : .66) * (1 - level * .008)) * n + .5);
            for (int i = 0; i < rotated; i++) p.Rotation[order[i]] = 1 + (int)(p.Next() * 3);
            return p;
        }
        public int[] Powered(int[] clicks, out bool[] seen)
        {
            int n = Width * Height;
            seen = new bool[n];
            var reach = seen; // an out parameter cannot be closed over by the source-order traversal
            if (clicks == null || clicks.Length != n) return Array.Empty<int>();
            int Eff(int i) => Rotate(Mask[i], Rotation[i] + clicks[i]);
            if ((Eff(Source) & 8) == 0) return Array.Empty<int>();
            var stack = new Stack<int>();
            stack.Push(Source); reach[Source] = true;
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % Width, y = i / Width, e = Eff(i);
                void Try(int j, int bit, int opposite)
                {
                    if ((e & bit) == 0 || reach[j] || (Eff(j) & opposite) == 0) return;
                    reach[j] = true; stack.Push(j);
                }
                if (y > 0) Try(i - Width, 1, 4);
                if (x + 1 < Width) Try(i + 1, 2, 8);
                if (y + 1 < Height) Try(i + Width, 4, 1);
                if (x > 0) Try(i - 1, 8, 2);
            }
            var powered = new List<int>();
            for (int i = 0; i < Nodes.Length; i++) if (seen[Nodes[i]]) powered.Add(i);
            return powered.ToArray();
        }
    }

    // Deterministic native IMGUI navigation/layout only; neither puzzle scoring nor loot authority.
    public static class NativeSalvageUsability
    {
        public sealed class Navigation
        {
            NativeHackSession active;
            public int Selected { get; private set; }
            // Reference identity is the accepted Start allocation; id alone can be reused.
            public bool Bind(NativeHackSession session)
            {
                if (!ReferenceEquals(active, session))
                { active = session; Selected = 0; return true; }
                Selected = ClampSelection(Selected, session);
                return false;
            }
            public void Choose(int index) { Selected = ClampSelection(index, active); }
            public void Step(int dx, int dy) { Selected = Move(Selected, active, dx, dy); }
        }
        public readonly struct Box
        {
            public readonly double X, Y, Width, Height;
            public Box(double x, double y, double width, double height)
            { X = x; Y = y; Width = width; Height = height; }
            public double Right => X + Width;
            public double Bottom => Y + Height;
        }
        public readonly struct Layout
        {
            public readonly Box Panel, Header, Grid, Legend, Submit, Abort;
            public readonly double Tile, Gap;
            public readonly bool Stacked;
            public Layout(Box panel, Box header, Box grid, Box legend, Box submit, Box abort,
                double tile, double gap, bool stacked)
            { Panel = panel; Header = header; Grid = grid; Legend = legend;
              Submit = submit; Abort = abort; Tile = tile; Gap = gap; Stacked = stacked; }
            public Box TileAt(int index, int columns) => new Box(Grid.X + index % columns * (Tile + Gap),
                Grid.Y + index / columns * (Tile + Gap), Tile, Tile);
        }
        public static int ClampSelection(int selected, NativeHackSession session)
        {
            int count = session?.Clicks?.Length ?? 0;
            return count == 0 || selected < 0 || selected >= count ? 0 : selected;
        }
        // Per-axis wrap never jumps to a different row on left/right.
        public static int Move(int selected, NativeHackSession session, int dx, int dy)
        {
            int width = session?.Puzzle?.Width ?? 0, height = session?.Puzzle?.Height ?? 0;
            if (width < 1 || height < 1 || session.Clicks == null
                || session.Clicks.Length != width * height) return 0;
            int safe = ClampSelection(selected, session);
            int x = ((safe % width + dx) % width + width) % width;
            int y = ((safe / width + dy) % height + height) % height;
            return y * width + x;
        }
        // Panel and action buttons stay inside the viewport. For narrow windows
        // the legend is stacked and scrollable, not clipped below the buttons.
        public static bool TryLayout(int width, int height, int columns, int rows, out Layout result)
        {
            result = default;
            if (width < 200 || height < 200 || columns < 1 || rows < 1) return false;
            double w = Math.Min(630, width - 16), h = Math.Min(590, height - 16);
            double x = (width - w) / 2.0, y = (height - h) / 2.0;
            double pad = Math.Min(20, Math.Max(7, w * .035)), gap = 2;
            double header = Math.Min(70, Math.Max(40, h * .18));
            double footer = Math.Min(50, Math.Max(34, h * .12));
            bool stacked = w < 560;
            double inner = w - 2 * pad, available = h - header - footer - 12;
            double gridWidth = stacked ? inner : inner * .54;
            double gridHeight = stacked ? available - Math.Min(120, Math.Max(42, available * .25)) - 7 : available;
            double tile = Math.Min(49, Math.Min((gridWidth - (columns - 1) * gap) / columns,
                (gridHeight - (rows - 1) * gap) / rows));
            if (tile < 12) return false;
            double usedWidth = tile * columns + gap * (columns - 1);
            double usedHeight = tile * rows + gap * (rows - 1);
            double gx = stacked ? x + (w - usedWidth) / 2 : x + pad;
            double gy = y + header;
            double listX = stacked ? x + pad : x + pad + usedWidth + 8;
            double listY = stacked ? gy + usedHeight + 7 : gy;
            double listWidth = stacked ? inner : x + w - pad - listX;
            double listBottom = y + h - footer - 6;
            double listHeight = listBottom - listY;
            double actionWidth = (inner - 8) / 2;
            double actionY = y + h - footer + 4;
            if (listWidth < 48 || listHeight < 32 || actionWidth < 50) return false;
            result = new Layout(new Box(x, y, w, h), new Box(x + pad, y + 7, inner, header - 10),
                new Box(gx, gy, usedWidth, usedHeight), new Box(listX, listY, listWidth, listHeight),
                new Box(x + pad, actionY, actionWidth, footer - 10),
                new Box(x + pad + actionWidth + 8, actionY, actionWidth, footer - 10), tile, gap, stacked);
            return true;
        }
    }

    public sealed class NativeWreck
    {
        public int Id, Items;
        public V3 Position;
        public bool Own, Container, Drop;
        public string Rarity, WeaponFamily, Slot, DropName;
    }

    public sealed class NativeHackSession
    {
        public int Id, Generation, Mid, Spawn;
        public long WorldEpoch;
        public NativeHackPuzzle Puzzle;
        public string[] Items;
        public int[] Quantities, Clicks;
        public double EndSeconds, TotalSeconds;
        public bool Sent;
    }

    public sealed class NativeSalvage
    {
        readonly Dictionary<int, NativeWreck> wrecks = new Dictionary<int, NativeWreck>();
        readonly List<JArray> loadingEvents = new List<JArray>();
        public IEnumerable<NativeWreck> Wrecks => wrecks.Values;
        public NativeHackSession Active { get; private set; }
        public int RequestedId { get; private set; } = -1;
        public string Feedback { get; private set; }
        public long FeedbackRevision { get; private set; }
        // Browser hackResult centerMsg(title, detail) + sfx cap/lost + bigNote("Cargo hold full").
        public enum ResultKind { None, Complete, Failed, Interrupted, Dropped }
        public ResultKind LastResult { get; private set; }
        public string ResultTitle { get; private set; }
        public string ResultDetail { get; private set; }
        public bool ResultCargoFull { get; private set; }
        public long ResultRevision { get; private set; }
        public long OpenedRevision { get; private set; }
        // Optional display-name lookup (browser nmItem); set by the view from the catalog.
        public static Func<string, string> NameOf;
        static string Nm(string k) { string n = NameOf?.Invoke(k); return string.IsNullOrEmpty(n) ? k : n; }
        void SetResult(ResultKind kind, string t, string d, bool full)
        { LastResult = kind; ResultTitle = t; ResultDetail = d; ResultCargoFull = full; ResultRevision++; }
        int generation, mid;
        long epoch;
        string pilot;
        static int? Integer(JToken t)
        {
            if (t?.Type != JTokenType.Integer) return null;
            long v;
            try { v = (long)t; } catch (Exception) { return null; }
            return v >= 0 && v <= int.MaxValue ? (int?)v : null;
        }
        static double? Number(JToken t)
        {
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return null;
            double v = (double)t;
            return !double.IsNaN(v) && !double.IsInfinity(v) && Math.Abs(v) <= 1e12 ? (double?)v : null;
        }
        public void Reset() { wrecks.Clear(); loadingEvents.Clear(); Active = null; RequestedId = -1; Feedback = null; FeedbackRevision++; pilot = null; mid = -1; }
        public void Begin(int gen, long world, int match, string pilotId, JArray rows)
        {
            Reset(); generation = gen; epoch = world; mid = match; pilot = pilotId;
            if (rows == null) return;
            foreach (JToken row in rows) Add(row as JArray, 0);
        }
        public bool HasCurrentScope(int gen, long world, int match) => Current(gen, world, match);
        bool Current(int gen, long world, int match) => pilot != null && generation == gen && epoch == world && mid == match;
        bool Add(JArray a, int start)
        {
            if (a == null || a.Count < start + 7) return false;
            int? id = Integer(a[start]), items = Integer(a[start + 4]);
            double? x = Number(a[start + 1]), y = Number(a[start + 2]), z = Number(a[start + 3]);
            int? flagVal = Integer(a[start + 6]);
            if (!id.HasValue || !items.HasValue || !x.HasValue || !y.HasValue || !z.HasValue
                || a[start + 5]?.Type != JTokenType.String || !flagVal.HasValue || flagVal.Value > 2) return false;
            int flag = flagVal.Value;
            bool container = flag == 1;
            bool drop = flag == 2;
            string rarity = drop && a.Count > start + 7 ? (string)a[start + 7] : null;
            string weaponFamily = drop && a.Count > start + 8 ? (string)a[start + 8] : null;
            string slot = drop && a.Count > start + 9 ? (string)a[start + 9] : null;
            string dropName = drop && a.Count > start + 10 ? (string)a[start + 10] : null;
            if (wrecks.TryGetValue(id.Value, out var old))
            {
                // Repeated authoritative wk updates move gravity-driven wrecks.
                old.Position = new V3(x.Value, y.Value, z.Value);
                old.Items = items.Value;
                old.Own = (string)a[start + 5] == pilot && (string)a[start + 5] != "";
                old.Container = container;
                old.Drop = drop;
                if (drop) { old.Rarity = rarity; old.WeaponFamily = weaponFamily; old.Slot = slot; old.DropName = dropName; }
            }
            else wrecks[id.Value] = new NativeWreck { Id = id.Value, Items = items.Value,
                Position = new V3(x.Value, y.Value, z.Value),
                Own = (string)a[start + 5] == pilot && (string)a[start + 5] != "", Container = container, Drop = drop,
                Rarity = rarity, WeaponFamily = weaponFamily, Slot = slot, DropName = dropName };
            return true;
        }
        // Events can arrive between match.wrecks and nw.end. Preserve their ordered
        // MID-scoped payloads but reveal/act on none until the voxel witness publishes.
        public bool QueueLoadingEvent(JArray e, int gen, long world, int match)
        {
            if (!Current(gen, world, match) || e == null || e.Count < 2
                || ((string)e[0] != "wk" && (string)e[0] != "wr")) return false;
            if (loadingEvents.Count >= 1024) { Reset(); return false; } // Fail closed, never show a stale partial set.
            loadingEvents.Add((JArray)e.DeepClone());
            return true;
        }
        public void PublishLoadingEvents(int gen, long world, int match)
        {
            if (!Current(gen, world, match)) return;
            foreach (JArray e in loadingEvents) Event(e, gen, world, match);
            loadingEvents.Clear();
        }
        public bool Event(JArray e, int gen, long world, int match)
        {
            if (!Current(gen, world, match) || e == null || e.Count < 2) return false;
            if ((string)e[0] == "wk") return Add(e, 1);
            if ((string)e[0] != "wr" || e.Count != 2 || !Integer(e[1]).HasValue) return false;
            return wrecks.Remove((int)e[1]);
        }
        public NativeWreck Target(V3 position, int gen, long world, int match)
        {
            if (!Current(gen, world, match)) return null;
            NativeWreck best = null; double distance = double.PositiveInfinity;
            foreach (var w in wrecks.Values)
            {
                double d = (w.Position - position).Length;
                if (d < distance) { distance = d; best = w; }
            }
            return distance <= 45 + 60 ? best : null; // original hackTarget includes own wrecks.
        }
        public void Hint(string text) { Feedback = text; FeedbackRevision++; }
        public void RequestedHack(int id) { RequestedId = id; Feedback = null; }
        public bool Start(JObject m, int gen, long world, int match, int spawn, int requestedId, double now)
        {
            if (!Current(gen, world, match) || Active != null || m == null
                || Integer(m["mid"]) != match || Integer(m["sp"]) != spawn
                || Integer(m["id"]) != requestedId || !wrecks.TryGetValue(requestedId, out var target)
                || target.Own || !Integer(m["seed"]).HasValue || (int)m["seed"] < 1
                || m["cont"]?.Type != JTokenType.Boolean || (bool)m["cont"] != target.Container
                || !Integer(m["lvl"]).HasValue || !(m["stacks"] is JArray stacks)
                || stacks.Count < 1 || stacks.Count > 4096) return false;
            var items = new List<string>(); var amounts = new List<int>();
            foreach (JToken token in stacks)
            {
                if (!(token is JArray row) || row.Count != 2 || row[0]?.Type != JTokenType.String
                    || string.IsNullOrEmpty((string)row[0]) || !Integer(row[1]).HasValue || (int)row[1] < 1)
                    return false;
                items.Add((string)row[0]); amounts.Add((int)row[1]);
            }
            var puzzle = NativeHackPuzzle.Generate((int)m["seed"], target.Container, (int)m["lvl"], stacks.Count);
            if (puzzle == null || Number(m["time"]) != puzzle.Time) return false;
            Active = new NativeHackSession { Id = requestedId, Generation = gen, WorldEpoch = world,
                Mid = match, Spawn = spawn, Puzzle = puzzle, Items = items.ToArray(),
                Quantities = amounts.ToArray(), Clicks = new int[puzzle.Width * puzzle.Height],
                TotalSeconds = puzzle.Time, EndSeconds = now + puzzle.Time };
            Feedback = null; FeedbackRevision++; RequestedId = -1; OpenedRevision++;
            return true;
        }
        public void Abort() { Active = null; RequestedId = -1; }
        public bool Result(JObject m, int gen, long world, int match, int spawn)
        {
            if (Active == null || !Current(gen, world, match) || Active.Spawn != spawn
                || m == null || Integer(m["mid"]) != match || Integer(m["sp"]) != spawn) return false;
            string stop = (string)m["stop"];
            if (stop != null)
            {
                if (stop != "abort" && stop != "hit" && stop != "moved" && stop != "gone" && stop != "dead") return false;
                if (stop == "hit") SetResult(ResultKind.Interrupted, "Hack interrupted", "You took a hit. Nothing was lost.", false);
                else if (stop == "moved") SetResult(ResultKind.Dropped, "Hack dropped", "You drifted out of range.", false);
                else if (stop == "gone") SetResult(ResultKind.Dropped, "Hack dropped", "The loot is gone.", false);
                Feedback = stop == "hit" ? "Hack interrupted · hit · nothing lost"
                    : stop == "moved" ? "Hack dropped · out of range" : stop == "gone" ? "Hack dropped · loot gone" : null;
            }
            else
            {
                if (m["ok"]?.Type != JTokenType.Boolean || !Number(m["xp"]).HasValue || Number(m["xp"]) < 0
                    || !Integer(m["lvl"]).HasValue) return false;
                bool ok = (bool)m["ok"];
                JObject receipt = m[ok ? "got" : "lost"] as JObject;
                if (receipt == null) return false;
                if (ok && (!Integer(m["nodes"]).HasValue || !Integer(m["of"]).HasValue
                    || m["full"]?.Type != JTokenType.Boolean || !Number(m["sxp"]).HasValue)) return false;
                if (!ok && m["late"]?.Type != JTokenType.Boolean) return false;
                var parts = new List<string>();
                foreach (var entry in receipt)
                {
                    if (!Integer(entry.Value).HasValue || entry.Key.Length > 128) return false;
                    if ((int)entry.Value > 0) parts.Add(entry.Value + " " + Nm(entry.Key));
                }
                // Original _partB.js hackResult strings, sourced exclusively from accepted hkr.
                string items = parts.Count > 0 ? string.Join(", ", parts) : ok ? "nothing" : "Nothing";
                Feedback = ok
                    ? "Hack complete · Extracted " + items + ((bool)m["full"] ? " · cargo hold full" : "")
                        + " · +" + m["xp"] + " Hacking XP"
                        + ((int)m["lvl"] > 0 ? " · Hacking level " + m["lvl"] + "!" : "")
                    : "Hack failed · " + ((bool)m["late"] ? "Out of time. " : "") + items
                        + " burned up · +" + m["xp"] + " Hacking XP";
                if (ok) SetResult(ResultKind.Complete, "Hack complete", "Extracted " + items
                    + ((bool)m["full"] ? " \u00b7 cargo hold full" : "") + " \u00b7 +" + m["xp"] + " Hacking XP"
                    + ((int)m["lvl"] > 0 ? " \u00b7 Hacking level " + m["lvl"] + "!" : ""), (bool)m["full"]);
                else SetResult(ResultKind.Failed, "Hack failed", ((bool)m["late"] ? "Out of time. " : "")
                    + items + " burned up \u00b7 +" + m["xp"] + " Hacking XP", false);
                // No local cargo/XP mutation. Node cg and prof alone update Station.Profile.
            }
            FeedbackRevision++;
            Active = null;
            return true;
        }
    }
}
