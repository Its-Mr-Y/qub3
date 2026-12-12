using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Desktop transport only. Console networking/identity requires platform-specific adapters and approval.
    public static class Clock
    {
        static readonly System.Diagnostics.Stopwatch Watch =
            System.Diagnostics.Stopwatch.StartNew();
        public static long Milliseconds => Watch.ElapsedMilliseconds;
    }

    public sealed class InboundFrame
    {
        public readonly int Generation;
        public readonly JObject Message;

        public InboundFrame(int generation, JObject message)
        {
            Generation = generation;
            Message = message;
        }
    }

    public sealed class Session : IDisposable
    {
        public readonly ConcurrentQueue<InboundFrame> Incoming =
            new ConcurrentQueue<InboundFrame>();
        readonly ConcurrentQueue<string> outgoing = new ConcurrentQueue<string>();
        readonly CancellationTokenSource life = new CancellationTokenSource();
        readonly CookieContainer cookies = new CookieContainer();
        readonly HttpClient http;
        readonly Uri endpoint;
        volatile ClientWebSocket socket;
        public volatile string Status = "Signed out";
        public volatile bool Connected;
        public readonly int RequestedMinor;
        public int Generation;
        public long BytesReceived,
            BytesSent;

        public Session(string address, int nativeMinor = 2)
        {
            if (nativeMinor != 2 && nativeMinor != 3 && nativeMinor != 4 && nativeMinor != 5 && nativeMinor != 6 && nativeMinor != 7 && nativeMinor != 8 && nativeMinor != 9 && nativeMinor != 10 && nativeMinor != 11)
                throw new ArgumentOutOfRangeException(
                    nameof(nativeMinor),
                    "Only explicit native 1.2/1.3/1.4/1.5/1.6/1.7/1.8/1.9/1.10/1.11 are requestable"
                );
            RequestedMinor = nativeMinor;
            endpoint = new Uri(address);
            if (
                !endpoint.IsLoopback
                || !(endpoint.Scheme == "http" || endpoint.Scheme == "https")
                || endpoint.AbsolutePath != "/"
                || !string.IsNullOrEmpty(endpoint.Query)
                || !string.IsNullOrEmpty(endpoint.UserInfo)
            )
                throw new ArgumentException(
                    "This development slice connects only to a loopback HTTP(S) server root."
                );
            http = new HttpClient(
                new HttpClientHandler
                {
                    CookieContainer = cookies,
                    AllowAutoRedirect = false,
                    UseProxy = false,
                }
            )
            {
                Timeout = TimeSpan.FromSeconds(12),
            };
        }

        // One Session owns both the HTTP client and the WebSocket cookie container.
        public AccountApi Accounts => new AccountApi(http, endpoint, life.Token);

        public async Task<AccountResult> SignIn(string user, string password)
        {
            Status = "Signing in";
            try
            {
                var result = await Accounts.Login(user, password);
                await VerifyAccountCookie(result);
                Status = "Signed in";
                return result;
            }
            catch (AccountException e)
            {
                Status = "Sign-in refused (" + e.StatusCode + ")";
                throw;
            }
        }

        public async Task<AccountResult> SignUp(
            string user,
            string password,
            string name,
            string invite
        )
        {
            Status = "Creating account";
            try
            {
                var result = await Accounts.Signup(user, password, name, invite);
                await VerifyAccountCookie(result);
                Status = "Signed in";
                return result;
            }
            catch (AccountException e)
            {
                Status = "Account creation refused (" + e.StatusCode + ")";
                throw;
            }
        }

        async Task VerifyAccountCookie(AccountResult result)
        {
            var current = await Accounts.Me();
            if (current.User != result.User || current.Named != result.Named)
                throw new AccountException(
                    200,
                    "Account cookie was not accepted by the server.",
                    null
                );
        }

        public void Send(JObject value)
        {
            if (!Connected)
                return;
            if (outgoing.Count >= 120)
            {
                Reconnect();
                throw new InvalidOperationException("Outbound queue exceeded preview limit");
            }
            outgoing.Enqueue(value.ToString(Formatting.None));
        }

        public async Task SignOut()
        {
            try
            {
                // A protocol refusal may already have disposed the regular HTTP client.
                // Reuse only this Session's jar, never create a new identity.
                using (
                    var logout = new HttpClient(
                        new HttpClientHandler
                        {
                            CookieContainer = cookies,
                            AllowAutoRedirect = false,
                            UseProxy = false,
                        }
                    )
                    {
                        Timeout = TimeSpan.FromSeconds(12),
                    }
                )
                using (var content = new StringContent("{}", Encoding.UTF8, "application/json"))
                using (
                    var response = await logout.PostAsync(
                        new Uri(endpoint, "api/account/logout"),
                        content
                    )
                )
                {
                    response.EnsureSuccessStatusCode();
                }
            }
            finally
            {
                Dispose();
            }
        }

        public void Reconnect()
        {
            try
            {
                socket?.Abort();
            }
            catch (ObjectDisposedException) { }
        }

        // Unity's SynchronizationContext otherwise schedules every socket/timer continuation on a rendered frame.
        // Keep all transport work off that context; only Game.Pump touches gameplay/presentation on the main thread.
        public Task Run() => Task.Run(RunTransport);

        async Task RunTransport()
        {
            int failures = 0;
            while (!life.IsCancellationRequested)
            {
                ClientWebSocket ws = null;
                try
                {
                    while (outgoing.TryDequeue(out _)) { }
                    ;
                    while (Incoming.TryDequeue(out _)) { }
                    ;
                    Status = "Connecting";
                    ws = new ClientWebSocket();
                    socket = ws;
                    ws.Options.Cookies = cookies;
                    ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
                    using (
                        var deadline = CancellationTokenSource.CreateLinkedTokenSource(life.Token)
                    )
                    {
                        deadline.CancelAfter(TimeSpan.FromSeconds(10));
                        var builder = new UriBuilder(endpoint)
                        {
                            Scheme = endpoint.Scheme == "https" ? "wss" : "ws",
                            Path = "/ws",
                        };
                        await ws.ConnectAsync(builder.Uri, deadline.Token);
                    }
                    int epoch = Interlocked.Increment(ref Generation);
                    Connected = true;
                    Status = "Negotiating";
                    var hello = new JObject
                    {
                        ["t"] = "hello",
                        ["protocol"] = new JObject
                        {
                            ["name"] = "qub3-native",
                            ["major"] = 1,
                            ["minor"] = RequestedMinor,
                        },
                    };
                    await Write(ws, hello.ToString(Formatting.None), life.Token);
                    using (
                        var connection = CancellationTokenSource.CreateLinkedTokenSource(life.Token)
                    )
                    {
                        var reader = Read(ws, epoch, connection.Token);
                        var writer = WriteLoop(ws, connection.Token);
                        await Task.WhenAny(reader, writer);
                        connection.Cancel();
                        ws.Abort();
                        try
                        {
                            await Task.WhenAll(reader, writer);
                        }
                        catch (OperationCanceledException) { }
                        ;
                    }
                    failures = 0;
                }
                catch (Exception e) when (!(e is OutOfMemoryException))
                {
                    if (!life.IsCancellationRequested)
                        Status = "Disconnected (" + e.GetType().Name + ")";
                }
                finally
                {
                    Connected = false;
                    socket = null;
                    ws?.Dispose();
                }
                if (life.IsCancellationRequested)
                    break;
                // Cookie expiration/protocol refusal is handled by Game; it stops retries rather than minting a new pilot.
                try
                {
                    await Task.Delay(
                        Math.Min(8000, 1000 * (1 << Math.Min(failures++, 3))),
                        life.Token
                    );
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        async Task Write(ClientWebSocket ws, string text, CancellationToken token)
        {
            byte[] b = Encoding.UTF8.GetBytes(text);
            await ws.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, token);
            Interlocked.Add(ref BytesSent, b.Length);
        }

        async Task WriteLoop(ClientWebSocket ws, CancellationToken token)
        {
            long last = Clock.Milliseconds;
            while (!token.IsCancellationRequested)
            {
                while (outgoing.TryDequeue(out string text))
                    await Write(ws, text, token);
                if (Clock.Milliseconds - last > 3000)
                {
                    last = Clock.Milliseconds;
                    await Write(
                        ws,
                        new JObject { ["t"] = "ping", ["c"] = last }.ToString(Formatting.None),
                        token
                    );
                }
                await Task.Delay(8, token);
            }
        }

        // An explicit 1.6 request may not silently downgrade to 1.5 or accept
        // a fake fishing flag. The current Game parser still rejects 1.6 until
        // the separately reviewed fishing runtime installs its welcome path.
        internal static bool FishingWelcome(JObject frame)
        {
            var protocol = frame?["protocol"] as JObject;
            var features = protocol?["features"] as JArray;
            if ((string)protocol?["name"] != "qub3-native"
                || protocol["major"]?.Type != JTokenType.Integer
                || protocol["minor"]?.Type != JTokenType.Integer
                || (int)protocol["major"] != 1 || (int)protocol["minor"] != 6
                || features == null) return false;
            foreach (var feature in new[] { "sector-travel", "combat-fire", "skill-requests", "fishing-intent" })
            {
                bool found = false;
                foreach (var token in features)
                    if (token.Type == JTokenType.String && (string)token == feature) found = true;
                if (!found) return false;
            }
            return true;
        }

        // Version7 does not infer mining from a fishing-only welcome or accept downgrade.
        internal static bool MiningWelcome(JObject frame)
        {
            var protocol = frame?["protocol"] as JObject;
            var features = protocol?["features"] as JArray;
            if ((string)protocol?["name"] != "qub3-native"
                || protocol["major"]?.Type != JTokenType.Integer
                || protocol["minor"]?.Type != JTokenType.Integer
                || (int)protocol["major"] != 1 || (int)protocol["minor"] != 7
                || features == null) return false;
            foreach (var feature in new[] { "sector-travel", "combat-fire", "skill-requests",
                "fishing-intent", "mining-intent" })
            {
                bool found = false;
                foreach (var token in features)
                    if (token.Type == JTokenType.String && (string)token == feature) found = true;
                if (!found) return false;
            }
            return true;
        }

        // 1.8 only: actual mining7 and fishing6 plus complete social host capabilities.
        internal static bool SocialWelcome(JObject frame)
        {
            var protocol = frame?["protocol"] as JObject;
            var features = protocol?["features"] as JArray;
            if ((string)protocol?["name"] != "qub3-native"
                || protocol["major"]?.Type != JTokenType.Integer || protocol["minor"]?.Type != JTokenType.Integer
                || (int)protocol["major"] != 1 || (int)protocol["minor"] != 8
                || frame["chatDisabled"]?.Type != JTokenType.Boolean || features == null) return false;
            foreach (string required in new[] { "hub-flight", "account-cookie", "world-chunks", "ack-replay",
                "hub-docking", "hub-services", "sector-travel", "combat-fire", "skill-requests",
                "fishing-intent", "mining-intent", "sector-social" })
            {
                bool present = false;
                foreach (var feature in features)
                    if (feature.Type == JTokenType.String && (string)feature == required) present = true;
                if (!present) return false;
            }
            return true;
        }

        // Exact 1.9 requires the complete prior real host, not just a numeric minor.
        internal static bool CompetitiveWelcome(JObject frame)
        {
            var protocol = frame?["protocol"] as JObject;
            var features = protocol?["features"] as JArray;
            if ((string)protocol?["name"] != "qub3-native"
                || protocol["major"]?.Type != JTokenType.Integer || protocol["minor"]?.Type != JTokenType.Integer
                || (int)protocol["major"] != 1 || ((int)protocol["minor"] < 9 || (int)protocol["minor"] > 11)
                || frame["chatDisabled"]?.Type != JTokenType.Boolean || features == null) return false;
            foreach (string required in new[] { "hub-flight", "account-cookie", "world-chunks", "ack-replay",
                "hub-docking", "hub-services", "sector-travel", "combat-fire", "skill-requests",
                "fishing-intent", "mining-intent", "sector-social", "competitive-match" })
            {
                bool present = false;
                foreach (var feature in features)
                    if (feature.Type == JTokenType.String && (string)feature == required) present = true;
                if (!present) return false;
            }
            return true;
        }

        // Exact 1.10/1.11 inherits complete social8, competitive9, mining7 and fishing6.
        internal static bool SalvageWelcome(JObject frame)
        {
            var protocol = frame?["protocol"] as JObject;
            var features = protocol?["features"] as JArray;
            if ((string)protocol?["name"] != "qub3-native"
                || protocol?["major"]?.Type != JTokenType.Integer
                || protocol?["minor"]?.Type != JTokenType.Integer
                || (int)protocol["major"] != 1 || ((int)protocol["minor"] != 10 && (int)protocol["minor"] != 11)
                || features == null) return false;
            foreach (string feature in new[] { "sector-travel", "combat-fire", "skill-requests",
                "fishing-intent", "mining-intent", "sector-social", "competitive-match", "salvage-intent" })
            {
                bool found = false;
                foreach (JToken token in features)
                    if (token.Type == JTokenType.String && (string)token == feature) found = true;
                if (!found) return false;
            }
            if (frame["chatDisabled"]?.Type != JTokenType.Boolean) return false;
            if ((int)protocol["minor"] == 11)
            {
                bool race = false;
                foreach (var feature in features)
                    if (feature.Type == JTokenType.String && (string)feature == "race-intent") race = true;
                return race;
            }
            return true;
        }

        async Task Read(ClientWebSocket ws, int generation, CancellationToken token)
        {
            byte[] buffer = new byte[16384];
            while (ws.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                using (var message = new MemoryStream())
                {
                    WebSocketReceiveResult r;
                    do
                    {
                        // Application-level heartbeat timeout also bounds a half-open socket/handshake.
                        using (
                            var deadline = CancellationTokenSource.CreateLinkedTokenSource(token)
                        )
                        {
                            deadline.CancelAfter(TimeSpan.FromSeconds(12));
                            r = await ws.ReceiveAsync(
                                new ArraySegment<byte>(buffer),
                                deadline.Token
                            );
                        }
                        if (r.MessageType == WebSocketMessageType.Close)
                            return;
                        if (r.MessageType != WebSocketMessageType.Text)
                            throw new InvalidDataException("Expected JSON text");
                        if (message.Length + r.Count > 262144)
                            throw new InvalidDataException("Protocol frame exceeds 256 KiB");
                        message.Write(buffer, 0, r.Count);
                        Interlocked.Add(ref BytesReceived, r.Count);
                    } while (!r.EndOfMessage);
                    if (Incoming.Count >= 2048)
                        throw new InvalidDataException("Inbound queue exceeded limit");
                    using (
                        var sr = new StreamReader(
                            new MemoryStream(message.ToArray()),
                            Encoding.UTF8
                        )
                    )
                    using (
                        var jr = new JsonTextReader(sr)
                        {
                            MaxDepth = 32,
                            DateParseHandling = DateParseHandling.None,
                        }
                    )
                    {
                        var frame = JObject.Load(jr);
                        if ((RequestedMinor == 6 || RequestedMinor == 8) && (string)frame["t"] == "welcome"
                            && !(RequestedMinor == 6 ? FishingWelcome(frame) : SocialWelcome(frame)))
                        {
                            Status = "Unsupported native 1." + RequestedMinor + " welcome";
                            life.Cancel(); // Stop transport; never hand a downgraded world to Game.
                            return;
                        }
                        if (RequestedMinor == 7 && (string)frame["t"] == "welcome"
                            && !MiningWelcome(frame))
                        {
                            Status = "Unsupported native 1.7 welcome";
                            life.Cancel();
                            return;
                        }
                        if (RequestedMinor >= 9 && (string)frame["t"] == "welcome"
                            && !CompetitiveWelcome(frame))
                        {
                            Status = "Unsupported native 1.9 welcome";
                            life.Cancel();
                            return;
                        }
                        if (RequestedMinor >= 10 && (string)frame["t"] == "welcome"
                            && !SalvageWelcome(frame))
                        {
                            Status = "Unsupported native 1." + RequestedMinor + " welcome";
                            life.Cancel();
                            return;
                        }
                        Incoming.Enqueue(new InboundFrame(generation, frame));
                    }
                }
            }
        }

        public void Dispose()
        {
            life.Cancel();
            Reconnect();
            http.Dispose();
        }
    }
}
