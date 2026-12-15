using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Each case is emitted after executing the original browser onEvent/renderSB.
// Core sees the identical ordered synthetic info(s) and server dc/bot inputs.
static class OrderChecks
{
    static JObject Info(int id, int team, string name, bool human, int kills) => new JObject {
        ["id"] = id, ["team"] = team, ["name"] = name, ["human"] = human,
        ["alive"] = true, ["k"] = kills, ["a"] = 0, ["d"] = 0, ["c"] = 0
    };
    public static int Run(string path)
    {
        var receipt = JObject.Parse(File.ReadAllText(path));
        if ((bool?)receipt["sourceExecuted"] != true || (bool?)receipt["synthetic"] != true
            || !(receipt["cases"] is JArray cases) || cases.Count != 6)
            throw new Exception("Unrecognized original-browser order oracle");
        int checks = 0;
        foreach (JObject variant in cases)
        {
            string label = (string)variant["label"];
            var info = new JArray { Info(5, 1, "Own", true, 0) };
            foreach (JObject actor in (JArray)variant["actors"])
                info.Add(Info((int)actor["id"], (int)actor["team"], (string)actor["name"],
                    (bool)actor["human"], (int)actor["k"]));
            var state = new CompetitiveMatchState(); state.Reset(3);
            state.Begin(new JObject { ["mode"] = "tdm", ["ships"] = info,
                ["sc"] = new JArray(0, 0), ["time"] = 60, ["cd"] = 0 }, 3, 9, 77, 5);
            var bot = variant["bot"] as JArray;
            if (bot != null && !state.BotActor(bot[0], bot[1], 3, 9, 77))
                throw new Exception("Original bot identity not accepted: " + label);
            var dc = (JArray)variant["dc"];
            if (dc.Count > 0 && !state.RevealDecoys(dc, 3, 9, 77))
                throw new Exception("Original dc identity not accepted: " + label);
            var visible = MatchScoreLayout.Wing(state, 0)
                .Concat(MatchScoreLayout.Wing(state, 1)).Where(row => row.Name == "Mirror").ToArray();
            bool matches = visible.Length == (int)variant["nameCount"]
                && visible.Any(row => row.Kills == 1) == (bool)variant["killOne"]
                && visible.Any(row => row.Kills == 99) == (bool)variant["kill99"];
            if (!matches) throw new Exception("Installed Core differs from source renderSB: " + label);
            checks++;
        }
        return checks;
    }
}
