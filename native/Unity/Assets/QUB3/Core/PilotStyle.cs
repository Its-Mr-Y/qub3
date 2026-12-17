using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Six bounded atlas indices, not a player-supplied asset name. Keep aligned with
    // server.js: species / face / feature / tone / suit or chassis / accent.
    public static class PilotStyle
    {
        public const string DefaultLook = "000023";
        public const string Starter = "crumbpod";
        public const string None = "none";

        public static bool Valid(string look)
        {
            if (look == null || look.Length != 6) return false;
            for (int i = 0; i < look.Length; i++)
                if (look[i] < '0' || look[i] > (i < 3 ? '2' : '5')) return false;
            return true;
        }

        static string Text(JToken t) => t?.Type == JTokenType.String ? (string)t : null;

        public static string Look(JObject profile)
        {
            string look = Text(profile?["pilotLook"]);
            return Valid(look) ? look : DefaultLook;
        }

        // Never infer confirmation from the fallback appearance, starter or name.
        public static bool Confirmed(JObject profile) =>
            profile?["pilotConfirmed"]?.Type == JTokenType.Boolean && (bool)profile["pilotConfirmed"]
            && Valid(Text(profile["pilotLook"]));

        public static bool Owns(JObject profile, string id)
        {
            if (profile == null) return false;
            if (id == Starter) return true;
            if (id != "whale" && id != "hub" && id != "hula") return false;
            if (profile["dashboardOwned"] is JArray grants)
                foreach (var grant in grants)
                    if (Text(grant) == id) return true;
            return false;
        }

        public static string Equipped(JObject profile, string hull)
        {
            if (profile == null || string.IsNullOrEmpty(hull)) return None;
            var byHull = profile["dashboardByHull"] as JObject;
            string id = Text(byHull?[hull]);
            return id == None || Owns(profile, id) ? id : Starter;
        }

        // Whitelist the two wire shapes. Never reflect arbitrary UI fields such as
        // a grant list, account id, confirmation flag or client-supplied cid.
        internal static JObject Command(JObject profile, JObject request, string op)
        {
            if (op == "setPilot")
            {
                string look = Text(request["look"]);
                if (!Valid(look)) return null;
                return new JObject { ["t"] = op, ["look"] = look };
            }
            string hull = Text(request["hull"]), id = Text(request["id"]);
            if (string.IsNullOrEmpty(hull) || hull.Length > 32 || !(profile?["lo"] is JObject lo)
                || hull != Text(lo["hull"]) || (id != None && !Owns(profile, id))) return null;
            if (profile["owned"] is JObject owned && owned["hull"] is JArray hulls)
                foreach (var key in hulls)
                    if (Text(key) == hull) return new JObject { ["t"] = op, ["hull"] = hull, ["id"] = id };
            return null;
        }
    }
}
