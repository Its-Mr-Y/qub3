using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Program
{
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); Console.WriteLine("ok " + why); }
    static JArray Row(params object[] extra)
    {
        var a = new JArray(); for (int i = 0; i < 14; i++) a.Add(0); foreach (var e in extra) a.Add(JToken.FromObject(e)); return a;
    }
    static void Main()
    {
        Check(Game.ReadRemoteThrottle(Row(0.5)) == 0.5, "valid 0.5");
        Check(Game.ReadRemoteThrottle(Row(0)) == 0, "valid 0");
        Check(Game.ReadRemoteThrottle(Row(1)) == 1, "valid integer 1");
        Check(Game.ReadRemoteThrottle(Row()) == null, "missing");
        Check(Game.ReadRemoteThrottle(Row(double.NaN)) == null, "NaN");
        Check(Game.ReadRemoteThrottle(Row(double.PositiveInfinity)) == null, "Infinity");
        Check(Game.ReadRemoteThrottle(Row(1.5)) == null, "above range");
        Check(Game.ReadRemoteThrottle(Row(-0.1)) == null, "below range");
        Check(Game.ReadRemoteThrottle(Row("0.5")) == null, "string");
        Check(Game.ReadRemoteThrottle(Row(JValue.CreateNull())) == null, "null");
        Check(Game.ReadRemoteThrottle(null) == null, "null row");
    }
}
