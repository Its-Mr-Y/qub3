using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Accepted snapshot ob is already team-filtered by Node objSnap. Never query hidden mines,
    // simulate object physics, infer a death or create a utility object from a command/event.
    public sealed class UtilityObjectPresentation
    {
        public const int Capacity = 512, BirthCapacity = 32;
        public const double WallWidth = 40, WallHeight = 25; // shared.js WL_W/WL_H
        public const int AllyColor = 0x3ee8d2, EnemyColor = 0xff5a4c,
            EnemyMineColor = 0xff3b2e, TetherColor = 0xffd23d;
        public enum Kind { Wall, Mine, Beacon, Tether }
        public readonly struct Scope
        {
            public readonly int Generation, Mid;
            public readonly long Epoch;
            public Scope(int generation, long epoch, int mid)
            { Generation = generation; Epoch = epoch; Mid = mid; }
            public bool Current(Scope expected) => Generation == expected.Generation
                && Epoch == expected.Epoch && Mid == expected.Mid;
        }
        public readonly struct Row
        {
            public readonly Kind Type;
            public readonly string Key; // onObj: prefix+id; tether source has no separate id
            public readonly int Id, Team, To, Color;
            public readonly V3 Position, Normal, Up;
            public readonly double Health;
            public readonly bool Armed;
            internal Row(Kind type, string key, int id, int team, int to, int color,
                V3 position, V3 normal, V3 up, double health, bool armed)
            {
                Type=type; Key=key; Id=id; Team=team; To=to; Color=color;
                Position=position; Normal=normal; Up=up; Health=health; Armed=armed;
            }
            public double WallFillOpacity => .08 + .2 * Health;
            public double WallWireOpacity => .55;
            public double MineOpacity(double sourceTime) => Armed ? .55 + .45 * Math.Sin(sourceTime * 8) : .3;
            public double BeaconOpacity => .45 + .45 * Health;
        }
        public readonly struct Birth
        {
            public readonly Kind Type;
            public readonly V3 Position;
            public Birth(Kind type, V3 position) { Type=type; Position=position; }
            public int Color => Type == Kind.Wall ? 0x7fd8ff : 0x6dffa0;
            public const double Size=8, Life=.3;
        }
        public readonly struct Endpoint
        {
            public readonly int Id, Spawn;
            public readonly Scope Scope;
            public readonly object Actor;
            public readonly bool Alive;
            public readonly V3 Position; // host supplies accepted current visual position (own: vpos)
            public Endpoint(int id, int spawn, Scope scope, object actor, bool alive, V3 position)
            {
                Id=id; Spawn=spawn; Scope=scope; Actor=actor; Alive=alive; Position=position;
            }
        }
        Dictionary<string,Row> objects = new Dictionary<string,Row>(StringComparer.Ordinal);
        readonly Queue<Birth> births = new Queue<Birth>(BirthCapacity);
        Scope scope;
        bool bound;
        public int Count => objects.Count;
        public int PendingBirths => births.Count;
        public IEnumerable<Row> Objects => objects.Values;
        public bool TryGet(string key, out Row row) => objects.TryGetValue(key, out row);
        public void Bind(Scope current)
        {
            if (bound && scope.Current(current)) return;
            Clear(); scope=current; bound=true;
        }
        public void Clear() { objects.Clear(); births.Clear(); bound=false; }
        public bool TryDequeueBirth(out Birth birth)
        {
            if (births.Count > 0) { birth=births.Dequeue(); return true; }
            birth=default; return false;
        }
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n) && Math.Abs(n) <= 1e12;
        static bool Finite(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);
        static bool Number(JToken token, out double value)
        {
            value=0;
            if (!(token is JValue n) || n.Type != JTokenType.Integer && n.Type != JTokenType.Float)
                return false;
            return double.TryParse(n.ToString(CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) && Finite(value);
        }
        static bool Integer(JToken token, out int value)
        {
            value=0;
            if (!(token is JValue n) || n.Type != JTokenType.Integer) return false;
            return int.TryParse(n.ToString(CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value);
        }
        static bool Point(JArray row, int offset, out V3 point)
        {
            point=default;
            if (row.Count < offset+3 || !Number(row[offset],out double x)
                || !Number(row[offset+1],out double y) || !Number(row[offset+2],out double z)) return false;
            point=new V3(x,y,z); return true;
        }
        static bool Parse(JToken raw, int ownTeam, out Row row)
        {
            row=default;
            if (!(raw is JArray a) || a.Count < 3 || a[0]?.Type != JTokenType.String)
                return false;
            string type=(string)a[0];
            if (!Integer(a[1],out int id) || id <= 0) return false;
            string key=type+id.ToString(CultureInfo.InvariantCulture);
            if (type == "t")
            {
                if (a.Count != 3 || !Integer(a[2],out int to) || to <= 0) return false;
                row=new Row(Kind.Tether,key,id,0,to,TetherColor,default,default,default,0,false);
                return true;
            }
            if (type != "w" && type != "m" && type != "b") return false;
            if (a.Count != (type == "w" ? 13 : 7) || !Point(a,2,out V3 position)) return false;
            if (type == "w")
            {
                if (!Point(a,5,out V3 normal) || !Point(a,8,out V3 up)
                    || normal.Length < 1e-6 || up.Length < 1e-6
                    || Math.Abs(normal.Dot(up)) / (normal.Length*up.Length) > .9999
                    || !Integer(a[11],out int team) || team < 0
                    || !Number(a[12],out double health) || health < 0 || health > 1) return false;
                row=new Row(Kind.Wall,key,id,team,0,team==ownTeam?AllyColor:EnemyColor,
                    position,normal,up,health,false);
            }
            else
            {
                if (!Integer(a[5],out int team) || team < 0) return false;
                if (type == "m")
                {
                    if (!Integer(a[6],out int armed) || armed != 0 && armed != 1) return false;
                    row=new Row(Kind.Mine,key,id,team,0,team==ownTeam?AllyColor:EnemyMineColor,
                        position,default,default,0,armed==1);
                }
                else
                {
                    if (!Number(a[6],out double health) || health < 0 || health > 1) return false;
                    row=new Row(Kind.Beacon,key,id,team,0,team==ownTeam?AllyColor:EnemyColor,
                        position,default,default,health,false);
                }
            }
            return true;
        }
        // A *whole* accepted snapshot is required. Omitted ob means source onObj(undefined)
        // => empty replacement; explicitly malformed ob or any malformed row must NOT clear.
        // Server alone filters invisible enemy mines; never rebuild from world/ship guesses.
        public bool Replace(JObject snapshot, Scope received, bool admitted, int ownTeam)
        {
            if (!bound || !received.Current(scope) || !admitted || ownTeam < 0 || snapshot == null
                || (string)snapshot["t"] != "s" || !(snapshot["s"] is JArray)
                || !Number(snapshot["ts"],out double timestamp) || timestamp <= 0) return false;
            var mid = snapshot.Property("mid");
            if (mid != null && (!Integer(mid.Value,out int actualMid) || actualMid != scope.Mid))
                return false;
            var field = snapshot.Property("ob");
            if (field != null && !(field.Value is JArray)) return false;
            var rows = field?.Value as JArray;
            if (rows != null && rows.Count > Capacity) return false;
            var proposed=new Dictionary<string,Row>(StringComparer.Ordinal);
            if (rows != null) foreach (JToken token in rows)
            {
                if (!Parse(token,ownTeam,out Row parsed) || proposed.ContainsKey(parsed.Key)) return false;
                proposed.Add(parsed.Key,parsed);
            }
            // Commit atomically AFTER validating every row. A missing key is retired.
            foreach (var pair in proposed)
                if (!objects.ContainsKey(pair.Key)
                    && (pair.Value.Type == Kind.Wall || pair.Value.Type == Kind.Beacon))
                {
                    if (births.Count == BirthCapacity) births.Dequeue();
                    births.Enqueue(new Birth(pair.Value.Type,pair.Value.Position));
                }
            objects=proposed;
            return true;
        }
        // Tether endpoints must be actual admitted/alive actors of this scope; avoid
        // independent tether ids, stale ghost poses, guessed midpoints or hidden ships.
        public bool TryTether(Row row, IReadOnlyDictionary<int,Endpoint> endpoints,
            out V3 from, out V3 to)
        {
            from=to=default;
            if (!bound || row.Type != Kind.Tether || endpoints == null
                || !objects.TryGetValue(row.Key,out Row current) || current.Id != row.Id || current.To != row.To
                || !endpoints.TryGetValue(row.Id,out Endpoint a) || !endpoints.TryGetValue(row.To,out Endpoint b)
                || !a.Alive || !b.Alive || a.Actor == null || b.Actor == null
                || a.Id != row.Id || b.Id != row.To || a.Spawn < 0 || b.Spawn < 0
                || !a.Scope.Current(scope) || !b.Scope.Current(scope)
                || !Finite(a.Position) || !Finite(b.Position)) return false;
            from=a.Position; to=b.Position; return true;
        }
    }
}
