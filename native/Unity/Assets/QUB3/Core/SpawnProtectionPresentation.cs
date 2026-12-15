using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // A drawing lease, NOT a damage/targeting authority. Caller must first admit the
    // current Game actor and full info/event/snapshot in its existing world/session scope.
    public sealed class SpawnProtectionPresentation
    {
        public readonly struct Scope
        {
            public readonly int Id, Generation, Mid, Spawn;
            public readonly long WorldEpoch;
            public readonly object Actor;
            public Scope(int id, object actor, int generation, int mid, long epoch, int spawn)
            {
                Id = id; Actor = actor; Generation = generation; Mid = mid;
                WorldEpoch = epoch; Spawn = spawn;
            }
            public bool Valid => Id >= 0 && Actor != null && Generation >= 0 && Mid >= 0
                && WorldEpoch >= 0 && Spawn >= 0;
        }

        public readonly struct Frame
        {
            public readonly bool Visible;
            public readonly double Radius, Opacity, Left, Span;
            public Frame(bool visible, double radius, double opacity, double left, double span)
            {
                Visible = visible; Radius = radius; Opacity = opacity; Left = left; Span = span;
            }
        }

        sealed class Fact
        {
            public Scope Scope;
            public bool Own, Alive, Hidden, HasDuration, FlagKnown, Protected;
            public double Left, Span;
            public bool SpawnEventSeen;
        }
        readonly Dictionary<int, Fact> facts = new Dictionary<int, Fact>();
        double phase;
        public int Count => facts.Count;
        public void Clear() { facts.Clear(); phase = 0; }

        static bool Same(Scope a, Scope b) => a.Valid && b.Valid && a.Id == b.Id
            && ReferenceEquals(a.Actor, b.Actor) && a.Generation == b.Generation
            && a.Mid == b.Mid && a.WorldEpoch == b.WorldEpoch && a.Spawn == b.Spawn;
        static bool Seconds(JToken token, out double value)
        {
            value = 0;
            if (token == null || token.Type != JTokenType.Float && token.Type != JTokenType.Integer)
                return false;
            try { value = token.Value<double>(); }
            catch (Exception) { return false; }
            // Browser receives short real durations. Refuse malformed/unbounded values,
            // never synthesize a visual countdown from HP, shield or reconnect age.
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value <= 3600;
        }
        static bool Finite(JToken token)
        {
            if (token == null || token.Type != JTokenType.Float && token.Type != JTokenType.Integer)
                return false;
            try { double value = token.Value<double>(); return !double.IsNaN(value)
                    && !double.IsInfinity(value) && Math.Abs(value) <= 1000000; }
            catch (Exception) { return false; }
        }

        // Full Node info.prot (including exact zero); absence is UNKNOWN, not source 2.5.
        // A new actor instance always retires any old id's sprite/fact, even same spawn.
        public bool CaptureInfo(Scope scope, bool own, bool alive, JToken duration)
        {
            if (!scope.Valid) { if (scope.Id >= 0) facts.Remove(scope.Id); return false; }
            var fact = new Fact { Scope = scope, Own = own, Alive = alive };
            facts[scope.Id] = fact;
            if (!Seconds(duration, out double seconds)) return false;
            fact.Left = alive ? seconds : 0;
            fact.Span = seconds;
            fact.HasDuration = true;
            return true;
        }

        // Source e.sp e[10] defaults to 2.5 ONLY when the accepted event omits it.
        // Exact spawn increase avoids replaying an old/duplicated same-spawn event.
        public bool CaptureSpawn(Scope scope, JArray e)
        {
            if (!scope.Valid || !facts.TryGetValue(scope.Id, out Fact fact)
                || !ReferenceEquals(fact.Scope.Actor, scope.Actor)
                || fact.Scope.Generation != scope.Generation || fact.Scope.Mid != scope.Mid
                || fact.Scope.WorldEpoch != scope.WorldEpoch || scope.Spawn <= fact.Scope.Spawn)
                return false;
            // Retire old spawn before parsing: malformed new life cannot inherit old glow.
            fact.Scope = scope;
            fact.Left = fact.Span = 0;
            fact.HasDuration = fact.FlagKnown = fact.Protected = false;
            fact.Alive = fact.Hidden = fact.SpawnEventSeen = false;
            if (e == null || e.Count < 10 || e[0]?.Type != JTokenType.String
                || (string)e[0] != "sp" || e[1]?.Type != JTokenType.Integer || e[9]?.Type != JTokenType.Integer)
                return false;
            long id, spawn;
            try { id = e[1].Value<long>(); spawn = e[9].Value<long>(); }
            catch (Exception) { return false; }
            if (id != scope.Id || spawn != scope.Spawn) return false;
            for (int i = 2; i <= 8; i++) if (!Finite(e[i])) return false;
            double seconds;
            if (e.Count == 10) seconds = 2.5; // actual missing e[10], not null/NaN/undefined coercion
            else if (!Seconds(e[10], out seconds)) return false;
            fact.Left = fact.Span = seconds;
            fact.Alive = true;
            fact.HasDuration = true;
            fact.SpawnEventSeen = true;
            return true;
        }

        // Typed current row[13], including own bit4. Remote bit4 gates visuals but
        // never manufactures a duration when no full info/sp was admitted.
        public bool CaptureSnapshot(Scope scope, JToken flags, bool hidden)
        {
            if (!facts.TryGetValue(scope.Id, out Fact fact) || !Same(fact.Scope, scope)
                || flags?.Type != JTokenType.Integer) return false;
            long raw;
            try { raw = flags.Value<long>(); } catch (Exception) { return false; }
            if (raw < 0 || raw > int.MaxValue) return false;
            fact.Alive = (raw & 1) != 0;
            fact.Hidden = hidden;
            fact.Protected = (raw & 4) != 0;
            fact.FlagKnown = true;
            if (!fact.Alive) fact.Left = 0;
            return true;
        }

        // Host supplies the already bounded source RAF dt once per rendered world frame.
        // Even a hidden actor's countdown advances; no DateTime or reconnect aging.
        public bool Advance(double sourceFrameSeconds)
        {
            if (double.IsNaN(sourceFrameSeconds) || double.IsInfinity(sourceFrameSeconds)
                || sourceFrameSeconds < 0 || sourceFrameSeconds > .05) return false;
            phase += sourceFrameSeconds;
            foreach (Fact f in facts.Values) f.Left = Math.Max(0, f.Left - sourceFrameSeconds);
            return true;
        }

        public Frame Read(Scope scope, bool actorVisible, bool menuOverlay, bool cockpit,
            double radius)
        {
            if (!facts.TryGetValue(scope.Id, out Fact f) || !Same(f.Scope, scope)
                || !f.HasDuration || !f.Alive || f.Hidden || !actorVisible || menuOverlay
                || cockpit || f.Left <= 0 || double.IsNaN(radius) || double.IsInfinity(radius)
                || radius <= 0 || radius > 100000) return default;
            // Browser: own locally remaining P.prot OR latest srvProt; remote latest
            // flag if known, otherwise the admitted full-info/sp duration.
            bool protectedBySource = f.Own ? f.Left > 0 || f.Protected
                : f.FlagKnown ? f.Protected : f.Left > 0;
            if (!protectedBySource) return default;
            double fade = Math.Max(0, Math.Min(1, f.Left / Math.Max(.01, f.Span)));
            return new Frame(true, radius * (4 + .25 * Math.Sin(phase * 9)),
                fade * (.3 + .12 * Math.Sin(phase * 13)), f.Left, f.Span);
        }

        public void Death(Scope scope)
        {
            if (!facts.TryGetValue(scope.Id, out Fact f) || !Same(f.Scope, scope)) return;
            f.Alive = false;
            f.Left = 0;
        }

        public void Remove(int id, object actor)
        {
            if (facts.TryGetValue(id, out Fact f) && ReferenceEquals(f.Scope.Actor, actor))
                facts.Remove(id);
        }
    }
}
