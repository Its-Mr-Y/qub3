// Edit-mode synthetic connection and recorded-shape ingress. Never opens a socket.
using Newtonsoft.Json.Linq;
using Qub3.Native;

namespace Qub3.UnityClient.Editor
{
    internal static class EditorRemoteFixture
    {
        public static Session Session()
        {
            var session = new Session("http://127.0.0.1:18092", 4);
            session.Connected = true; // Explicit offline connection scaffold, not live authentication.
            return session;
        }

        public static JObject Info(int id, int team, string name, JObject loadout, V3 position, string npc = null)
        {
            // This controlled fixture is stationary: zero V is declared, not inferred from missing wire data.
            return new JObject
            {
                ["id"] = id, ["team"] = team, ["name"] = name, ["npc"] = npc,
                ["alive"] = true, ["sp"] = 1,
                ["p"] = new JArray(position.X, position.Y, position.Z), ["v"] = new JArray(0, 0, 0),
                ["q"] = new JArray(0, 0, 0, 1), ["thr"] = 0,
                ["lo"] = loadout.DeepClone(),
                ["st"] = new JObject { ["hp"] = 100, ["sh"] = 0, ["visualHp"] = 100 },
            };
        }

        public static Game Admit(Session session, World world, JArray infos, int you = 41)
        {
            var game = new Game(session);
            game.Pump(1); // Establish the real session generation before admitting match/info.
            game.Accept(new JObject
            {
                ["t"] = "welcome", ["pid"] = "editor-fixture", ["prof"] = new JObject { ["callsign"] = "Editor" },
                ["gardenAdmitted"] = true,
                ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = 4,
                    ["features"] = new JArray("hub-docking", "sector-travel", "combat-fire") },
            }, 1);
            game.Accept(new JObject
            {
                ["t"] = "match", ["mid"] = 20261212, ["mode"] = world.Sector, ["sector"] = world.Sector,
                ["you"] = you, ["ships"] = infos,
                ["nativeFlight"] = new JObject
                {
                    ["speed"] = 80, ["turn"] = 1, ["radius"] = 3, ["hub"] = world.Sector == "hub",
                    ["boosting"] = false, ["free"] = 0,
                    ["handling"] = new JObject { ["turn"] = 1, ["brake"] = 1 },
                },
            }, 1);
            // The geometry fixture assembled its actual World beforehand; it intentionally has no nw stream.
            game.World = world;
            game.Predictor.World = world;
            game.Playing = true; // Deliberate ready/playing scaffold, not an m reconciliation or auth claim.
            Snapshot(game, 2, true);
            return game;
        }

        public static void Snapshot(Game game, double seconds, bool localAlive, bool remote43Alive = true)
        {
            var rows = new JArray();
            foreach (int id in new[] { 41, 42, 43 })
            {
                var p = game.Ships[id].Samples[0].P;
                rows.Add(new JArray(id, p.X, p.Y, p.Z, 0, 0, 0, 1,
                    0, 0, 0, 100, 0, id == 41 ? (localAlive ? 1 : 0) : (id == 43 && !remote43Alive ? 0 : 1),
                    0, 0, 0, 0, 0, 0, 0, 0));
            }
            // All rows have typed flags, explicit numeric ts and controlled stationary 3-axis V.
            game.Accept(new JObject { ["t"] = "s", ["ts"] = seconds * 1000, ["s"] = rows }, seconds);
        }
    }
}
