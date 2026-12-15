using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class P
{
    static int fail;
    static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }
    static int Main()
    {
        string hex = new string('a', 64);
        var h0 = new JObject { ["t"] = "hello" };
        SteamHello.Apply(h0, null);
        Ok(h0["steam"] == null, "no provider -> no steam key");
        var h1 = new JObject { ["t"] = "hello" };
        SteamHello.Apply(h1, () => new SteamIdentity { Ticket = hex, Name = "Pilot" });
        Ok((string)h1["steam"]?["ticket"] == hex && (string)h1["steam"]["name"] == "Pilot", "provider -> steam {ticket,name}");
        var h2 = new JObject();
        SteamHello.Apply(h2, () => null);
        Ok(h2["steam"] == null, "provider null -> guest");
        SteamHello.Apply(h2, () => new SteamIdentity { Ticket = "zz" + hex });
        Ok(h2["steam"] == null, "non-hex/short ticket rejected");
        SteamHello.Apply(h2, () => throw new InvalidOperationException());
        Ok(h2["steam"] == null, "throwing provider -> guest, no exception");

        var s = new NativeSteam();
        bool init = s.TryInit();
        Ok(!init || s.Available, "TryInit returns without throwing (DLL " + (init ? "present" : "absent: " + s.Error) + ")");
        if (!init) { Ok(!s.Available && s.TakeIdentity() == null, "absent -> unavailable, no identity"); s.Pump(); s.SetPresence("x"); }
        s.Shutdown();
        Ok(true, "pump/presence/shutdown safe when unavailable");

        Ok(SteamHello.Presence(true, "hub") == "Hanging out at the Hub", "presence hub");
        Ok(SteamHello.Presence(true, "rim") == "Risking it all in Black Rim", "presence rim");
        Ok(SteamHello.Presence(false, "hub") == "In the hangar", "presence menu");
        Ok(SteamHello.Presence(true, "tut") == "Tutorial", "presence tutorial");
        Ok(SteamHello.Presence(true, "solo", false) == "Ranked \u00b7 Ranked 1v1", "presence ranked");
        Ok(SteamHello.Presence(true, "tdm", true) == "Practice \u00b7 Team Deathmatch", "presence practice");
        Ok(SteamHello.Presence(true, "dom") == null, "presence arena kind unknown -> unchanged");

        SteamHello.ClientUnavailable = true;
        SteamHello.Record(null);
        Ok(SteamHello.LastStatus == "Steam not running, flying as a guest", "status not running");
        SteamHello.ClientUnavailable = false;
        SteamHello.Record(null);
        Ok(SteamHello.LastStatus == null, "status cleared");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        SteamHello.WaitReady(default).GetAwaiter().GetResult();
        Ok(sw.ElapsedMilliseconds < 40, "no Steam -> hello not delayed");
        int polls = 0;
        SteamHello.Pending = () => ++polls < 3;
        SteamHello.WaitReady(default).GetAwaiter().GetResult();
        Ok(polls == 3, "hello waits until the ticket arrives");
        SteamHello.Pending = () => true;
        sw.Restart();
        SteamHello.WaitReady(default, 150).GetAwaiter().GetResult();
        Ok(sw.ElapsedMilliseconds >= 100 && sw.ElapsedMilliseconds < 2000, "ticket wait times out");
        SteamHello.Pending = null;
        Ok(SteamHello.StatusLine(JObject.Parse("{\"ok\":true,\"name\":\"Ann\"}")) == "Steam: Ann", "status ok");
        Ok(SteamHello.StatusLine(JObject.Parse("{\"ok\":true,\"name\":\"\"}")) == "Steam: signed in", "status ok no name");
        Ok(SteamHello.StatusLine(JObject.Parse("{\"ok\":false,\"err\":\"x\"}")) == "Steam sign-in failed, flying as a guest", "status failed");
        Ok(SteamHello.StatusLine(JValue.CreateNull()) == null && SteamHello.StatusLine(null) == null, "status none");
        Ok(!new NativeSteam().OverlayActive, "overlay inactive by default");
        Console.WriteLine(fail == 0 ? "ALL PASS" : fail + " FAILED");
        return fail;
    }
}
