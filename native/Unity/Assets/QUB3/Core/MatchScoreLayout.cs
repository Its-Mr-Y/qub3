using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Text-only composition of received competitive facts. No timer tick, scoring,
    // reward, rank or result is ever computed here.
    public static class MatchScoreLayout
    {
        public static string Objective(CompetitiveMatchState state)
        {
            if (state == null || !state.Goal.HasValue) return null;
            string prefix = state.Trial != null ? "SHIP TRIAL · "
                : state.Mode == "solo" ? "RANKED 1v1 · "
                : state.Mode == "duel" ? "HUB DUEL · " : "";
            string kind = state.Practice == true
                ? state.Skirmish == true ? "unranked skirmish · " : "practice · " : "";
            return prefix + kind + "first to " + state.Goal.Value;
        }
        public static IEnumerable<CompetitiveMatchState.LiveRow> Wing(CompetitiveMatchState state, int team)
        {
            if (state?.LiveRows == null) return Enumerable.Empty<CompetitiveMatchState.LiveRow>();
            // LINQ OrderByDescending is stable, like browser Array.sort on equal kills.
            // Source renderSB's findIndex sees the full wing array, even rows
            // later hidden by a team-scoped dc. Deduplicate by admitted order
            // BEFORE excluding revealed decoys and before sorting by kills.
            return state.LiveRows.Where(row => row.Team == team)
                .GroupBy(row => row.Name, StringComparer.Ordinal)
                .Select(group => group.First())
                .Where(row => !state.RevealedDecoy(row.Id))
                .OrderByDescending(row => row.Kills);
        }
        // Original renderSB: HULLS[lo.hull].name.split(' ').pop(), then the
        // two weapon types and shield type. No fitted item, team or reward guess.
        // A missing accepted loadout/catalog entry stays unknown, not a fake fit.
        public static string Loadout(JObject loadout, JObject catalog)
        {
            if (loadout == null || catalog == null) return null;
            string Get(string key) => loadout[key]?.Type == JTokenType.String ? (string)loadout[key] : null;
            string hull = Get("hull"), first = Get("wep"), second = Get("wep2"), shield = Get("shd");
            if (hull == null || first == null || second == null || shield == null) return null;
            var hulls = catalog["HULLS"] as JObject;
            var weapons = catalog["WEAPONS"] as JObject;
            var shields = catalog["SHIELDS"] as JObject;
            string Exact(JObject group, string key, string field)
            {
                var value = (group?[key] as JObject)?[field];
                return value?.Type == JTokenType.String ? (string)value : null;
            }
            string name = Exact(hulls, hull, "name");
            string a = Exact(weapons, first, "type");
            string b = Exact(weapons, second, "type");
            string c = Exact(shields, shield, "type");
            if (name == null || a == null || b == null || c == null) return null;
            return name.Substring(name.LastIndexOf(' ') + 1) + " · " + a + "/" + b + " · " + c + " shield";
        }
        // Can display while dead and awaiting a server respawn, as browser
        // hudDOM can; never show after leave/end, overlay, focus loss, stale
        // generation/MID/epoch or unnegotiated capability.
        public static bool CanShowHeld(CompetitiveMatchState state, int generation, int sessionGeneration,
            long epoch, int mid, string sector, bool competitive, bool connected, bool playing,
            bool worldReady, bool presentationReady, bool focused, bool overlay, bool held) =>
            held && state != null && competitive && connected && playing && worldReady
            && presentationReady && focused && !overlay && !state.Leaving
            && generation == sessionGeneration && state.Mode == sector
            && CompetitiveMatchState.Arena(sector) && state.Current(generation, epoch, mid);
        public static string Pilot(CompetitiveMatchState.LiveRow row, bool dom) =>
            (row.Own ? "> " : "") + row.Name + (row.Human ? " · pilot" : " · AI")
            + (row.Alive ? "" : " · down")
            + "  K " + row.Kills + "  A " + row.Assists + "  D " + row.Deaths
            + (dom ? "  Caps " + row.Captures : "");
    }
}
