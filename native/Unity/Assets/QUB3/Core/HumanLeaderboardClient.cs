using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Qub3.Native
{
    // Public ladder only; unlike AccountApi this intentionally uses NO Session cookies or
    // credentials. Never redirect to another origin, accept remote URLs or write pilot data.
    public sealed class HumanLeaderboardClient : IDisposable
    {
        readonly object gate = new object();
        readonly HttpClient http;
        CancellationTokenSource pending;
        Uri origin;
        object sessionIdentity;
        int generation, version;
        string publicPid = "";
        bool open, loading, failed, disposed;
        HumanLeaderboardSnapshot latest;
        public HumanLeaderboardClient(HttpMessageHandler testHandler = null)
        {
            http = new HttpClient(testHandler ?? new HttpClientHandler {
                AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
            }, true) { Timeout = Timeout.InfiniteTimeSpan };
        }
        static Uri Validate(Uri root)
        {
            if (root == null || !root.IsAbsoluteUri ||
                (root.Scheme != "https" && !(root.Scheme == "http" && root.IsLoopback)) ||
                root.Host.Length == 0 ||
                root.AbsolutePath != "/" || root.Query.Length != 0 ||
                root.UserInfo.Length != 0 || root.Fragment.Length != 0)
                throw new ArgumentException("Leaderboard requires an approved HTTPS or loopback game origin.");
            return root;
        }
        public sealed class View
        {
            public readonly HumanLeaderboardSnapshot Snapshot;
            public readonly string PublicPid;
            public readonly bool Open, Loading, Failed;
            internal View(HumanLeaderboardSnapshot snapshot, string pid, bool open, bool loading, bool failed)
            { Snapshot = snapshot; PublicPid = pid; Open = open; Loading = loading; Failed = failed; }
        }
        public View Current { get { lock (gate) return new View(latest, publicPid, open, loading, failed); } }
        // Bind on each host frame from its approved endpoint and the CURRENT Session reference.
        // A changed origin, pilot or session discards previous-pilot ranks and invalidates all
        // in-flight responses; same-scope closing/reopening keeps the last good public snapshot.
        public bool Bind(Uri root, string pid, object session, int acceptedGeneration)
        {
            Validate(root);
            if (session == null || acceptedGeneration < 0) throw new ArgumentException("No current session.");
            if (pid != null && pid.Length > 128) throw new ArgumentException("Invalid public pilot id.");
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException(nameof(HumanLeaderboardClient));
                if (origin == root && ReferenceEquals(session, sessionIdentity) && generation == acceptedGeneration
                    && publicPid == (pid ?? "")) return false;
                Invalidate();
                origin = root; sessionIdentity = session; generation = acceptedGeneration;
                publicPid = pid ?? ""; latest = null; failed = false;
                return true;
            }
        }
        void Invalidate()
        {
            version++;
            if (pending != null) pending.Cancel();
            pending = null; loading = false;
        }
        public void Open()
        {
            lock (gate)
            {
                if (disposed) throw new ObjectDisposedException(nameof(HumanLeaderboardClient));
                if (origin == null || sessionIdentity == null) throw new InvalidOperationException("Bind current session first.");
                open = true;
            }
        }
        public void Close()
        {
            lock (gate) { if (disposed) return; Invalidate(); open = false; }
        }
        public Task RefreshAsync()
        {
            Uri url;
            int captured;
            CancellationTokenSource request;
            lock (gate)
            {
                if (disposed || !open || origin == null || loading) return Task.CompletedTask;
                url = new Uri(origin, "api/ladder");
                request = new CancellationTokenSource();
                request.CancelAfter(TimeSpan.FromSeconds(12));
                pending = request; loading = true; failed = false;
                captured = ++version;
            }
            return Fetch(url, request, captured);
        }
        async Task Fetch(Uri url, CancellationTokenSource request, int captured)
        {
            HumanLeaderboardSnapshot parsed = null;
            bool error = false;
            try
            {
                using (var message = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    message.Headers.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true, NoStore = true };
                    using (var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, request.Token).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode || (int)response.StatusCode >= 300)
                            throw new FormatException("Leaderboard unavailable.");
                        using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (var data = new MemoryStream())
                        {
                            var buffer = new byte[8192]; int n;
                            while ((n = await stream.ReadAsync(buffer, 0, buffer.Length, request.Token).ConfigureAwait(false)) > 0)
                            {
                                if (data.Length + n > 1024 * 1024) throw new FormatException("Leaderboard too large.");
                                data.Write(buffer, 0, n);
                            }
                            parsed = HumanLeaderboardSnapshot.Parse(new UTF8Encoding(false, true).GetString(data.ToArray()));
                        }
                    }
                }
            }
            catch (Exception e) when (e is HttpRequestException || e is IOException || e is FormatException
                || e is OperationCanceledException || e is DecoderFallbackException || e is ObjectDisposedException)
            { error = true; }
            finally
            {
                lock (gate)
                {
                    if (!disposed && open && version == captured && ReferenceEquals(request, pending))
                    {
                        if (!error) latest = parsed;
                        failed = error; loading = false; pending = null;
                    }
                }
                request.Dispose();
            }
        }
        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                Invalidate(); open = false; latest = null; sessionIdentity = null; disposed = true;
            }
            http.Dispose();
        }
    }
}
