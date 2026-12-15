using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Browser onEvent 'lvl': own ship only -> centerMsg("<Skill> level N", "", 2.5) + sfx('locked').
    public static class MiningLevelBanner
    {
        public const double Seconds = 2.5;
        public static bool TryParse(JArray e, int ownId, out string text)
        {
            text = null;
            if (e == null || e.Count < 4 || (string)e[0] != "lvl") return false;
            if (e[1]?.Type != JTokenType.Integer || (int)e[1] != ownId) return false;
            if (e[2]?.Type != JTokenType.String || e[3]?.Type != JTokenType.Integer) return false;
            string skill = (string)e[2];
            int level = (int)e[3];
            if (skill.Length == 0 || level < 1 || level > 999) return false;
            text = char.ToUpperInvariant(skill[0]) + skill.Substring(1) + " level " + level;
            return true;
        }
    }
}
