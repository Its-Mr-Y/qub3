using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Program
{
    static int checks;
    static void Check(bool yes, string label)
    {
        ++checks;
        if (!yes) throw new Exception(label);
    }
    static void Main()
    {
        var ordinary = new[] { "QUB3.exe" };
        var smoke = new[] { "QUB3.exe", "--native-tutorial-smoke" };
        var overrideArgs = new[] { "QUB3.exe", "--native-server", "https://manual.example/" };
        Check(ServerEndpoint.LaunchAddress(ordinary, null, "") == "", "first launch has no server; no implicit fixture or production default");
        Check(ServerEndpoint.LaunchAddress(ordinary, null, null) == null, "null setting has no server");
        Check(ServerEndpoint.LaunchAddress(ordinary, null, "https://saved.example/") == "https://saved.example/", "saved address only");
        Check(ServerEndpoint.LaunchAddress(ordinary, "https://environment.example/", "https://saved.example/") == "https://environment.example/", "explicit environment overrides saved");
        Check(ServerEndpoint.LaunchAddress(overrideArgs, "https://environment.example/", "https://saved.example/") == "https://manual.example/", "argument overrides environment and saved");
        Check(ServerEndpoint.LaunchAddress(new[] { "QUB3.exe", "--native-server" }, null, "https://saved.example/") == "", "missing argument never falls back to saved server");
        Check(ServerEndpoint.LaunchAddress(smoke, null, null) == ServerEndpoint.LocalFixture, "explicit smoke retains local fixture");
        Check(ServerEndpoint.LaunchAddress(smoke, "https://remote.example/", null) == "https://remote.example/"
            && !ServerEndpoint.AutomationAllowed(smoke, "https://remote.example/"), "remote smoke cannot bypass local-only gate");
        foreach (var invalid in new[] { "http://example.invalid/", "http://192.168.0.4/", "ws://localhost/", "wss://example.invalid/", "https://u:pw@example.invalid/", "https://example.invalid/path", "https://example.invalid/#fragment", "https://example.invalid/?q=1" })
        {
            bool refused = false;
            try { ServerEndpoint.Parse(invalid); } catch (ArgumentException) { refused = true; }
            Check(refused, "no account/socket admission for " + invalid);
        }
        using (var remote = new Session("https://example.invalid/", 12))
            Check(remote.RequestedMinor == 12, "https selected without contacting it");
        Check(!ServerEndpoint.AutomationAllowed(smoke, "http://localhost/other"), "local fixture path rejected");
        Check(ServerEndpoint.AutomationAllowed(smoke, "http://127.0.0.1:18080/"), "local fixture root permitted");
        Check(Session.UnsupportedClientRefusal(JObject.Parse("{\"t\":\"refused\",\"kind\":\"protocol\",\"msg\":\"unsupported\"}")), "typed protocol refusal classified");
        Check(!Session.UnsupportedClientRefusal(JObject.Parse("{\"t\":\"refused\",\"msg\":\"protocol unsupported\"}")), "message words not evidence of protocol refusal");
        Check(!Session.UnsupportedClientRefusal(JObject.Parse("{\"t\":\"refused\",\"kind\":\"account\"}")), "account refusal not protocol refusal");
        Check(!Session.UnsupportedClientRefusal(null), "null frame not protocol refusal");
        Console.WriteLine("PASS server-choice source checks: " + checks + " assertions; no network, player, account or Editor");
    }
}
