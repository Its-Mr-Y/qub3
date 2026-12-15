using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Pure presentation helpers for Hub duels, party notes, callsign entry and the 1v1 line.
    // Mirrors browser renderDuels / dueltoast / #pnform / #solorank. Never a client fact.
    public static class DuelPresentation
    {
        public struct Row { public int Id; public string Name, Label; public bool Enabled; }

        // Browser: rows come from N.hubPilots; button disabled when !available, offer or queued.
        public static List<Row> PilotRows(IReadOnlyList<NativeSocial.Pilot> pilots, bool hasOffer, bool queued)
        {
            var rows = new List<Row>();
            if (pilots == null) return rows;
            foreach (var p in pilots)
                rows.Add(new Row { Id = p.Id, Name = p.Name, Label = p.Available ? "Challenge" : "Busy",
                    Enabled = p.Available && !hasOffer && !queued });
            return rows;
        }

        public static int SecondsLeft(long expiresMs, long nowMs) =>
            expiresMs <= 0 ? -1 : (int)Math.Max(0, Math.Ceiling((expiresMs - nowMs) / 1000.0));

        public static string Toast(string from) => from + " challenges you";
        public static string OfferLine(bool incoming, string from, string to, int secondsLeft) =>
            (incoming ? from + " challenges you to a duel." : "Challenge sent to " + to + ".")
            + (secondsLeft >= 0 ? " Expires in " + secondsLeft + " s." : "");

        // Browser: only server notes about parties/duels/matches get routed to chat as system lines.
        public static bool IsSocialNote(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return false;
            string l = msg.ToLowerInvariant();
            return l.Contains("party") || l.Contains("duel") || l.Contains("challeng") || l.Contains("1v1")
                || l.Contains("invite") || l.Contains("matches") || l.Contains("ranked") || l.Contains("practice")
                || l.Contains("that pilot") || l.Contains("no pilot there");
        }

        // Browser #cs / #pnform: strip chars outside [\w .\-], trim, max 16. Null when empty.
        public static string SanitizeCallsign(string raw)
        {
            if (raw == null) return null;
            var sb = new StringBuilder();
            foreach (char c in raw)
                if (char.IsLetterOrDigit(c) || c == '_' || c == ' ' || c == '.' || c == '-') sb.Append(c);
            string v = sb.ToString().Trim();
            if (v.Length > 16) v = v.Substring(0, 16);
            return v.Length == 0 ? null : v;
        }

        // Browser: sr = me.solo || {rating:1000,w:0,l:0,d:0}; '<r> 1v1 rating · <w>W <l>L <d>D · separate from team rating'.
        public static string SoloLine(JObject profile)
        {
            if (profile == null) return null;
            int r = 1000, w = 0, l = 0, d = 0;
            if (profile["solo"] is JObject s)
            {
                r = I(s["rating"], 1000); w = I(s["w"], 0); l = I(s["l"], 0); d = I(s["d"], 0);
            }
            return r.ToString(CultureInfo.InvariantCulture) + " 1v1 rating · " + w + "W " + l + "L " + d + "D · separate from team rating";
        }
        static int I(JToken t, int fallback) =>
            t != null && t.Type == JTokenType.Integer && int.TryParse(t.ToString(), out int v) ? v : fallback;
    }
}
