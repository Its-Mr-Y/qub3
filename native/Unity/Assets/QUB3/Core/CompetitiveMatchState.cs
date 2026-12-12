using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Receive-only match UI state. Scores, rows, ratings and rewards are copied from Node,
    // never derived from kills, local simulation or the rank table.
    public sealed class CompetitiveMatchState
    {
        public sealed class Row
        {
            public readonly string Name;
            public readonly int Team, Kills, Assists, Deaths, Captures, Damage;
            public readonly bool Human, Own;
            public Row(JObject row, int you)
            {
                int id = Number(row["id"]), team = Number(row["team"]);
                if (team < 0 || team > 1) throw new FormatException("Match team");
                Own = id == you;
                Team = team;
                Name = Text(row["name"]);
                Human = RequiredBoolean(row["human"]);
                Kills = Number(row["k"]); Assists = Number(row["a"]);
                Deaths = Number(row["d"]); Captures = Number(row["c"]);
                Damage = Number(row["dmg"]);
            }
        }
        public sealed class Result
        {
            public readonly string Mode;
            public readonly double Outcome;
            public readonly int Delta, Credits, Rating, TotalCredits, Team, Score0, Score1;
            public readonly bool Practice, Skirmish, Forfeit;
            public readonly IReadOnlyList<Row> Rows;
            internal Result(JObject m, string mode, int you, int team)
            {
                if ((string)m["mode"] != mode || !(m["rows"] is JArray rows) || rows.Count > 32)
                    throw new FormatException("Match result mode/rows");
                Mode = mode; Team = team;
                if (m["res"]?.Type != JTokenType.Integer && m["res"]?.Type != JTokenType.Float)
                    throw new FormatException("Match outcome type");
                Outcome = (double)m["res"];
                if (Outcome != 0 && Outcome != 0.5 && Outcome != 1) throw new FormatException("Match outcome");
                Delta = Signed(m["d"]); Credits = Number(m["cr"]);
                Practice = RequiredBoolean(m["practice"]); Skirmish = RequiredBoolean(m["skirmish"]);
                Forfeit = RequiredBoolean(m["forfeit"]);
                var sc = Scores(m["sc"]); Score0 = sc[0]; Score1 = sc[1];
                var prof = m["prof"] as JObject ?? throw new FormatException("Match profile");
                Rating = Number(mode == "solo" ? prof["solo"]?["rating"] : prof["rating"]);
                TotalCredits = Number(prof["credits"]);
                var resultRows = new List<Row>();
                bool own = false;
                foreach (JObject item in rows)
                {
                    var row = new Row(item, you);
                    if (row.Own) { if (own || row.Team != team) throw new FormatException("Own result row"); own = true; }
                    resultRows.Add(row);
                }
                if (!own) throw new FormatException("Missing own result row");
                Rows = resultRows.AsReadOnly();
            }
        }
        public sealed class Offer
        {
            public readonly string Id, From, To;
            public readonly bool Incoming;
            internal Offer(JObject o)
            {
                Id = Text(o["id"]); From = Text(o["from"]); To = Text(o["to"]);
                if (Id.Length != 24 || !System.Text.RegularExpressions.Regex.IsMatch(Id, "^[0-9a-f]{24}$"))
                    throw new FormatException("Challenge id");
                Incoming = RequiredBoolean(o["incoming"]);
            }
        }
        public int Generation { get; private set; } = -1;
        public long Epoch { get; private set; }
        public int Mid { get; private set; } = -1;
        public int You { get; private set; }
        public int Team { get; private set; }
        public string Mode { get; private set; }
        public bool Queued { get; private set; }
        public string QueueMode { get; private set; }
        public int QueueCount { get; private set; }
        public int? QueueSeconds { get; private set; }
        public int Score0 { get; private set; }
        public int Score1 { get; private set; }
        public int Seconds { get; private set; }
        public int Countdown { get; private set; }
        public Offer Challenge { get; private set; }
        public Result Finished { get; private set; }
        public bool Leaving { get; private set; }
        public bool InMatch => Mid >= 0 && Mode != null && Finished == null;
        public static bool Arena(string mode) => mode == "tdm" || mode == "dom" || mode == "solo" || mode == "duel";
        public void Reset(int generation)
        {
            Generation = generation; Epoch = 0; Mid = -1; Mode = QueueMode = null;
            Queued = false; Challenge = null; Finished = null; Leaving = false;
            QueueCount = Score0 = Score1 = Seconds = Countdown = 0; QueueSeconds = null;
        }
        public void Begin(JObject match, int generation, long epoch, int mid, int you)
        {
            string mode = (string)match["mode"];
            if (!Arena(mode) || !(match["ships"] is JArray ships)) throw new FormatException("Match admission");
            int? team = null;
            foreach (JObject ship in ships)
                if (Number(ship["id"]) == you)
                {
                    if (team.HasValue) throw new FormatException("Duplicate own match ship");
                    team = Number(ship["team"]);
                }
            if (!team.HasValue || team < 0 || team > 1) throw new FormatException("Own match team");
            var scores = Scores(match["sc"]);
            Generation = generation; Epoch = epoch; Mid = mid; You = you; Team = team.Value; Mode = mode;
            Score0 = scores[0]; Score1 = scores[1]; Countdown = CountdownSeconds(match["cd"]);
            Queued = false; QueueMode = null; QueueSeconds = null; Challenge = null; Finished = null; Leaving = false;
        }
        public bool Current(int generation, long epoch, int mid) =>
            InMatch && Generation == generation && Epoch == epoch && Mid == mid;
        public void Snapshot(JObject m, int generation, long epoch)
        {
            if (!Current(generation, epoch, Number(m["mid"])) || Leaving) return;
            var score = Scores(m["sc"]);
            int seconds = Number(m["tm"]);
            int countdown = CountdownSeconds(m["cd"]);
            Score0 = score[0]; Score1 = score[1]; Seconds = seconds; Countdown = countdown;
        }
        public bool End(JObject m, int generation, long epoch)
        {
            if (!Current(generation, epoch, Number(m["mid"]))) return false;
            var result = new Result(m, Mode, You, Team);
            Finished = result; Mid = -1; Challenge = null; Queued = false; Leaving = false;
            return true;
        }
        public void Lobby(JObject m)
        {
            int n = Number(m["n"]);
            bool cancel = Boolean(m["cancel"], false);
            string mode = (string)m["mode"];
            if (mode != null && mode != "tdm" && mode != "dom" && mode != "any" && mode != "solo")
                throw new FormatException("Queue mode");
            int? seconds = m["in"] == null || m["in"].Type == JTokenType.Null ? (int?)null : Number(m["in"]);
            if (InMatch || Finished != null) return;
            Queued = !cancel && n > 0;
            QueueCount = Queued ? n : 0; QueueSeconds = Queued ? seconds : null;
            QueueMode = Queued ? mode : null;
        }
        public void Duel(JObject m)
        {
            if (m["offer"] == null || m["offer"].Type == JTokenType.Null) { Challenge = null; return; }
            if (InMatch || Finished != null) return;
            Challenge = new Offer(m["offer"] as JObject ?? throw new FormatException("Challenge"));
        }
        public void RequestLeave() { if (InMatch) Leaving = true; }
        public void Abandon() { Mid = -1; Mode = null; Challenge = null; Queued = false; Finished = null; Leaving = false; }
        static int CountdownSeconds(JToken token)
        {
            if (token == null || (token.Type != JTokenType.Float && token.Type != JTokenType.Integer))
                throw new FormatException("Countdown");
            double cd = (double)token;
            if (double.IsNaN(cd) || double.IsInfinity(cd) || cd < 0 || cd > 1000000)
                throw new FormatException("Countdown");
            return (int)Math.Ceiling(cd);
        }
        static int[] Scores(JToken token)
        {
            if (!(token is JArray a) || a.Count != 2) throw new FormatException("Match scores");
            return new[] { Number(a[0]), Number(a[1]) };
        }
        static int Signed(JToken t)
        {
            if (t == null || t.Type != JTokenType.Integer) throw new FormatException("Match integer");
            return (int)t;
        }
        static int Number(JToken t) { int v = Signed(t); if (v < 0 || v > 100000000) throw new FormatException("Match number"); return v; }
        static string Text(JToken t)
        {
            if (t?.Type != JTokenType.String || ((string)t).Length > 128) throw new FormatException("Match text");
            return (string)t;
        }
        // These fields are always emitted by original info(s), finish() and dueloffer.
        // Missing is unknown, never an invented "AI", "unranked" or outgoing challenge.
        static bool RequiredBoolean(JToken t)
        {
            if (t?.Type != JTokenType.Boolean) throw new FormatException("Match boolean missing");
            return (bool)t;
        }
        static bool Boolean(JToken t, bool absent = false)
        {
            if (t == null) return absent;
            if (t.Type != JTokenType.Boolean) throw new FormatException("Match boolean");
            return (bool)t;
        }
    }
}
