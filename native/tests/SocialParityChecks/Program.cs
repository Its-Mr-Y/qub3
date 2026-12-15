using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
static class P
{
    static int fails;
    static void Ok(bool c, string n) { if (!c) { fails++; Console.WriteLine("FAIL " + n); } else Console.WriteLine("ok " + n); }
    static int Main()
    {
        var s = new NativeSocial();
        s.Negotiate(true, false, "me");
        s.Accept(JObject.Parse("{\"t\":\"pinv\",\"from\":\"Ann\",\"code\":\"ABCDE\"}"), 10);
        Ok(s.InvitationCode == "ABCDE" && s.Lines.Count == 1 && s.Lines[0].System, "pinv adds system line");
        Ok(Math.Abs(s.InvitationSecondsLeft(15) - 15) < 1e-6, "invite seconds left");
        s.Expire(31);
        Ok(s.InvitationCode == null && s.Lines.Count == 0, "expiry clears invite and lines");
        s.AddSystem("hello", 0);
        for (int i = 0; i < 12; i++) s.AddSystem("x" + i, 0);
        Ok(s.Lines.Count == 8, "line cap 8");
        Ok(NativeSocial.HullLabel("heavy_cruiser") == "Heavy Cruiser", "hull label");
        s.Accept(JObject.Parse("{\"t\":\"chat\",\"from\":\"Bob\",\"id\":3,\"msg\":\"hi\"}"), 0);
        Ok(!s.Lines[s.Lines.Count - 1].System && s.Lines[s.Lines.Count - 1].From == "Bob", "chat line not system");
        Console.WriteLine(fails == 0 ? "PASS" : "FAILED"); return fails;
    }
}
