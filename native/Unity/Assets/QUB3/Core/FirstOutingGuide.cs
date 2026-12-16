using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // _partB.js firstOuting/renderJourney/journeyHUD. Presentation only: never writes profile,
    // claims a lesson, grants an item, or interprets absent server data as an empty inventory.
    public static class FirstOutingGuide
    {
        public sealed class Card
        {
            public string Title, Text, Tab, Destination;
            public bool Done;
            public Card(string title, string text, string tab = null, string destination = null, bool done = false)
            { Title = title; Text = text; Tab = tab; Destination = destination; Done = done; }
        }
        static readonly HashSet<string> Species = new HashSet<string>(StringComparer.Ordinal) {
            "haven_crumbpod", "haven_pillowfin", "haven_buttonwhorl", "haven_peachskip", "haven_lintbell", "haven_teacrest",
            "haven_mittenray", "haven_nubbock", "haven_lanternloaf", "haven_apronwing", "haven_velvetknuckle", "haven_porchback",
            "drift_rivetgill", "drift_crookmantle", "drift_sootspindle", "drift_latchling", "drift_tarnishsail", "drift_shimgrazer",
            "drift_gasketcoil", "drift_offsetdrum", "drift_chimneyfrond", "drift_mottlefork", "drift_pleatstalker", "drift_keelwander",
            "rim_hushkite", "rim_rednotch", "rim_veilcomb", "rim_siltprism", "rim_palesocket", "rim_foldmorrow",
            "rim_needlechoir", "rim_umberscreen", "rim_hollowbead", "rim_stillcairn", "rim_vesperglass", "rim_farwake"
        };
        static bool Rig(string key) => key == "rig1" || key == "rig2" || key == "rig3" || key == "rig4" || key == "rig5";
        static bool Amount(JObject o, string key, out long n)
        {
            n = 0;
            if (o == null) return false;
            JToken token = o[key];
            if (token == null) return true; // Full source inventory: omitted key is empty, not an absent inventory.
            if (token.Type != JTokenType.Integer) return false;
            return long.TryParse(token.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)
                && n >= 0 && n <= 9007199254740991L;
        }
        static bool Inventories(JObject cargo, JObject vault)
        {
            foreach (var obj in new[] { cargo, vault })
                foreach (var pair in obj.Properties())
                    if (!Amount(obj, pair.Name, out _)) return false;
            return true;
        }
        static bool Fish(JObject flog, out bool seen)
        {
            seen = false;
            if (flog == null) return false;
            foreach (var pair in flog.Properties())
            {
                if (pair.Value.Type != JTokenType.Integer || !long.TryParse(pair.Value.ToString(),
                    NumberStyles.Integer, CultureInfo.InvariantCulture, out long count) || count < 0) return false;
                if (Species.Contains(pair.Name) && count > 0) seen = true;
            }
            return true;
        }
        static bool Project(JObject obj, out bool done, out string selected, out JObject count)
        {
            done = false; selected = null; count = null;
            if (obj == null || obj["done"]?.Type != JTokenType.Boolean) return false;
            done = (bool)obj["done"];
            var sel = obj["selected"];
            if (sel == null || sel.Type == JTokenType.Null) { selected = null; return true; }
            if (sel.Type != JTokenType.String) return false;
            selected = (string)sel;
            if (selected != "collector" && selected != "salvager" && selected != "arena") return false;
            count = obj["count"] as JObject;
            return count != null;
        }
        static Card Pinned(string key, JObject count)
        {
            string title, text;
            string[] needs; int[] limits;
            switch (key)
            {
                case "collector":
                    title = "Haven collector"; text = "Craft and fit a tool, then bring 3 fish home to the Hub station.";
                    needs = new[] { "crafted", "fitted", "fish" }; limits = new[] { 1, 1, 3 }; break;
                case "salvager":
                    title = "Drift expedition"; text = "Extract loot from 2 hacks in the Drift and unload 8 salvage materials at the Hub.";
                    needs = new[] { "hacks", "salvage" }; limits = new[] { 2, 8 }; break;
                default:
                    title = "Arena regular"; text = "Finish 2 team matches. Each needs 60 seconds of active flight and 200 damage or a capture. Trials and duels do not count.";
                    needs = new[] { "arena" }; limits = new[] { 2 }; break;
            }
            string[] readout = new string[needs.Length];
            for (int i = 0; i < needs.Length; i++)
            {
                if (!Amount(count, needs[i], out long n)) return null;
                readout[i] = Math.Min(limits[i], n).ToString(CultureInfo.InvariantCulture) + "/" + limits[i];
            }
            return new Card(title, text + " " + string.Join(" · ", readout));
        }
        // Only a detached, accepted Station.Profile is used. A partial/malformed field returns
        // unknown (null); caller must not show a fabricated zero-progress objective.
        public static Card From(JObject profile, string sector, string throttleKey = "W", string boostKey = "Shift", string toolKey = "T")
        {
            if (profile == null || (sector != "hub" && sector != "haven" && sector != "drift" && sector != "rim")) return null;
            if (!Project(profile["project"] as JObject, out bool projectDone, out string selected, out JObject count)) return null;
            if (!projectDone && selected != null) return Pinned(selected, count);
            var cargo = profile["cargo"] as JObject; var vault = profile["vault"] as JObject;
            var fit = profile["fit"] as JObject; var flog = profile["flog"] as JObject;
            if (cargo == null || vault == null || fit == null || !Fish(flog, out bool seen) || !Inventories(cargo, vault)) return null;
            // pubProf sends fit.tool even when null. A missing tool is not a known empty slot.
            if (!fit.TryGetValue("tool", out JToken tool) || (tool.Type != JTokenType.Null && tool.Type != JTokenType.String)) return null;
            string equipped = tool.Type == JTokenType.String ? (string)tool : null;
            if (seen) return !projectDone
                ? new Card("Earn your first ship license", "Open Your first ship license below. Pin a project, try a flight style, and earn your choice of Interceptor or Frigate.", done: true)
                : new Card("Choose your next outing", "Haven is safe for mining. Solara Belt is Lv 1–10. The Drift has pirates, and Black Rim has open PvP. Cargo drops on death, fitted modules stay.", done: true);
            // Do not re-trigger the starter route arrow once the pilot has leveled up or already gained mining XP.
            int pilotLv = profile["level"]?.Type == JTokenType.Integer ? profile["level"].Value<int>() : 1;
            long mineXp = profile["skills"] is JObject skObj && skObj["mine"]?.Type == JTokenType.Integer ? skObj["mine"].Value<long>() : 0;
            if (pilotLv >= 2 || mineXp > 0) return null;
            if (Rig(equipped)) return new Card("Catch your first space fish", sector == "haven"
                ? "Use " + toolKey + " for tools. Cast into a gas cloud, release fire, then reverse or strafe until the line is taut. Keep towing for bites. Click on a bite; hold to reel, release before strain turns red."
                : "Follow the green Haven route around the station to the gate. In tool mode, cast and tow your hook through a gas cloud. A stationary hook gets no bites.", destination: "haven");
            foreach (var pair in vault.Properties())
                if (Rig(pair.Name) && pair.Value.Value<long>() != 0)
                    return new Card("Fit your fishing rig", "Dock at the Hub, open Workshop → Equip and select your Fishing Rig in the Tool slot.", "equip");
            if (!Amount(vault, "plate", out long plate) || !Amount(vault, "ferrite", out long stored)
                || !Amount(cargo, "ferrite", out long carried)) return null;
            if (plate >= 2) return new Card("Build your first fishing rig", "Dock at the Hub and open Workshop → Craft. Use 2 Ferrite plates to make your Fishing Rig.", "craft");
            long platesNeeded = 2 - plate;
            if (stored >= platesNeeded * 5) return new Card("Refine your first plates",
                "Once docked at the Hub, refine " + (platesNeeded * 5) + " Ferrite into " + platesNeeded + " plate" + (platesNeeded == 1 ? "" : "s") + ", then craft a Fishing Rig.", "refine");
            // JS numeric addition is safe for source inventories; use a non-overflow comparison.
            if (carried >= 10 - Math.Min(10, stored) - Math.Min(10, plate * 5))
                return new Card("Bring your ore home", (sector == "hub" ? "" : "Take the gate to the Hub. ")
                    + "Approach anywhere above the Hub ring. Level your ship, lower the gear and slow below 12 m/s. Cargo unloads once secured.");
            return new Card("Your first outing: 10 Ferrite", sector == "haven"
                ? "Mine a gray asteroid in tool mode. " + Math.Min(10, carried + stored + plate * 5)
                    + "/10 Ferrite collected. Your first fishing rig needs just 10 ore."
                : "Press " + throttleKey + " to throttle up. Follow the green Haven route around the station; " + boostKey
                    + " boosts without limit in the Hub. Mine 10 Ferrite in Haven, then return to build your fishing rig.", destination: "haven");
        }
        // Integration gate on the actual Game, not a caller-supplied profile or an arbitrary
        // public ship. Only the accepted live own-life/world and station snapshot can advise.
        public static Card Current(Game game, string throttleKey = "W", string boostKey = "Shift", string toolKey = "T")
        {
            if (game == null || !game.Welcomed || !game.Playing || game.Fatal || !game.Session.Connected
                || game.Generation != game.Session.Generation || !game.LocalAlive
                || !game.World.Ready || game.MatchMid < 0 || !game.Station.Supported
                || !game.Ships.TryGetValue(game.You, out var own)
                || own.ScopeGeneration != game.Generation || own.ScopeWorldEpoch != game.WorldEpoch
                || own.ScopeMid != game.MatchMid || own.ScopeSpawn != game.Predictor.Spawn)
                return null;
            return From(game.Station.GuideProfile, game.Sector, throttleKey, boostKey, toolKey);
        }
        public static bool? TutorialDone(JObject profile) => profile?["tutDone"]?.Type == JTokenType.Boolean ? (bool?)profile["tutDone"] : null;
        public static bool? TutorialOffer(JObject profile) => profile?["tutOffer"]?.Type == JTokenType.Boolean ? (bool?)profile["tutOffer"] : null;
        public static bool? Named(JObject profile) => profile?["named"]?.Type == JTokenType.Boolean ? (bool?)profile["named"] : null;
        // Original journeyHUD: sectors with PVE hide the card unless a project is pinned.
        public static bool Visible(Card card, JObject profile, string sector, bool flightVisible, bool fishing, bool racing, bool cockpit)
        {
            if (card == null || card.Done || !flightVisible || fishing || racing || cockpit) return false;
            if (sector == "hub" || sector == "haven") return true;
            return (sector == "drift" || sector == "rim") && (profile?["project"] as JObject)?["selected"]?.Type == JTokenType.String;
        }
    }
}
