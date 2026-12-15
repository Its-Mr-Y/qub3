using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
static class P
{
    static int fails;
    static void Ok(bool c, string n) { if (!c) { fails++; Console.WriteLine("FAIL " + n); } else Console.WriteLine("ok " + n); }
    static int Main()
    {
        var s = new CompetitiveMatchState();
        s.Duel(JObject.Parse("{\"t\":\"dueloffer\",\"offer\":{\"id\":\"0123456789abcdef01234567\",\"from\":\"A\",\"to\":\"B\",\"incoming\":true,\"expires\":1000030000},\"msg\":\"hi\"}"));
        Ok(s.Challenge != null && s.Challenge.Incoming && s.Challenge.Expires == 1000030000, "offer expires parsed");
        Ok(s.DuelMessage == "hi" && s.DuelMessageSerial == 1, "duel message captured");
        Ok(DuelPresentation.SecondsLeft(s.Challenge.Expires, 1000000500) == 30, "countdown ceil");
        Ok(DuelPresentation.SecondsLeft(s.Challenge.Expires, 2000000000) == 0, "countdown floor");
        Ok(DuelPresentation.OfferLine(true, "A", "B", 12) == "A challenges you to a duel. Expires in 12 s.", "offer line");
        s.Duel(JObject.Parse("{\"t\":\"dueloffer\",\"offer\":{\"id\":\"0123456789abcdef01234567\",\"from\":\"A\",\"to\":\"B\",\"incoming\":false}}"));
        Ok(s.Challenge.Expires == 0 && DuelPresentation.SecondsLeft(0, 5) == -1, "absent expiry tolerated");
        s.Duel(JObject.Parse("{\"t\":\"dueloffer\",\"offer\":null,\"msg\":\"Challenge declined or cancelled.\"}"));
        Ok(s.Challenge == null && s.DuelMessageSerial == 2, "offer cleared + msg");

        var soc = new NativeSocial(); soc.Negotiate(true, false, "me");
        soc.Accept(JObject.Parse("{\"t\":\"hubpilots\",\"pilots\":[{\"id\":2,\"name\":\"Ann\",\"available\":true},{\"id\":3,\"name\":\"Bob\",\"available\":false}]}"), 0);
        var rows = DuelPresentation.PilotRows(soc.HubPilots, false, false);
        Ok(rows.Count == 2 && rows[0].Enabled && rows[0].Label == "Challenge" && !rows[1].Enabled && rows[1].Label == "Busy", "hubpilots rows");
        Ok(!DuelPresentation.PilotRows(soc.HubPilots, true, false)[0].Enabled && !DuelPresentation.PilotRows(soc.HubPilots, false, true)[0].Enabled, "disabled with offer/queue");

        Ok(DuelPresentation.IsSocialNote("Party invite sent to X.") && DuelPresentation.IsSocialNote("No party with that code.")
            && DuelPresentation.IsSocialNote("Your party leader starts matches.")
            && DuelPresentation.IsSocialNote("Everyone in the party has to be out of matches first.")
            && !DuelPresentation.IsSocialNote("Dock on the Hub ring to use station services."), "social note filter");
        Ok(DuelPresentation.SanitizeCallsign("  Ab<c>d!  ") == "Abcd" && DuelPresentation.SanitizeCallsign("!!!") == null
            && DuelPresentation.SanitizeCallsign("12345678901234567890").Length == 16, "callsign sanitize");
        Ok(DuelPresentation.SoloLine(JObject.Parse("{\"solo\":{\"rating\":1100,\"w\":2,\"l\":1,\"d\":0}}")) == "1100 1v1 rating · 2W 1L 0D · separate from team rating", "solo line");
        Ok(DuelPresentation.SoloLine(new JObject()).StartsWith("1000 1v1"), "solo default");
        Console.WriteLine(fails == 0 ? "PASS" : "FAILED"); return fails;
    }
}
