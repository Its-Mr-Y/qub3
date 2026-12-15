using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
static class Checks
{
    static int Main()
    {
        int bad = 0;
        if (!MiningLevelBanner.TryParse(JArray.Parse("[\"lvl\",7,\"mining\",12]"), 7, out var t) || t != "Mining level 12") { Console.WriteLine("own " + t); bad++; }
        if (MiningLevelBanner.TryParse(JArray.Parse("[\"lvl\",8,\"mining\",12]"), 7, out _)) { Console.WriteLine("other ship"); bad++; }
        if (MiningLevelBanner.TryParse(JArray.Parse("[\"lvl\",7,\"mining\"]"), 7, out _)) { Console.WriteLine("short"); bad++; }
        if (MiningLevelBanner.TryParse(JArray.Parse("[\"lvl\",7,\"\",3]"), 7, out _)) { Console.WriteLine("empty skill"); bad++; }
        if (MiningLevelBanner.TryParse(JArray.Parse("[\"vx\",7,\"mining\",3]"), 7, out _)) { Console.WriteLine("wrong kind"); bad++; }
        Console.WriteLine(bad == 0 ? "OK" : "FAIL " + bad);
        return bad;
    }
}
