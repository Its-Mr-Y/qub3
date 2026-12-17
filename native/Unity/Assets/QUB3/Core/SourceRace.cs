using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Read-only server publication. Neither the course nor the visual clock tests a crossing.
    public sealed class SourceRace
    {
        public sealed class Gate
        {
            public V3 Center, Normal;
            public double Radius;
        }
        public sealed class Course
        {
            public string Sector, Name, Tag;
            public double[] Par;
            public Gate[] Gates;
        }
        public sealed class Entry
        {
            public string Name, Hull;
            public double Time;
        }
        public sealed class Message
        {
            public string Kind, Heading, Detail;
            public double Seconds;
        }
        // Separate from center text: an accepted gate intentionally has NO Message,
        // just as a rejected transition returns null. Only this typed post-mutation
        // witness can sound a gate, never LastMessage or the incoming packet.
        public enum AcceptedKind { Go, Gate, End, Off }
        public readonly struct AcceptedTransition
        {
            public readonly AcceptedKind Kind;
            public readonly Course Course;
            public readonly long Ordinal;
            public readonly int Next;
            public readonly bool Running;
            internal AcceptedTransition(AcceptedKind kind, Course course, long ordinal,
                int next, bool running)
            { Kind = kind; Course = course; Ordinal = ordinal; Next = next; Running = running; }
        }
        long acceptedOrdinal;
        public long AcceptedOrdinal => acceptedOrdinal;
        public Course Track { get; private set; }
        public Entry[] Top { get; private set; }
        public double? PersonalBest { get; private set; }
        public int BoardMedal { get; private set; } = -1;
        public bool BoardKnown { get; private set; }
        public bool Running { get; private set; }
        public int Next { get; private set; }
        public double? Split { get; private set; }
        public double SplitAt { get; private set; }
        public double StartedAt { get; private set; }
        public Message LastMessage { get; private set; }

        static double Number(JToken value, double min, double max)
        {
            if (value == null || value.Type != JTokenType.Integer && value.Type != JTokenType.Float)
                throw new InvalidOperationException("Invalid race number");
            double n = (double)value;
            if (double.IsNaN(n) || double.IsInfinity(n) || n < min || n > max)
                throw new InvalidOperationException("Race number out of bounds");
            return n;
        }
        static int Integer(JToken token, int min, int max)
        {
            if (token == null || token.Type != JTokenType.Integer) throw new InvalidOperationException("Invalid race integer");
            long n = (long)token;
            if (n < min || n > max) throw new InvalidOperationException("Race integer out of bounds");
            return (int)n;
        }
        static string Text(JToken token, int limit)
        {
            if (token?.Type != JTokenType.String) throw new InvalidOperationException("Invalid race text");
            string value = (string)token;
            if (value.Length > limit || value.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                throw new InvalidOperationException("Invalid race text length");
            return value;
        }
        static V3 Vector(JToken token, double bound)
        {
            if (!(token is JArray a) || a.Count != 3) throw new InvalidOperationException("Invalid race vector");
            return new V3(Number(a[0], -bound, bound), Number(a[1], -bound, bound), Number(a[2], -bound, bound));
        }
        public static Course ReadCourse(JToken token, string sector, double bound)
        {
            if (sector == "hub" || sector == "greenhouse" || sector == "quarry" || sector == "crucible" || sector == "strike" || sector == "gravlab")
            {
                if (token != null) throw new InvalidOperationException("Race course in non-race sector");
                return null;
            }
            int count = (sector == "haven" || sector == "abyss") ? 8
                : (sector == "drift" || sector == "foundry") ? 10
                : (sector == "reach" || sector == "rim") ? 12 : 0;
            if (count == 0 || !(token is JObject obj) || !(obj["par"] is JArray par) || par.Count != 3
                || !(obj["gates"] is JArray gates) || gates.Count != count)
                throw new InvalidOperationException("Missing or malformed authored race course");
            var course = new Course { Sector = sector, Name = Text(obj["name"], 64), Tag = Text(obj["tag"], 160),
                Par = new[] { Number(par[0], 1, 10000), Number(par[1], 1, 10000), Number(par[2], 1, 10000) },
                Gates = new Gate[count] };
            if (course.Par[0] >= course.Par[1] || course.Par[1] >= course.Par[2])
                throw new InvalidOperationException("Race medal order");
            for (int i = 0; i < count; ++i)
            {
                if (!(gates[i] is JObject g)) throw new InvalidOperationException("Malformed race gate");
                var center = Vector(g["c"], bound);
                var normal = Vector(g["n"], 1);
                double length = normal.Length;
                if (length < .999 || length > 1.001)
                    throw new InvalidOperationException("Nonunit race normal");
                course.Gates[i] = new Gate { Center = center, Normal = normal, Radius = Number(g["r"], 1, 100) };
            }
            return course;
        }
        public void Begin(Course course)
        {
            Track = course;
            Top = null;
            BoardKnown = Running = false;
            PersonalBest = null;
            BoardMedal = -1;
            Split = null;
            LastMessage = null;
            acceptedOrdinal = 0;
        }
        public void Respawn()
        {
            Running = false;
            Split = null;
        }
        // Source fmtRace: JS Math.round for nonnegative seconds (not banker rounding).
        public static string Format(double? seconds)
        {
            if (!seconds.HasValue || double.IsNaN(seconds.Value) || seconds.Value < 0) return "--:--.---";
            long ms = (long)Math.Floor(seconds.Value * 1000 + .5);
            return (ms / 60000).ToString(CultureInfo.InvariantCulture) + ":"
                + ((ms / 1000) % 60).ToString("00", CultureInfo.InvariantCulture) + "."
                + (ms % 1000).ToString("000", CultureInfo.InvariantCulture);
        }
        public static string Medal(int index) => index == 0 ? "gold" : index == 1 ? "silver" : index == 2 ? "bronze" : null;
        public static string Risk(string sector) => sector == "haven" ? "Haven is safe: nobody can shoot you here."
            : sector == "abyss" ? "Velvet Abyss has light patrols, but a crash here only sends you back to the Hub."
            : sector == "drift" ? "Pirates don't stop for racers, but a crash here only sends you back to the Hub."
            : sector == "foundry" ? "Heavy pirates patrol the ore lanes, but your cargo stays safe on death."
            : sector == "reach" ? "Elite patrols weave between the hulks, though a loss only returns you to the Hub."
            : sector == "rim" ? "Hunters patrol the course. If destroyed, you return to the Hub with your cargo." : null;
        public bool AcceptBoard(JObject m)
        {
            if (Track == null) return false;
            if (!(m["top"] is JArray rows) || rows.Count > 10)
                throw new InvalidOperationException("Invalid race leaderboard");
            double? pb = m["pb"]?.Type == JTokenType.Null ? (double?)null : Number(m["pb"], 0, 100000);
            int medal = Integer(m["medal"], -1, 2);
            var top = new Entry[rows.Count];
            double previous = 0;
            for (int i = 0; i < rows.Count; ++i)
            {
                if (!(rows[i] is JArray row) || row.Count != 3)
                    throw new InvalidOperationException("Invalid race board entry");
                var entry = new Entry { Name = Text(row[0], 64), Hull = Text(row[1], 40), Time = Number(row[2], 0, 100000) };
                if (i != 0 && entry.Time < previous) return false;
                top[i] = entry;
                previous = entry.Time;
            }
            Top = top;
            PersonalBest = pb;
            BoardMedal = medal;
            BoardKnown = true;
            return true;
        }
        public Message AcceptRace(JObject m, double now, double roundTripMilliseconds = 0)
            => AcceptRace(m, now, roundTripMilliseconds, out _);

        // Never change the old center-message return. This overload only records
        // success after the existing branch has actually advanced the local race.
        public Message AcceptRace(JObject m, double now, double roundTripMilliseconds,
            out AcceptedTransition? accepted)
        {
            accepted = null;
            if (Track == null) return null;
            double lag = Math.Max(0, Math.Min(30000, roundTripMilliseconds)) / 2000;
            string kind = (string)m["k"];
            Message result;
            if (kind == "go")
            {
                if (Running || Integer(m["n"], 1, 32) != Track.Gates.Length
                    || Integer(m["next"], 1, 32) != 1) return null;
                Running = true;
                Next = 1;
                Split = null;
                StartedAt = now - lag;
                result = new Message { Kind = kind, Heading = "Go!", Detail = Track.Name + " · "
                    + (Track.Gates.Length - 1) + " gates, then back through the start ring", Seconds = 2.2 };
            }
            else if (kind == "gate")
            {
                if (!Running) return null;
                int next = Integer(m["next"], 0, Track.Gates.Length - 1);
                double at = Number(m["at"], 0, 100000);
                if (next != (Next + 1) % Track.Gates.Length || Split.HasValue && at <= Split.Value) return null;
                Next = next;
                Split = at;
                SplitAt = now;
                StartedAt = now - lag - at;
                result = null;
            }
            else if (kind == "end")
            {
                if (!Running || Next != 0) return null;
                double time = Number(m["time"], 0, 100000), best = Number(m["best"], 0, 100000);
                if (m["pb"]?.Type != JTokenType.Boolean || m["cr"]?.Type != JTokenType.Integer) return null;
                int medal = Integer(m["medal"], -1, 2), cr = Integer(m["cr"], 0, 100000000), rank = Integer(m["rank"], 0, 10);
                bool pb = (bool)m["pb"];
                string md = medal >= 0 ? char.ToUpperInvariant(Medal(medal)[0]) + Medal(medal).Substring(1) + " medal"
                    : "No medal (bronze is " + Format(Track.Par[2]) + ")";
                Running = false;
                result = new Message { Kind = kind, Heading = Format(time), Seconds = 6,
                    Detail = Track.Name + " · " + md + (pb ? " · personal best" : " · best " + Format(best))
                    + (cr > 0 ? " · +" + cr + " cr" : "") + (rank > 0 ? " · #" + rank + " on the board" : "") };
            }
            else if (kind == "off")
            {
                if (!Running) return null;
                string reason = Text(m["why"], 160);
                Running = false;
                result = new Message { Kind = kind, Heading = "", Detail = reason, Seconds = 3.5 };
            }
            else return null;
            LastMessage = result;
            // Ordinals are per authored course and advance on accepted transitions
            // only. Do not recycle an ordinal if a long-lived session overflows.
            if (acceptedOrdinal < long.MaxValue)
            {
                ++acceptedOrdinal;
                AcceptedKind acceptedKind = kind == "go" ? AcceptedKind.Go
                    : kind == "gate" ? AcceptedKind.Gate
                    : kind == "end" ? AcceptedKind.End : AcceptedKind.Off;
                accepted = new AcceptedTransition(acceptedKind, Track,
                    acceptedOrdinal, Next, Running);
            }
            return result;
        }
        public double? Clock(double now) => Running ? Math.Max(0, now - StartedAt) : (double?)null;
        public bool SplitVisible(double now) => Running && Split.HasValue && now - SplitAt < 1.8;
    }
}
