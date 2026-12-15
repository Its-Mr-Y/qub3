using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class Program
{
    static JObject Profile() => JObject.Parse("{cargo:{scrap:0},vault:{scrap:4},credits:350,tradeSeq:0}");
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Station unknown-result assertion: " + message);
    }
    static void Main()
    {
        var s = new Station();
        s.Negotiate(JObject.Parse("{minor:2,features:['hub-services'],catalogHash:'same'}"), "same");
        s.Accept(new JObject { ["t"] = "welcome", ["prof"] = Profile() });
        var craft = JObject.Parse("{t:'craft',item:'synthetic'}");
        Check(s.TryRequest(craft, true, true, 0, out _), "first craft admitted");
        // A same-pilot profile is not correlated to craft: original Node emits full
        // prof for independent sources and never echoes a craft request identity.
        s.Accept(new JObject { ["t"] = "prof", ["prof"] = Profile() });
        Check(s.PendingRequest && !s.TryRequest(craft, true, true, 1, out _),
            "unrelated full prof cannot admit second unsequenced craft");
        var cg = Profile(); cg["t"] = "cg";
        s.Accept(cg);
        Check(s.PendingRequest && !s.TryRequest(craft, true, true, 2, out _),
            "unrelated same-sequence cg cannot admit second craft");
        Console.WriteLine("PASS installed Station.cs unsequenced craft lane remains held across unrelated prof/cg");
    }
}
