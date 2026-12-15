using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Unity-free Steam sign-in pieces ported from public/_client.js (hello.steam, welcome.steam line, presence).
    public sealed class SteamIdentity
    {
        public string Ticket; // hex of a GetAuthTicketForWebApi("qub3") ticket
        public string Name;
    }

    public static partial class SteamHello
    {
        // Optional provider; null or returning null means "fly as a guest" (exactly the old hello).
        public static Func<SteamIdentity> Provider;
        // True while the provider has asked Steam for a ticket that has not arrived yet.
        public static Func<bool> Pending;
        // Steam was asked for (--steam) but could not be started.
        public static volatile bool ClientUnavailable;

        // The browser awaits its ticket before sending hello (desktop-launcher gives Steam 10 s). No Steam = no wait.
        public static async Task WaitReady(CancellationToken token, int timeoutMs = 10000)
        {
            var clock = Stopwatch.StartNew();
            while (Pending?.Invoke() == true && clock.ElapsedMilliseconds < timeoutMs)
                await Task.Delay(50, token);
        }

        public static void Apply(JObject hello, Func<SteamIdentity> provider = null)
        {
            try
            {
                var id = (provider ?? Provider)?.Invoke();
                // server regex: /^[0-9a-f]{64,4096}$/i
                if (id == null || string.IsNullOrEmpty(id.Ticket) || id.Ticket.Length < 64 || id.Ticket.Length > 4096) return;
                foreach (char c in id.Ticket)
                    if (!Uri.IsHexDigit(c)) return;
                hello["steam"] = new JObject { ["ticket"] = id.Ticket, ["name"] = id.Name ?? "" };
            }
            catch (Exception) { } // fail soft: guest
        }

        // welcome.steam -> account text, as _client.js 6879.
        public static string StatusLine(JToken steam)
        {
            if (!(steam is JObject o)) return null;
            bool ok = o["ok"] != null && o["ok"].Type == JTokenType.Boolean && (bool)o["ok"];
            if (ok)
            {
                string n = (string)o["name"];
                return "Steam: " + (string.IsNullOrEmpty(n) ? "signed in" : n);
            }
            return "Steam sign-in failed, flying as a guest";
        }

        // Last welcome's line (set by Session when a welcome arrives). Cleared by a welcome with no steam field.
        public static volatile string LastStatus;
        public static void Record(JToken steam)
        {
            LastStatus = StatusLine(steam) ?? (ClientUnavailable ? "Steam not running, flying as a guest" : null);
        }
    }
}
