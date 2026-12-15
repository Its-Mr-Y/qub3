using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Wire-derived presentation ONLY. Neither a clock nor this class can spawn a ship.
    // Rows [13] and [15] are the server's alive flag and remaining respawn seconds.
    public sealed class DeathPresentation
    {
        public const string Heading = "Destroyed";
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
        public int DamageSerial { get; private set; }

        public bool WasDamaged(double now) => Alive && now < DamageUntil;

        bool hasHealth;
        long lastHealth;
        public int Generation { get; private set; }
        public long Epoch { get; private set; }
        public int Ship { get; private set; }
        public int Spawn { get; private set; }
        readonly List<FeedEntry> feed = new List<FeedEntry>();
        // Browser centerMsg calls raised by accepted match events (kill confirm, beacons).
        readonly Queue<CenterCue> cues = new Queue<CenterCue>();
        public bool TryTakeCue(out CenterCue cue)
        {
            cue = cues.Count > 0 ? cues.Dequeue() : default;
            return cue.Big != null;
        }
        void Cue(string big, string small, double seconds, int sound)
        {
            if (cues.Count >= 4) cues.Dequeue();
            cues.Enqueue(new CenterCue(big, small, seconds, sound));
        }
        public readonly struct CenterCue
        {
            public readonly string Big, Small;
            public readonly double Seconds;
            public readonly int Sound; // +1 browser sfx('cap'), -1 sfx('lost'), 0 none
            public CenterCue(string big, string small, double seconds, int sound)
            { Big = big; Small = small; Seconds = seconds; Sound = sound; }
        }

        const string BeaconNames = "ABC"; // shared.js BEACONS names

        // Browser onEvent 'cap' / 'neu'. ownTeam is the accepted match team.
        public void BeaconCaptured(int beacon, bool mine)
        {
            if (HasShip && beacon >= 0 && beacon < BeaconNames.Length)
                Cue("Beacon " + BeaconNames[beacon] + (mine ? " captured" : " lost"), "", 1.6, mine ? 1 : -1);
        }
        public void BeaconNeutralized(int beacon)
        {
            if (HasShip && beacon >= 0 && beacon < BeaconNames.Length)
                Cue("Beacon " + BeaconNames[beacon] + " neutralized", "", 1.2, 0);
        }

        // Browser onEvent 'add' (another human) and 'bot' feed lines.
        public void Arrived(int id, string name, string sectorName, double now)
        {
            if (HasShip && id != Ship && !string.IsNullOrEmpty(name))
                Push(now, new FeedName(id, name), sectorName == null ? " joined the match" : " arrived in " + sectorName);
        }
        public void BotTookOver(int id, string name, double now)
        {
            if (HasShip && id != Ship && !string.IsNullOrEmpty(name))
                Push(now, new FeedName(id, name), " left; an AI pilot took over");
        }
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
                    : "respawning…"
            );

        public sealed class FeedEntry
        {
            public readonly string Text; // plain line
            public readonly string Rich; // IMGUI rich text: team-coloured names, own name bold
            public readonly double Until;

            public FeedEntry(string text, string rich, double until)
            {
                Text = text;
                Rich = rich;
                Until = until;
            }
        }

        // Browser nameSpan(): true = ally, false = enemy, null = team not known (left uncoloured).
        public Func<int, bool?> AllyOf;
        const string AllyColor = "#3ee8d2", EnemyColor = "#ff5a4c"; // browser ALLYC / ENEMYC

        readonly struct FeedName
        {
            public readonly int Id;
            public readonly string Name;
            public FeedName(int id, string name) { Id = id; Name = name; }
        }

        public void Reset()
        {
            HasShip = Alive = HasCountdown = false;
            Seconds = DamageUntil = 0;
            DamageSerial = 0;
            hasHealth = false;
            lastHealth = 0;
            Killer = Cause = null;
            KillerFactKnown = false;
            Ship = Spawn = 0;
            feed.Clear();
            cues.Clear();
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
            {
                DamageUntil = now + 0.35; // Browser G.hurtT; presentation only.
                DamageSerial++;
            }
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

        public bool Kill(
            int killerId,
            int victimId,
            string killerName,
            string victimName,
            string cause,
            double now
        )
        {
            if (!HasShip || victimId <= 0)
                return false;
            if (victimId == Ship)
            {
                if (!Alive)
                    return false; // Duplicate kill, including following an initial dead match.
                Alive = false;
                HasCountdown = false;
                DamageUntil = 0;
                Killer = killerId > 0 && killerId != Ship ? killerName : null;
                KillerFactKnown = killerId <= 0 || killerId != Ship && killerName != null;
                Cause = cause == "whale" ? "Destroyed" // retired server cause; neutral line
                    : cause == "overload" ? "Engine overload · Boost and air brake held together"
                    : null;
            }
            if (victimId != Ship)
            {
                if (!others.TryGetValue(victimId, out bool wasAlive) || !wasAlive)
                    return false;
                others[victimId] = false;
            }
            string victim = victimName;
            if (string.IsNullOrEmpty(victim))
                return false;
            var fallen = new FeedName(victimId, victim);
            if (cause == "whale") // server may still report the retired whale cause
                Push(now, fallen, " was destroyed");
            else if (cause == "overload")
                Push(now, fallen, " lost their ship to an engine overload");
            else if (killerId > 0 && killerId != victimId && !string.IsNullOrEmpty(killerName))
                Push(now, new FeedName(killerId, killerName), " destroyed ", fallen);
            else
                Push(now, fallen, " crashed");
            if (killerId == Ship && victimId != Ship)
                Cue("Kill", victim, 1.2, 0);
            return true;
        }

        public void Ghost(int id, string name, bool leaving, double now)
        {
            if (!HasShip || id == Ship || string.IsNullOrEmpty(name))
                return;
            Push(now, new FeedName(id, name),
                leaving ? " logged off: their ship stays in space for 60 s" : " is back in their ship");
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

        // Parts are literal strings or FeedName spans.
        void Push(double now, params object[] parts)
        {
            var plain = new System.Text.StringBuilder();
            var rich = new System.Text.StringBuilder();
            foreach (var part in parts)
            {
                if (!(part is FeedName span))
                {
                    plain.Append((string)part);
                    rich.Append((string)part);
                    continue;
                }
                plain.Append(span.Name);
                bool own = span.Id == Ship;
                bool? ally = own ? true : AllyOf?.Invoke(span.Id);
                // IMGUI has no rich-text escape, so a server name may not open a tag.
                string name = span.Name.Replace('<', '\u2039');
                if (own) name = "<b>" + name + "</b>";
                if (ally.HasValue)
                    name = "<color=" + (ally.Value ? AllyColor : EnemyColor) + ">"
                        + name + "</color>";
                rich.Append(name);
            }
            feed.Insert(0, new FeedEntry(plain.ToString(), rich.ToString(), now + 7));
            if (feed.Count > 5)
                feed.RemoveAt(5);
        }
    }
}
