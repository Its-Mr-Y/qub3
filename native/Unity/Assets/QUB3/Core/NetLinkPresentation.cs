using System;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Presentation text for link health, reconnects and server refusals. Mirrors the browser
    // netStatus()/refused/ping HUD wording. No authority: nothing here gates gameplay or auth.
    public static class NetLinkPresentation
    {
        // Frame observer called by Session's reader thread (cheap, allocation-light).
        public static void Observe(JObject frame, Session session)
        {
            if (frame == null || session == null) return;
            string t = frame["t"]?.Type == JTokenType.String ? (string)frame["t"] : null;
            if (t == "pong" && frame["c"]?.Type == JTokenType.Integer)
            {
                long rtt = Clock.Milliseconds - (long)frame["c"];
                if (rtt >= 0 && rtt <= 30000) session.PingMs = (int)rtt;
            }
            else if (t == "refused")
                session.RefusalNotice = RefusalNotice(frame);
        }

        // Safe text for a server refusal. A ban shows its end date but never the free-text reason
        // (the account layer treats it as private). Other refusal text is the server's own
        // fixed copy ("You signed in from another window...") and is length-bounded.
        public static string RefusalNotice(JObject frame)
        {
            if (frame == null || (string)frame["t"] != "refused") return "";
            if (frame["ban"] is JObject ban)
            {
                long until = ban["until"]?.Type == JTokenType.Integer ? (long)ban["until"] : 0;
                return until > 0
                    ? "This pilot is banned until " + BanDate(until) + "."
                    : "This pilot is banned. Contact the server administrator for details.";
            }
            string kind = frame["kind"]?.Type == JTokenType.String ? (string)frame["kind"] : "";
            string msg = frame["msg"]?.Type == JTokenType.String ? ((string)frame["msg"]).Trim() : "";
            if (kind == "protocol") return "This client and the server speak different protocol versions. Update QUB3.";
            if (msg.Length == 0) return "The server refused this connection.";
            var sb = new System.Text.StringBuilder(Math.Min(msg.Length, 200));
            foreach (char c in msg)
            {
                if (sb.Length >= 200) break;
                if (!char.IsControl(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        public static string BanDate(long unixMs) =>
            DateTimeOffset.FromUnixTimeMilliseconds(unixMs).UtcDateTime.ToString("ddd, dd MMM yyyy HH:mm 'UTC'",
                System.Globalization.CultureInfo.InvariantCulture);

        public static string PingText(int ms) => ms < 0 ? "" : "ping " + ms + " ms";

        // 0 good, 1 fair, 2 poor
        public static int PingGrade(int ms) => ms < 0 ? 0 : ms < 90 ? 0 : ms < 220 ? 1 : 2;

        // Headline + detail for the "connection lost" overlay.
        public static void Reconnecting(int attempt, long nowMs, long droppedAtMs, long nextRetryMs,
            out string headline, out string detail)
        {
            long wait = Math.Max(0, nextRetryMs - nowMs);
            long down = droppedAtMs > 0 ? Math.Max(0, nowMs - droppedAtMs) : 0;
            headline = "CONNECTION LOST · RECONNECTING";
            string retry = wait > 0
                ? "Retrying in " + ((wait + 999) / 1000) + " s"
                : "Connecting";
            detail = retry + (attempt > 1 ? " · attempt " + attempt : "");
            if (down >= 20000)
                detail += "\nThe server may be restarting or down for maintenance. Your progress is saved on the server.";
            else if (down >= 4000)
                detail += "\nYour progress is saved on the server.";
        }
    }
}
