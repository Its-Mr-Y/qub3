using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Net2Checks
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }
    static int Main()
    {
        var s = new Session("https://example.invalid/");
        // pong -> ping
        NetLinkPresentation.Observe(JObject.Parse("{\"t\":\"pong\",\"c\":" + Clock.Milliseconds + "}"), s);
        Check(s.PingMs >= 0 && s.PingMs < 1000, "pong sets ping");
        Check(NetLinkPresentation.PingText(42) == "ping 42 ms" && NetLinkPresentation.PingText(-1) == "", "ping text");
        Check(NetLinkPresentation.PingGrade(50) == 0 && NetLinkPresentation.PingGrade(150) == 1 && NetLinkPresentation.PingGrade(500) == 2, "grades");
        // refusals
        var dup = JObject.Parse("{\"t\":\"refused\",\"msg\":\"You signed in from another window or computer, so this one was closed.\",\"ban\":null}");
        NetLinkPresentation.Observe(dup, s);
        Check(s.RefusalNotice.StartsWith("You signed in from another window"), "duplicate login notice");
        var ban = JObject.Parse("{\"t\":\"refused\",\"msg\":\"secret reason\",\"ban\":{\"reason\":\"secret reason\",\"until\":1800000000000}}");
        string bn = NetLinkPresentation.RefusalNotice(ban);
        Check(bn.Contains("banned until") && bn.Contains("2027") && !bn.Contains("secret"), "ban hides reason: " + bn);
        var perm = JObject.Parse("{\"t\":\"refused\",\"msg\":\"x\",\"ban\":{\"reason\":\"r\",\"until\":0}}");
        Check(!NetLinkPresentation.RefusalNotice(perm).Contains("until"), "permanent ban");
        Check(NetLinkPresentation.RefusalNotice(JObject.Parse("{\"t\":\"refused\",\"kind\":\"protocol\",\"msg\":\"m\"}")).Contains("protocol"), "protocol");
        Check(NetLinkPresentation.RefusalNotice(JObject.Parse("{\"t\":\"refused\"}")) == "The server refused this connection.", "empty msg");
        Check(NetLinkPresentation.RefusalNotice(JObject.Parse("{\"t\":\"refused\",\"msg\":\"" + new string('a', 500) + "\"}")).Length == 200, "bounded");
        Check(NetLinkPresentation.RefusalNotice(JObject.Parse("{\"t\":\"welcome\"}")) == "", "non-refusal");
        // reconnect text
        NetLinkPresentation.Reconnecting(2, 10000, 8000, 12500, out var h, out var d);
        Check(h.Contains("RECONNECTING") && d.StartsWith("Retrying in 3 s") && d.Contains("attempt 2") && !d.Contains("saved"), "retry text: " + d);
        NetLinkPresentation.Reconnecting(5, 40000, 8000, 41000, out h, out d);
        Check(d.Contains("restarting") && d.Contains("maintenance"), "long outage hint");
        Console.WriteLine(fails == 0 ? "Net2Checks OK" : "Net2Checks FAILED " + fails);
        return fails == 0 ? 0 : 1;
    }
}
