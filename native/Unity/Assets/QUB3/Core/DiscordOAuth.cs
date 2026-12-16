using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // This proof is bound to one sign-in or link. It never goes in PlayerPrefs,
    // the launcher, arguments, browser URLs or the remembered-session store.
    public sealed class DiscordAuthorization
    {
        public string Handle { get; }
        public bool Linked { get; }
        internal string Proof { get; }
        internal DiscordAuthorization(string handle, bool linked, string proof)
        {
            Handle = handle;
            Linked = linked;
            Proof = proof;
        }
    }

    public sealed partial class Session
    {
        public Task<DiscordAuthorization> AuthorizeDiscord(Action<string> openBrowser, CancellationToken cancel)
        {
            if (endpoint.AbsoluteUri != ServerEndpoint.OfficialServer)
                throw new InvalidOperationException("Discord requires the official server.");
            return DiscordOAuth.Authorize(http, openBrowser, life.Token, cancel);
        }

        public async Task<AccountResult> CompleteDiscordSignIn(DiscordAuthorization authorization, string user, string pass)
        {
            Status = "Checking Discord sign-in";
            var result = await Accounts.CompleteDiscord(authorization.Proof, authorization.Linked, user, pass);
            await VerifyAccountCookie(result);
            Status = "Signed in";
            return result;
        }
    }

    internal static class DiscordOAuth
    {
        internal const int Port = 43821;
        const string Callback = "/discord/callback";
        const string Authority = "127.0.0.1:43821";
        const string Redirect = "http://" + Authority + Callback;
        const string ClientId = "1582573579428434043";

        static string Token(JObject packet, string property)
        {
            var item = packet[property];
            if (item?.Type != JTokenType.String || !Regex.IsMatch((string)item, @"\A[A-Za-z0-9_-]{43}\z"))
                throw new InvalidDataException("Invalid authorization response.");
            return (string)item;
        }

        static async Task<JObject> Post(HttpClient http, string path, JObject data, CancellationToken cancel)
        {
            var endpoint = ServerEndpoint.OfficialServer + "api/account/discord/" + path;
            using (var body = new StringContent(data.ToString(Formatting.None), Encoding.UTF8, "application/json"))
            using (var response = await http.PostAsync(endpoint, body, cancel).ConfigureAwait(false))
            {
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new AccountException((int)response.StatusCode, "Discord sign-in unavailable.", null);
                var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (json.Length > 4096) throw new InvalidDataException("Invalid authorization response.");
                try { return JObject.Parse(json); }
                catch (JsonException) { throw new InvalidDataException("Invalid authorization response."); }
            }
        }

        internal static async Task<DiscordAuthorization> Authorize(HttpClient http, Action<string> openBrowser,
            CancellationToken lifetime, CancellationToken cancel)
        {
            using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3)))
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancel, timeout.Token))
            {
                var ct = stop.Token;
                var server = new TcpListener(IPAddress.Loopback, Port);
                try
                {
                    ct.ThrowIfCancellationRequested();
                    server.ExclusiveAddressUse = true;
                    server.Start(8);
                    // Keep the caller's context so Unity can open the system browser.
                    var start = await Post(http, "start", new JObject(), ct);
                    var state = Token(start, "state");
                    var ticket = Token(start, "ticket");
                    var challenge = Token(start, "challenge");
                    ct.ThrowIfCancellationRequested();
                    openBrowser("https://discord.com/oauth2/authorize?response_type=code&client_id=" + ClientId
                        + "&redirect_uri=" + Uri.EscapeDataString(Redirect) + "&scope=identify&prompt=consent"
                        + "&code_challenge_method=S256&code_challenge=" + challenge + "&state=" + state);
                    string code;
                    using (ct.Register(server.Stop))
                        code = await WaitForRedirect(server, state, ct);
                    server.Stop();
                    ct.ThrowIfCancellationRequested();
                    var approval = await Post(http, "finish", new JObject {
                        ["ticket"] = ticket, ["state"] = state, ["code"] = code,
                    }, ct);
                    ct.ThrowIfCancellationRequested();
                    if (approval["linked"]?.Type != JTokenType.Boolean || approval["handle"]?.Type != JTokenType.String
                        || !Regex.IsMatch((string)approval["handle"], @"\A[a-z0-9_.]{2,32}\z"))
                        throw new InvalidDataException("Invalid authorization response.");
                    return new DiscordAuthorization((string)approval["handle"], (bool)approval["linked"],
                        Token(approval, "proof"));
                }
                catch (Exception) when (ct.IsCancellationRequested)
                {
                    if (timeout.IsCancellationRequested) throw new TimeoutException("Discord approval timed out.");
                    throw new OperationCanceledException(ct);
                }
                finally { server.Stop(); }
            }
        }

        // Accept the one registered HTTP redirect only. Requests without the
        // matching state (including browser probes) can never end the attempt.
        internal static string ParseRedirect(string header, string state)
        {
            var lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None);
            var request = lines[0].Split(' ');
            if (request.Length != 3 || request[0] != "GET" || request[2] != "HTTP/1.1"
                || !request[1].StartsWith(Callback + "?", StringComparison.Ordinal)) return null;
            int hosts = 0;
            foreach (var line in lines)
                if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                {
                    if (line.Substring(5).Trim() != Authority) return null;
                    hosts++;
                }
            if (hosts != 1) return null;
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string pair in request[1].Substring(Callback.Length + 1).Split('&'))
            {
                var parts = pair.Split(new[] { '=' }, 2);
                if (parts.Length != 2 || fields.ContainsKey(parts[0])) return null;
                fields[parts[0]] = Uri.UnescapeDataString(parts[1]);
            }
            if (!fields.TryGetValue("state", out var returned) || state != returned) return null;
            if (fields.ContainsKey("error")) return "";
            return fields.TryGetValue("code", out var code) && Regex.IsMatch(code, @"\A[A-Za-z0-9_.~+-]{1,512}\z")
                ? code : null;
        }

        static async Task<string> WaitForRedirect(TcpListener server, string state, CancellationToken ct)
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                using (var client = await server.AcceptTcpClientAsync().ConfigureAwait(false))
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct))
                using (deadline.Token.Register(client.Close))
                {
                    deadline.CancelAfter(2500);
                    string result = null;
                    try
                    {
                        var stream = client.GetStream();
                        byte[] buffer = new byte[8192];
                        int used = 0;
                        while (used < buffer.Length)
                        {
                            int count = await stream.ReadAsync(buffer, used, buffer.Length - used, deadline.Token)
                                .ConfigureAwait(false);
                            if (count == 0) break;
                            used += count;
                            string raw = Encoding.ASCII.GetString(buffer, 0, used);
                            int end = raw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (end < 0) continue;
                            result = ParseRedirect(raw.Substring(0, end), state);
                            string message = result == null ? "Invalid QUB3 request."
                                : result.Length == 0 ? "Discord sign-in cancelled. Return to QUB3."
                                : "Discord approval received. Return to QUB3 to finish signing in.";
                            var body = "<!doctype html><html lang=en><meta charset=utf-8><title>QUB3</title>"
                                + "<meta name=viewport content='width=device-width,initial-scale=1'>"
                                + "<style>body{background:#0a1221;color:#e5faff;font:18px system-ui;padding:12vh 9vw}"
                                + "h1{color:#6ddfe7;letter-spacing:.12em}</style><h1>QUB3</h1><p>" + message + "</p></html>";
                            var reply = Encoding.ASCII.GetBytes("HTTP/1.1 " + (result == null ? "400 Bad Request" : "200 OK")
                                + "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store"
                                + "\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'"
                                + "\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\nContent-Length: " + body.Length + "\r\n\r\n" + body);
                            await stream.WriteAsync(reply, 0, reply.Length, deadline.Token).ConfigureAwait(false);
                            break;
                        }
                    }
                    catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException
                        || e is OperationCanceledException || e is UriFormatException) { }
                    ct.ThrowIfCancellationRequested();
                    if (result == "") throw new OperationCanceledException("Discord sign-in cancelled.");
                    if (result != null) return result;
                }
            }
        }
    }
}
