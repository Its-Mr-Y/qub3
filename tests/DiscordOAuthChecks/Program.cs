using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Real loopback HTTP through the desktop implementation, fake game API, no Discord credentials.
static class Checks
{
    static readonly string Ticket = new string('A', 43), State = new string('B', 43);
    static readonly string Challenge = new string('C', 43), Proof = new string('D', 43);
    const string ReturnUrl = "http://127.0.0.1:43821/discord/callback";

    static void Check(bool value)
    {
        if (!value) throw new Exception("OAuth contract failed");
    }

    sealed class Mock : HttpMessageHandler
    {
        public bool Linked;
        public int Completed;
        public string ActiveState = State;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
        {
            Check(message.Method == HttpMethod.Post && message.RequestUri.GetLeftPart(UriPartial.Authority) == "https://qub3.dev");
            var body = JObject.Parse(await message.Content.ReadAsStringAsync());
            object output;
            switch (message.RequestUri.AbsolutePath)
            {
                case "/api/account/discord/start":
                    Check(body.Count == 0);
                    ActiveState = Guid.NewGuid().ToString("N") + "freshstate0";
                    output = new { state = ActiveState, ticket = Ticket, challenge = Challenge };
                    break;
                case "/api/account/discord/finish":
                    Check(body.Count == 3 && (string)body["ticket"] == Ticket && (string)body["state"] == ActiveState
                        && (string)body["code"] == "approved");
                    output = new { proof = Proof, linked = Linked, handle = "verified.pilot" };
                    break;
                case "/api/account/discord":
                    Check((string)body["proof"] == Proof && (string)body["action"] == (Linked ? "login" : "link"));
                    Check(Linked ? body.Count == 2 : body.Count == 4 && (string)body["user"] == "pilot"
                        && (string)body["pass"] == "local-password");
                    output = new { account = new { user = "pilot", named = true }, ok = true };
                    Completed++;
                    break;
                default: throw new Exception("Unexpected route");
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JObject.FromObject(output).ToString()) };
        }
    }

    static async Task Browser(string url, bool deny, string state, string abandonedState = null)
    {
        var parsed = new Uri(url);
        Check(parsed.GetLeftPart(UriPartial.Path) == "https://discord.com/oauth2/authorize");
        var values = parsed.Query.Substring(1).Split('&').Select(s => s.Split('='))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        Check(values["client_id"] == "1582802308234743961" && values["scope"] == "identify"
            && values["response_type"] == "code" && values["redirect_uri"] == ReturnUrl
            && values["state"] == state && values["code_challenge_method"] == "S256"
            && values["code_challenge"] == Challenge && !url.Contains(Ticket));
        using var local = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
        using var incorrect = await local.GetAsync(ReturnUrl + "?code=fake&state=wrong");
        Check(incorrect.StatusCode == HttpStatusCode.BadRequest);
        if (abandonedState != null)
        {
            using var stale = await local.GetAsync(ReturnUrl + "?code=approved&state=" + abandonedState);
            Check(stale.StatusCode == HttpStatusCode.BadRequest);
        }
        using var valid = await local.GetAsync(ReturnUrl + "?state=" + state + (deny ? "&error=access_denied" : "&code=approved"));
        Check(valid.IsSuccessStatusCode && valid.Headers.CacheControl.NoStore);
        var html = await valid.Content.ReadAsStringAsync();
        Check(!html.Contains(state) && !html.Contains("approved"));
    }

    public static async Task Main()
    {
        string head = "GET /discord/callback?code=a&state=b HTTP/1.1\r\nHost: 127.0.0.1:43821";
        Check(DiscordOAuth.ParseRedirect(head, "b") == "a");
        foreach (var bad in new[] { head.Replace("127.0.0.1", "example.org"), head.Replace("GET", "POST"),
            head.Replace("state=b", "state=b&state=c"), head + "\r\nHost: evil", head.Replace("callback", "elsewhere") })
            Check(DiscordOAuth.ParseRedirect(bad, "b") == null);
        var handler = new Mock();
        using var http = new HttpClient(handler);
        using var guard = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var api = new AccountApi(http, new Uri(ServerEndpoint.OfficialServer), guard.Token);
        foreach (bool linked in new[] { false, true })
        {
            handler.Linked = linked;
            Task visit = null;
            var approval = await DiscordOAuth.Authorize(http, url => visit = Browser(url, false, handler.ActiveState), guard.Token, CancellationToken.None);
            await visit;
            Check(approval.Linked == linked && approval.Handle == "verified.pilot");
            var pilot = await api.CompleteDiscord(approval.Proof, approval.Linked, "pilot", "local-password");
            Check(pilot.User == "pilot");
        }
        Task denied = null;
        try
        {
            await DiscordOAuth.Authorize(http, url => denied = Browser(url, true, handler.ActiveState), guard.Token, CancellationToken.None);
            throw new Exception("Denied OAuth accepted");
        }
        catch (OperationCanceledException) { await denied; }
        using var cancel = new CancellationTokenSource();
        try
        {
            await DiscordOAuth.Authorize(http, _ => cancel.Cancel(), guard.Token, cancel.Token);
            throw new Exception("Cancelled OAuth accepted");
        }
        catch (OperationCanceledException) { Check(cancel.IsCancellationRequested); }
        string abandonedState = handler.ActiveState;
        Task retried = null;
        var fresh = await DiscordOAuth.Authorize(http,
            url => retried = Browser(url, false, handler.ActiveState, abandonedState), guard.Token, CancellationToken.None);
        await retried;
        Check(handler.ActiveState != abandonedState && handler.Completed == 2);
        var returned = await api.CompleteDiscord(fresh.Proof, fresh.Linked, "pilot", "local-password");
        Check(returned.User == "pilot" && !guard.IsCancellationRequested && handler.Completed == 3);
        Console.WriteLine("PASS Discord loopback, browser request, bad state, first link, repeat sign-in, rejection, cancellation and retry rejecting the abandoned callback");
    }
}
