using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Receive-only presentation. No commands, local cooldown simulation, or client-side effects.
    // Feed ONLY accepted current-generation/current-match/current-spawn messages, after Game's guards.
    public sealed class SkillPresentation
    {
        public sealed class Definition
        {
            public readonly string Key,
                Name,
                Glyph;
            public readonly double Cooldown;

            public Definition(string key, string name, double cooldown, string glyph)
            {
                Key = key;
                Name = name;
                Cooldown = cooldown;
                Glyph = glyph;
            }
        }

        // Glyph is a native text/line-art mnemonic, NOT a reproduction of the browser's artwork.
        public static readonly IReadOnlyDictionary<string, Definition> Catalog = new Dictionary<
            string,
            Definition
        >(StringComparer.Ordinal)
        {
            { "flare", new Definition("flare", "Flares", 18, "*") },
            { "repair", new Definition("repair", "Repair Kit", 30, "+") },
            { "dash", new Definition("dash", "Afterburner Dash", 12, ">>") },
            { "overcharge", new Definition("overcharge", "Overcharge", 28, "!") },
            { "bulwark", new Definition("bulwark", "Bulwark", 30, "[]") },
            { "cloak", new Definition("cloak", "Cloak", 24, "<>") },
            { "deploy", new Definition("deploy", "Deploy Turret", 30, "T") },
            { "siege", new Definition("siege", "Siege Mode", 20, "O") },
            { "tether", new Definition("tether", "Tether Line", 22, "-") },
            { "phantom", new Definition("phantom", "Phantom Wing", 26, "<>") },
            { "wall", new Definition("wall", "Barrier Wall", 28, "|") },
            { "shift", new Definition("shift", "Spectrum Shift", 24, "#") },
            { "mines", new Definition("mines", "Mine Belt", 25, ".") },
            { "emp", new Definition("emp", "EMP Pulse", 30, "O") },
            { "ram", new Definition("ram", "Ram Charge", 20, ">") },
            { "recall", new Definition("recall", "Recall Beacon", 24, "<-") },
            { "scan", new Definition("scan", "Deep Scan", 28, "?") },
            { "vent", new Definition("vent", "Vent", 18, "~") },
        };
        public static readonly IReadOnlyDictionary<string, string> HullSkill = new Dictionary<
            string,
            string
        >(StringComparer.Ordinal)
        {
            { "interceptor", "dash" },
            { "recon", "cloak" },
            { "fighter", "overcharge" },
            { "engineer", "deploy" },
            { "lancer", "siege" },
            { "frigate", "bulwark" },
            { "harpoon", "tether" },
            { "mirage", "phantom" },
            { "aegis", "wall" },
            { "prism", "shift" },
            { "sapper", "mines" },
            { "breaker", "emp" },
            { "breacher", "ram" },
            { "anchor", "recall" },
            { "oracle", "scan" },
            { "furnace", "vent" },
        };

        public sealed class Card
        {
            public readonly int Slot;
            public readonly Definition Skill;
            public readonly string State; // ACTIVE, COOLDOWN, READY, UNKNOWN, DESTROYED
            public readonly double? Remaining,
                ActiveSeconds,
                Fill; // unknown != zero
            public readonly bool EligibleForFutureRequest; // advisory only, not native protocol permission

            public Card(int slot, Definition skill, string state, double? remaining, double? active)
            {
                Slot = slot;
                Skill = skill;
                State = state;
                Remaining = remaining;
                ActiveSeconds = active;
                Fill = remaining.HasValue
                    ? Math.Max(0, Math.Min(1, remaining.Value / skill.Cooldown))
                    : (double?)null;
                EligibleForFutureRequest = state == "READY";
            }

            public string Countdown =>
                Remaining.HasValue && Remaining.Value > 0
                    ? Math.Ceiling(Remaining.Value)
                        .ToString(System.Globalization.CultureInfo.InvariantCulture) + "s"
                    : "";
        }

        string hull;
        bool alive;
        double?[] sk; // server m.sk, never predicted/ticked; null is missing metadata
        double? turret; // server s.tu owner/time; absent is unknown, NOT an expired turret
        public double? RespawnSeconds { get; private set; }
        public bool HasCooldownMetadata => sk != null;

        public void Reset(string acceptedHull, bool acceptedAlive)
        {
            if (acceptedHull != null && !HullSkill.ContainsKey(acceptedHull))
                throw new ArgumentException("Unknown authoritative hull", nameof(acceptedHull));
            hull = acceptedHull;
            alive = acceptedAlive;
            sk = null;
            turret = null;
            RespawnSeconds = null;
        }

        public void AcceptSelfSkillState(double[] state)
        {
            // shared.setSkillState accepts legacy 8/11/16+; don't silently fabricate optional timers.
            if (!alive || state == null || state.Length < 8 || state.Length > 16)
                throw new ArgumentException("Invalid local skill state", nameof(state));
            // shared.setSkillState retains optional prior fields for legacy8/11 snapshots.
            var next = sk == null ? new double?[16] : (double?[])sk.Clone();
            for (int i = 0; i < state.Length; i++)
            {
                if (
                    double.IsNaN(state[i])
                    || double.IsInfinity(state[i])
                    || state[i] < 0
                    || i == 15 && (state[i] > 9007199254740991d || state[i] != Math.Floor(state[i]))
                )
                    throw new ArgumentException("Nonfinite/negative skill state", nameof(state));
                if (
                    i < 8
                    || i >= 8 && i < 11 && state.Length >= 11
                    || i >= 11 && state.Length >= 16
                )
                    next[i] = state[i];
            }
            sk = next;
        }

        public void AcceptSnapshot(
            bool acceptedAlive,
            int flags,
            double respawnSeconds,
            double? ownedTurretSeconds
        )
        {
            if (
                flags < 0
                || double.IsNaN(respawnSeconds)
                || double.IsInfinity(respawnSeconds)
                || respawnSeconds < 0
                || ownedTurretSeconds.HasValue
                    && (
                        double.IsNaN(ownedTurretSeconds.Value)
                        || double.IsInfinity(ownedTurretSeconds.Value)
                        || ownedTurretSeconds.Value < 0
                    )
            )
                throw new ArgumentException("Invalid accepted snapshot");
            if (!acceptedAlive)
            {
                sk = null;
                turret = null;
            } // no carryover to next life
            alive = acceptedAlive;
            RespawnSeconds = alive ? null : respawnSeconds;
            turret = alive ? ownedTurretSeconds : null;
        }

        public void Spawn()
        {
            Reset(hull, true);
        } // sp event: await the next m.sk; don't assert readiness

        public void Destroyed()
        {
            alive = false;
            sk = null;
            turret = null;
            RespawnSeconds = null;
        }

        double? Active(string key)
        {
            if (key == "deploy")
                return turret;
            // Browser onSnap's own-player branch continues BEFORE remote timer booleans.
            // Self cards use accepted m.sk owner timers (and onTur's s.tu), never s.flags.
            if (sk != null)
            {
                int index;
                switch (key)
                {
                    case "flare":
                        index = 3;
                        break;
                    case "repair":
                        index = 4;
                        break;
                    case "dash":
                        index = 5;
                        break;
                    case "overcharge":
                        index = 6;
                        break;
                    case "bulwark":
                        index = 7;
                        break;
                    case "cloak":
                        index = 8;
                        break;
                    case "siege":
                        index = 9;
                        break;
                    case "tether":
                    case "phantom":
                    case "wall":
                    case "shift":
                    case "scan":
                    case "ram":
                    case "recall":
                        index = 11;
                        break;
                    default:
                        index = -1;
                        break; // mines/emp/vent are instantaneous; no persisted effect timer
                }
                if (index >= 0 && sk[index].HasValue)
                {
                    if (sk[index].Value > 0)
                        return sk[index];
                    return 0d;
                }
            }
            return null;
        }

        public Card Get(int slot)
        {
            if (slot < 0 || slot > 2)
                throw new ArgumentOutOfRangeException(nameof(slot));
            if (hull == null)
                return null;
            string key =
                slot == 0 ? "flare"
                : slot == 1 ? "repair"
                : HullSkill[hull];
            Definition spec = Catalog[key];
            if (!alive)
                return new Card(slot, spec, "DESTROYED", null, null);
            double? cd = sk?[slot];
            double? active = Active(key);
            string state =
                active > 0 ? "ACTIVE"
                : cd > 0 ? "COOLDOWN"
                : cd == 0 ? "READY"
                : "UNKNOWN";
            return new Card(slot, spec, state, cd, active);
        }
    }
}
