using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Ports _partB.js renderLoadout (pre-match "inspect both wings" screen) and the
    // party/lobby text rules of _partB.js netStatus/lobbyStatus. Pure text/number
    // composition of accepted facts; never sends or decides anything.
    public static class MatchLoadoutPreview
    {
        public const int CountdownBoundary = 3; // shared.js COUNTDOWN
        static readonly string[] Dt = { "l", "k", "x" };
        static readonly string[] DtName = { "Laser", "Kinetic", "Explosive" };

        // Loadout screen shows while the server countdown is above COUNTDOWN (cd is ceil'd in state).
        public static bool LoadoutPhase(int countdown) => countdown > CountdownBoundary;
        // Centre numeral "Launching" for 0 < cd <= COUNTDOWN.
        public static bool NumeralPhase(int countdown) => countdown > 0 && countdown <= CountdownBoundary;

        public static string Title(CompetitiveMatchState m) =>
            m.Trial != null ? "Ship trial · " + m.Trial
            : (ArenaPresentation.ModeName(m.Mode) ?? "Team Deathmatch")
              + (m.Practice == true && m.Mode != "duel" ? " · Practice" : "");

        public static string LaunchLine(int countdown) => "Launching in " + Math.Max(0, countdown - CountdownBoundary) + " s";

        // Browser table row: name [AI], hull last word, weapon types, shield type.
        public static string Wing(string name, bool human, JObject loadout, JObject catalog)
        {
            string fit = MatchScoreLayout.Loadout(loadout, catalog);
            return name + (human ? "" : " [AI]") + (fit == null ? "" : "   " + fit);
        }

        // Enemy damage mix: sum over enemy weapons of w.mix[d] * w.dmg / w.rof.
        public static double[] Mix(IEnumerable<JObject> enemyLoadouts, JObject catalog)
        {
            var mix = new double[3];
            var weapons = catalog?["WEAPONS"] as JObject;
            if (weapons == null || enemyLoadouts == null) return mix;
            foreach (var lo in enemyLoadouts)
                foreach (var key in new[] { "wep", "wep2" })
                {
                    var w = weapons[(string)lo?[key] ?? ""] as JObject;
                    if (w == null) continue;
                    double dmg = (double?)w["dmg"] ?? 0, rof = (double?)w["rof"] ?? 0;
                    if (rof <= 0) continue;
                    for (int i = 0; i < 3; i++) mix[i] += ((double?)w["mix"]?[Dt[i]] ?? 0) * dmg / rof;
                }
            return mix;
        }

        // shared.js bestShield: first (strictly lowest) weighted unresisted damage; default adaptive.
        public static string BestShield(double[] mix, JObject catalog)
        {
            string best = "adaptive"; double bv = 1e9;
            if (catalog?["SHIELDS"] is JObject shields)
                foreach (var p in shields.Properties())
                {
                    double v = 0;
                    for (int i = 0; i < 3; i++) v += mix[i] * (1 - ((double?)p.Value["res"]?[Dt[i]] ?? 0));
                    if (v < bv - 1e-9) { bv = v; best = p.Name; }
                }
            return best;
        }

        public static string Firepower(double[] mix, JObject catalog, JToken ownedShields)
        {
            double tot = mix[0] + mix[1] + mix[2]; if (tot <= 0) tot = 1;
            var parts = new List<string>();
            for (int i = 0; i < 3; i++)
                parts.Add(DtName[i] + " " + Math.Round(mix[i] / tot * 100, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture) + "%");
            string best = BestShield(mix, catalog);
            string name = (string)catalog?["SHIELDS"]?[best]?["name"] ?? best;
            bool owned = false;
            if (ownedShields is JArray arr) foreach (var s in arr) if ((string)s == best) owned = true;
            return "Enemy firepower: " + string.Join(" · ", parts) + ". Best counter: " + name + (owned ? "" : " (locked)") + ".";
        }

        // ---- party / lobby rules (client-side gating; the server is still authoritative) ----
        public static bool Follower(int partyMembers, bool leader) => partyMembers > 1 && !leader;
        public static bool SoloBlocked(int partyMembers) => partyMembers > 1;
        public static string PartyNote(int partyMembers, bool leader) =>
            Follower(partyMembers, leader) ? "Your party leader starts matches."
            : partyMembers > 1 ? "Party leader · the whole party queues together and everyone must be out of matches. 1v1 is disabled in a party." : null;
        public static string LobbyMessage(string queueMode, int count, int? seconds)
        {
            if (queueMode == "solo") return "Waiting for a human opponent · no bots or countdown";
            return count + " pilots · launching in " + (seconds?.ToString(CultureInfo.InvariantCulture) ?? "…")
                + " s. Rating needs 2 humans per team; otherwise an unranked skirmish.";
        }
    }
}
