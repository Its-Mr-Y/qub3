namespace Qub3.Native
{
    // Separate file: needs match types that connection-only checks do not compile.
    public static partial class SteamHello
    {
        // Rich presence text ("status" key), or null to leave it unchanged. Ported from _client.js startMatch() and
        // show('menu'). practice is null until the arena state has said which kind of match this is.
        public static string Presence(bool inGame, string sector, bool? practice = null)
        {
            if (!inGame) return "In the hangar";
            if (sector == "tut") return "Tutorial";
            if (CompetitiveMatchState.Arena(sector))
                return practice == null ? null
                    : (practice.Value ? "Practice" : "Ranked") + " \u00b7 " + (ArenaPresentation.ModeName(sector) ?? "Match");
            return SectorNotices.Presence(sector);
        }
    }
}
