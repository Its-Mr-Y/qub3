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

    public sealed partial class Session : IDisposable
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
        public volatile bool UnsupportedClient;
        // Link health for the connection overlay (presentation only; never gates gameplay).
        public volatile int PingMs = -1;
        public volatile int ReconnectAttempt;
        public long DroppedAtMs, NextRetryAtMs;
        public volatile string RefusalNotice = "";
        public bool Stopped => life.IsCancellationRequested;
        // The server's typed envelope is a compatibility hint, not an account verdict.
        // Never classify arbitrary refusal text, a close frame or a sign-in error.
        public static bool UnsupportedClientRefusal(JObject frame) =>
            (string)frame?["t"] == "refused" && (string)frame["kind"] == "protocol";
        public readonly int RequestedMinor;
        // 1.13 ship-trial offer: only an ordinary 1.12 client offers it. A 1.12 server answers
        // minor 12 without ship-trial, so every existing exact-1.12 check keeps working.
        public readonly bool OfferTrial;
        bool forceCorrelationForSmoke;
        internal void EnableCorrelationForSmoke() => forceCorrelationForSmoke = true;
        // station-correlation capability: offered by every ordinary 1.12 session (no minor bump),
        // or when explicit local station/collection smoke opts in.
        public bool OfferCorrelation => RequestedMinor == 12 || forceCorrelationForSmoke;
        public int HelloMinor => OfferTrial ? 13 : RequestedMinor;
        // Only ordinary sessions offer the market. Lower-minor station smokes still ask
        // for correlation alone. Keep the final capability in its original position.
        internal static JArray StationCapabilities(int minor) => minor >= 12
            ? new JArray("pilot-style", "hub-market", "station-correlation") : new JArray("station-correlation");
        public int Generation;
        public long BytesReceived,
            BytesSent;
        readonly object reconnectLock = new object();
        CancellationTokenSource attemptCts;
        volatile bool reconnectRequested;

        public Session(string address, int nativeMinor = 2, bool offerTrial = false)
        {
            if (nativeMinor != 2 && nativeMinor != 3 && nativeMinor != 4 && nativeMinor != 5 && nativeMinor != 6 && nativeMinor != 7 && nativeMinor != 8 && nativeMinor != 9 && nativeMinor != 10 && nativeMinor != 11 && nativeMinor != 12)
                throw new ArgumentOutOfRangeException(
                    nameof(nativeMinor),
                    "Only explicit native 1.2/1.3/1.4/1.5/1.6/1.7/1.8/1.9/1.10/1.11/1.12 are requestable"
                );
            RequestedMinor = nativeMinor;
            OfferTrial = offerTrial && nativeMinor == 12;
            endpoint = ServerEndpoint.Parse(address);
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



        public void Reconnect()
        {
            CancellationTokenSource active;
            lock (reconnectLock)
            {
                reconnectRequested = true;
                active = attemptCts;
            }
            try { active?.Cancel(); }
            catch (ObjectDisposedException) { }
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
                CancellationTokenSource attempt = null;
                ClientWebSocket ws = null;
                long openedAt = 0;
                try
                {
                    lock (reconnectLock)
                    {
                        if (reconnectRequested)
                        {
                            reconnectRequested = false;
                            failures = 0;
                        }
                        attempt = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
                        attemptCts = attempt;
                    }
                    NextRetryAtMs = 0;
                    while (outgoing.TryDequeue(out _)) { }
                    ;
                    while (Incoming.TryDequeue(out _)) { }
                    ;
                    Status = "Connecting";
                    ws = new ClientWebSocket();
                    socket = ws;
                    // Unity's Mono CookieContainer omits Secure cookies for a wss:// URI, so the socket
                    // would arrive signed out. Ask the same jar with the equivalent HTTP(S) URI.
                    string cookie = cookies.GetCookieHeader(new Uri(endpoint, "ws"));
                    if (cookie.Length != 0)
                        ws.Options.SetRequestHeader("Cookie", cookie);
                    ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
                    using (
                        var deadline = CancellationTokenSource.CreateLinkedTokenSource(attempt.Token)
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
                    openedAt = Clock.Milliseconds;
                    ReconnectAttempt = 0;
                    DroppedAtMs = 0;
                    PingMs = -1;
                    Status = "Negotiating";
                    var hello = new JObject
                    {
                        ["t"] = "hello",
                        ["workshopSeq"] = true,
                        ["clientVersion"] = "v33.4",
                        ["protocol"] = new JObject
                        {
                            ["name"] = "qub3-native",
                            ["major"] = 1,
                            ["minor"] = HelloMinor,
                        },
                    };
                    var capabilities = OfferCorrelation ? Session.StationCapabilities(HelloMinor) : new JArray();
                    capabilities.Add("greenhouse");
                    if (HelloMinor >= 3) capabilities.Add("greenhouse-orbit");
                    ((JObject)hello["protocol"])["capabilities"] = capabilities;
                    await SteamHello.WaitReady(attempt.Token);
                    SteamHello.Apply(hello); // optional Steam ticket; guest when no provider
                    await Write(ws, hello.ToString(Formatting.None), attempt.Token);
                    using (
                        var connection = CancellationTokenSource.CreateLinkedTokenSource(attempt.Token)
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
                    // A socket that dies right after opening must keep backing off.
                    if (Clock.Milliseconds - openedAt > 5000) failures = 0;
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
                    lock (reconnectLock)
                    {
                        if (ReferenceEquals(attemptCts, attempt))
                            attemptCts = null;
                    }
                    attempt?.Dispose();
                }
                if (life.IsCancellationRequested)
                    break;
                // Cookie expiration/protocol refusal is handled by Game; it stops retries rather than minting a new pilot.
                CancellationTokenSource delayCts = null;
                try
                {
                    bool immediate = false;
                    lock (reconnectLock)
                    {
                        if (reconnectRequested)
                        {
                            reconnectRequested = false;
                            failures = 0;
                            immediate = true;
                        }
                        else
                        {
                            delayCts = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
                            attemptCts = delayCts;
                        }
                    }
                    if (immediate) continue;
                    int delay = Math.Min(8000, 1000 * (1 << Math.Min(failures++, 3)));
                    if (DroppedAtMs == 0) DroppedAtMs = Clock.Milliseconds;
                    ReconnectAttempt = failures;
                    NextRetryAtMs = Clock.Milliseconds + delay;
                    await Task.Delay(delay, delayCts.Token);
                }
                catch (OperationCanceledException)
                {
                    if (life.IsCancellationRequested) break;
                    lock (reconnectLock)
                    {
                        reconnectRequested = false;
                        failures = 0;
                    }
                }
                finally
                {
                    lock (reconnectLock)
                    {
                        if (ReferenceEquals(attemptCts, delayCts))
                            attemptCts = null;
                    }
                    delayCts?.Dispose();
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
                || (int)protocol["major"] != 1 || ((int)protocol["minor"] < 9 || (int)protocol["minor"] > 12)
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
                || (int)protocol["major"] != 1 || ((int)protocol["minor"] != 10 && (int)protocol["minor"] != 11 && (int)protocol["minor"] != 12)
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
            if ((int)protocol["minor"] >= 11)
            {
                bool race = false;
                foreach (var feature in features)
                    if (feature.Type == JTokenType.String && (string)feature == "race-intent") race = true;
                return race;
            }
            return true;
        }

        // 1.12 is an exact additive welcome: real social8, matches9, salvage10,
        // race11 and tutorial12, not a tutorial-only version-number permission.
        internal static bool TutorialWelcome(JObject frame)
        {
            var p = frame?["protocol"] as JObject;
            if ((string)frame?["t"] != "welcome" || (int?)p?["minor"] != 12
                || !CompetitiveWelcome(frame) || !SalvageWelcome(frame)) return false;
            var features = p["features"] as JArray;
            bool tutorial = false;
            foreach (var feature in features)
            {
                if (feature.Type != JTokenType.String) return false;
                // A leftover market token was not an admitted, uniquely paired suffix.
                if ((string)feature == "hub-market" || (string)feature == "pilot-style") return false;
                if ((string)feature == "tutorial-intent") tutorial = true;
            }
            return tutorial;
        }

        // A 1.13 welcome (12 plus the final ship-trial feature) is reduced to the exact 1.12 shape the
        // rest of the client validates, with the admission carried as a local "trialAdmitted" marker.
        // Any server-supplied marker is discarded first; an inconsistent 1.13 welcome is left intact
        // so Game rejects it.
        internal static void NormalizeTrialWelcome(JObject frame, bool offered)
        {
            if (frame == null || (string)frame["t"] != "welcome") return;
            frame.Remove("trialAdmitted");
            var p = frame["protocol"] as JObject;
            var features = p?["features"] as JArray;
            if (!offered || features == null || p["minor"]?.Type != JTokenType.Integer
                || (int)p["minor"] != 13) return;
            JToken trial = null;
            foreach (var feature in features)
                if (feature.Type == JTokenType.String && (string)feature == "ship-trial") trial = feature;
            if (trial == null) return;
            trial.Remove();
            p["minor"] = 12;
            frame["trialAdmitted"] = true;
        }

        // Strip only negotiated suffixes, before trial normalization. Never infer a
        // market from an unsolicited marker, duplicate, or uncorrelated capability.
        internal static void NormalizeCorrelationWelcome(JObject frame, bool offered)
        {
            if (frame?["t"]?.Type != JTokenType.String || (string)frame["t"] != "welcome") return;
            frame.Remove("correlationAdmitted");
            frame.Remove("marketAdmitted");
            frame.Remove("pilotAdmitted");
            var p = frame["protocol"] as JObject;
            if (!offered || !(p?["features"] is JArray features) || features.Count == 0
                || features.Last.Type != JTokenType.String || (string)features.Last != "station-correlation") return;
            // Only a unique, ordered suffix is an admission. Both features are
            // optional: retained servers may echo the market or correlation alone.
            int end = features.Count - 1;
            bool Take(string id)
            {
                if (end == 0 || features[end - 1].Type != JTokenType.String || (string)features[end - 1] != id)
                    return false;
                end--;
                return true;
            }
            bool market = Take("hub-market"), pilot = Take("pilot-style");
            if ((market || pilot) && (p["minor"]?.Type != JTokenType.Integer
                || !int.TryParse(p["minor"].ToString(), out int minor) || (minor != 12 && minor != 13))) return;
            for (int i = 0; i < end; i++)
                if (features[i].Type != JTokenType.String || (string)features[i] == "station-correlation"
                    || (string)features[i] == "hub-market" || (string)features[i] == "pilot-style") return;
            while (features.Count > end) features.Last.Remove();
            frame["correlationAdmitted"] = true;
            if (market) frame["marketAdmitted"] = true;
            if (pilot) frame["pilotAdmitted"] = true;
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
                        // Only an explicit typed protocol refusal, never arbitrary server
                        // text, can identify a server/client compatibility mismatch.
                        if (UnsupportedClientRefusal(frame)) UnsupportedClient = true;
                        NetLinkPresentation.Observe(frame, this);
                        if ((string)frame["t"] == "welcome") SteamHello.Record(frame["steam"]);
                        // Normalize the optional gate capability before the exact-shape welcome checks.
                        if ((string)frame["t"] == "welcome")
                        {
                            frame.Remove("gardenAdmitted");
                            frame.Remove("gateOrbitAdmitted");
                            var features = frame["protocol"]?["features"] as JArray;
                            if (features != null)
                                for (int i = features.Count - 1; i >= 0; i--)
                                {
                                    if (features[i].Type != JTokenType.String) continue;
                                    string id = (string)features[i];
                                    if (id != "greenhouse" && id != "greenhouse-orbit") continue;
                                    features.RemoveAt(i);
                                    if (id == "greenhouse") frame["gardenAdmitted"] = true;
                                    if (id == "greenhouse-orbit" && HelloMinor >= 3) frame["gateOrbitAdmitted"] = true;
                                }
                        }
                        NormalizeCorrelationWelcome(frame, OfferCorrelation);
                        NormalizeTrialWelcome(frame, OfferTrial);
                        if ((RequestedMinor == 6 || RequestedMinor == 8) && (string)frame["t"] == "welcome"
                            && !(RequestedMinor == 6 ? FishingWelcome(frame) : SocialWelcome(frame)))
                        {
                            UnsupportedClient = true;
                            Status = "Unsupported native 1." + RequestedMinor + " welcome";
                            life.Cancel(); // Stop transport; never hand a downgraded world to Game.
                            return;
                        }
                        if (RequestedMinor == 7 && (string)frame["t"] == "welcome"
                            && !MiningWelcome(frame))
                        {
                            UnsupportedClient = true;
                            Status = "Unsupported native 1.7 welcome";
                            life.Cancel();
                            return;
                        }
                        if (RequestedMinor >= 9 && (string)frame["t"] == "welcome"
                            && !CompetitiveWelcome(frame))
                        {
                            UnsupportedClient = true;
                            Status = "Unsupported native 1.9 welcome";
                            life.Cancel();
                            return;
                        }
                        if (RequestedMinor >= 10 && (string)frame["t"] == "welcome"
                            && !SalvageWelcome(frame))
                        {
                            UnsupportedClient = true;
                            Status = "Unsupported native 1." + RequestedMinor + " welcome";
                            life.Cancel();
                            return;
                        }
                        if (RequestedMinor == 12 && (string)frame["t"] == "welcome"
                            && !TutorialWelcome(frame))
                        {
                            UnsupportedClient = true;
                            Status = "Unsupported native 1.12 welcome";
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
