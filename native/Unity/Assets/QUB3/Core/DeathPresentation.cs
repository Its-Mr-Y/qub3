using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Wire-derived presentation ONLY. Neither a clock nor this class can spawn a ship.
    // Rows [13] and [15] are the server's alive flag and remaining respawn seconds.
    public sealed class DeathPresentation
    {
        public const string Heading = "Destroyed";
        public const string Unavailable =
            "Respawn is automatic on the server; this native client cannot request it.";
        public const bool CanRequestRespawn = false; // No negotiated native respawn feature or message.
        public bool HasShip { get; private set; }
        public bool Alive { get; private set; }
        public bool HasCountdown { get; private set; }
        public double Seconds { get; private set; }
        // A dead snapshot without an accepted kill cannot establish G.deathBy.
        public bool KillerFactKnown { get; private set; }
        public string Killer { get; private set; }
        public string Cause { get; private set; }
        public double DamageUntil { get; private set; }

        public bool WasDamaged(double now) => Alive && now < DamageUntil;

        bool hasHealth;
        long lastHealth;
        public int Generation { get; private set; }
        public long Epoch { get; private set; }
        public int Ship { get; private set; }
        public int Spawn { get; private set; }
        readonly List<FeedEntry> feed = new List<FeedEntry>();
        readonly Dictionary<int, bool> others = new Dictionary<int, bool>();
        public IReadOnlyList<FeedEntry> Feed => feed;
        public bool Show => HasShip && !Alive;
        public string Detail =>
            (Killer == null ? "" : "by " + Killer + " · ")
            + (
                HasCountdown
                    ? "respawn in "
                        + Math.Max(0, Math.Ceiling(Seconds))
                            .ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : "waiting for server countdown"
            );

        public sealed class FeedEntry
        {
            public readonly string Text;
            public readonly double Until;

            public FeedEntry(string text, double until)
            {
                Text = text;
                Until = until;
            }
        }

        public void Reset()
        {
            HasShip = Alive = HasCountdown = false;
            Seconds = DamageUntil = 0;
            hasHealth = false;
            lastHealth = 0;
            Killer = Cause = null;
            KillerFactKnown = false;
            Ship = Spawn = 0;
            feed.Clear();
            others.Clear();
        }

        public void Match(int generation, long epoch, int ship, int spawn, bool alive)
        {
            Reset();
            Generation = generation;
            Epoch = epoch;
            Ship = ship;
            Spawn = spawn;
            HasShip = true;
            Alive = alive; // Initial dead match has no countdown until the first snapshot.
        }

        public void Snapshot(int ship, bool alive, double remaining, int hp, int shield, double now)
        {
            if (!HasShip || Ship != ship)
                return;
            long health = (long)Math.Max(0, hp) + Math.Max(0, shield);
            if (alive && Alive && hasHealth && health < lastHealth - 1)
                DamageUntil = now + 0.35; // Browser G.hurtT; presentation only.
            hasHealth = true;
            lastHealth = health;
            if (alive)
            {
                Alive = true;
                HasCountdown = false;
                Killer = Cause = null;
                KillerFactKnown = false;
                return;
            }
            Alive = false;
            DamageUntil = 0;
            if (double.IsNaN(remaining) || double.IsInfinity(remaining) || remaining < 0)
                return;
            HasCountdown = true;
            Seconds = remaining; // Never locally decrement or infer a fixed respawn duration.
        }

        public void Other(int id, bool alive)
        {
            if (HasShip && id != Ship && id > 0)
                others[id] = alive;
        }

        public void Kill(
            int killerId,
            int victimId,
            string killerName,
            string victimName,
            bool swallowed,
            double now
        )
        {
            if (!HasShip || victimId <= 0)
                return;
            if (victimId == Ship)
            {
                if (!Alive)
                    return; // Duplicate kill, including following an initial dead match.
                Alive = false;
                HasCountdown = false;
                DamageUntil = 0;
                Killer = killerId > 0 && killerId != Ship ? killerName : null;
                KillerFactKnown = killerId <= 0 || killerId != Ship && killerName != null;
                Cause = swallowed ? "Swallowed · The space whale is slipping away" : null;
            }
            if (victimId != Ship)
            {
                if (!others.TryGetValue(victimId, out bool wasAlive) || !wasAlive)
                    return;
                others[victimId] = false;
            }
            string victim = victimName;
            if (string.IsNullOrEmpty(victim))
                return;
            Push(
                swallowed ? victim + " was swallowed by the space whale"
                    : killerId > 0 && killerId != victimId && !string.IsNullOrEmpty(killerName)
                        ? killerName + " destroyed " + victim
                    : victim + " crashed",
                now
            );
            if (killerId == Ship && victimId != Ship)
                Push("Kill · " + victim, now);
        }

        public void Ghost(int id, string name, bool leaving, double now)
        {
            if (!HasShip || id == Ship || string.IsNullOrEmpty(name))
                return;
            Push(
                name
                    + (
                        leaving
                            ? " logged off: their ship stays in space for 60 s"
                            : " is back in their ship"
                    ),
                now
            );
        }

        public void Spawned(int ship, int spawn)
        {
            if (!HasShip || ship != Ship || spawn <= Spawn)
                return;
            Spawn = spawn;
            Alive = true;
            HasCountdown = false;
            Killer = Cause = null;
            KillerFactKnown = false;
            hasHealth = false;
            DamageUntil = 0;
        }

        public void Removed(int id)
        {
            if (id == Ship)
                Reset();
            else
                others.Remove(id);
        }

        public void Expire(double now)
        {
            for (int i = feed.Count - 1; i >= 0; i--)
                if (now >= feed[i].Until)
                    feed.RemoveAt(i);
        }

        void Push(string text, double now)
        {
            feed.Insert(0, new FeedEntry(text, now + 7));
            if (feed.Count > 5)
                feed.RemoveAt(5);
        }
    }
}
