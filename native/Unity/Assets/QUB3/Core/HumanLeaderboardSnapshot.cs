using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // One immutable, server-ordered, human-only public /api/ladder response. Never locally rank,
    // add bots, persist profiles, or infer a pilot's position from a different leaderboard.
    public sealed class HumanLeaderboardSnapshot
    {
        public sealed class Row
        {
            public readonly string Pid, Name;
            public readonly double Rating, Xp;
            public readonly int Wins, Losses, Draws, Kills, Deaths, Level;
            internal Row(string pid, string name, double rating, double xp, int wins, int losses,
                int draws, int kills, int deaths, int level)
            {
                Pid = pid; Name = name; Rating = rating; Xp = xp;
                Wins = wins; Losses = losses; Draws = draws;
                Kills = kills; Deaths = deaths; Level = level;
            }
            public string Tier => HumanLeaderboardSnapshot.Tier(Rating);
            // Source: zero deaths display kills, otherwise toFixed(2).
            public string KillDeath => Deaths == 0 ? Kills.ToString(CultureInfo.InvariantCulture)
                : ((double)Kills / Deaths).ToString("F2", CultureInfo.InvariantCulture);
            public string Record(bool solo) => Wins + "–" + Losses + (solo ? "–" + Draws : "");
            public string RatingText => Math.Floor(Rating + .5).ToString(CultureInfo.InvariantCulture);
            public string XpText => Xp.ToString("#,##0.##", CultureInfo.InvariantCulture);
        }

        public static readonly ReadOnlyCollection<string> Kinds = Array.AsReadOnly(new[] {
            "team", "solo", "mining", "salvage", "engineering", "hacking", "hauling", "fishing", "piloting"
        });
        public static readonly ReadOnlyCollection<string> Labels = Array.AsReadOnly(new[] {
            "Team arena", "Ranked 1v1", "Mining", "Salvage", "Engineering", "Hacking", "Hauling", "Fishing", "Piloting"
        });
        readonly ReadOnlyCollection<Row>[] boards;
        public int Online { get; }
        HumanLeaderboardSnapshot(int online, ReadOnlyCollection<Row>[] boards) { Online = online; this.boards = boards; }
        public static int Index(string kind) { for (int i = 0; i < Kinds.Count; i++) if (Kinds[i] == kind) return i; return 0; }
        public IReadOnlyList<Row> Rows(string kind) => boards[Index(kind)];
        public static string Tier(double rating) => rating >= 1700 ? "Qubite" : rating >= 1500 ? "Diamond"
            : rating >= 1300 ? "Gold" : rating >= 1100 ? "Silver" : "Bronze";
        public static string TierColor(double rating) => rating >= 1700 ? "#b48cff" : rating >= 1500 ? "#93b9ff"
            : rating >= 1300 ? "#e8c45c" : rating >= 1100 ? "#b9c4ce" : "#c08a55";
        static int Count(JToken t)
        {
            if (t == null || t.Type != JTokenType.Integer) throw new FormatException("Invalid leaderboard count.");
            long n = (long)t;
            if (n < 0 || n > int.MaxValue) throw new FormatException("Invalid leaderboard count.");
            return (int)n;
        }
        static double Number(JToken t, bool positive)
        {
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float))
                throw new FormatException("Invalid leaderboard number.");
            double n = (double)t;
            if (double.IsNaN(n) || double.IsInfinity(n) || (positive && n < 0) || Math.Abs(n) > 9007199254740991d)
                throw new FormatException("Invalid leaderboard number.");
            return n;
        }
        static string Text(JToken t, int limit)
        {
            if (t?.Type != JTokenType.String) throw new FormatException("Invalid leaderboard text.");
            string s = (string)t;
            if (s.Length == 0 || s.Length > limit || string.IsNullOrWhiteSpace(s))
                throw new FormatException("Invalid leaderboard text.");
            return s;
        }
        static int SkillLevel(JToken t)
        {
            int level = Count(t);
            if (level < 1 || level > 60) throw new FormatException("Invalid skill level.");
            return level;
        }
        static ReadOnlyCollection<Row> ParseRows(JToken token, bool skill, bool solo)
        {
            if (!(token is JArray rows) || rows.Count > 300) throw new FormatException("Invalid leaderboard rows.");
            var result = new List<Row>(rows.Count);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in rows)
            {
                if (!(item is JObject r)) throw new FormatException("Invalid leaderboard row.");
                string pid = Text(r["pid"], 128), name = Text(r["name"], 128);
                if (!ids.Add(pid)) throw new FormatException("Duplicate leaderboard pilot.");
                result.Add(skill
                    ? new Row(pid, name, 0, Number(r["xp"], true), 0, 0, 0, 0, 0, SkillLevel(r["level"]))
                    : new Row(pid, name, Number(r["rating"], false), 0,
                        Count(r["w"]), Count(r["l"]), Count(r["draws"]), Count(r["k"]), Count(r["d"]), 0));
            }
            return result.AsReadOnly();
        }
        public static HumanLeaderboardSnapshot Parse(string raw)
        {
            if (raw == null || raw.Length > 4000000) throw new FormatException("Invalid leaderboard response size.");
            JObject obj;
            try
            {
                using (var sr = new System.IO.StringReader(raw))
                using (var reader = new JsonTextReader(sr) { MaxDepth = 12 })
                {
                    obj = JObject.Load(reader);
                    if (reader.Read()) throw new FormatException("Trailing leaderboard data.");
                }
            }
            catch (JsonException) { throw new FormatException("Invalid leaderboard JSON."); }
            var skills = obj["skills"] as JObject;
            if (skills == null || !(obj["bots"] is JArray bots) || bots.Count != 0)
                throw new FormatException("Invalid human leaderboard.");
            var boards = new ReadOnlyCollection<Row>[Kinds.Count];
            boards[0] = ParseRows(obj["players"], false, false);
            boards[1] = ParseRows(obj["solo"], false, true);
            for (int i = 2; i < boards.Length; i++) boards[i] = ParseRows(skills[Kinds[i]], true, false);
            return new HumanLeaderboardSnapshot(Count(obj["online"]), boards);
        }
    }
}
