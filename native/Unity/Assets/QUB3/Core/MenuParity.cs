using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Qub3.Native
{
    // Engine-free ports of the browser flight-deck strings: renderTodo (dev notes, plain text only),
    // lobbyStatus #qline, startMatch #leavenote/#forfeit labels, and the Rim free-for-all board title.
    public static class MenuParity
    {
        public sealed class DevNotes
        {
            public string Title = "To-do", Sub = "";
            public readonly List<KeyValuePair<string, bool>> Items = new List<KeyValuePair<string, bool>>();
            public bool Visible => Items.Count > 0;
        }

        // Server-authored text is shown verbatim as plain text (IMGUI richText off) after stripping
        // control/format characters and capping sizes, so notes can never lay out or inject markup.
        public static string Plain(string s, int max)
        {
            if (s == null) return "";
            var b = new StringBuilder(Math.Min(s.Length, max));
            foreach (char c in s)
            {
                if (b.Length >= max) break;
                var cat = char.GetUnicodeCategory(c);
                if (c == '\n' || c == '\r' || c == '\t') b.Append(' ');
                else if (cat == UnicodeCategory.Control || cat == UnicodeCategory.Format
                    || cat == UnicodeCategory.OtherNotAssigned || cat == UnicodeCategory.PrivateUse
                    || cat == UnicodeCategory.Surrogate) continue;
                else b.Append(c);
            }
            return b.ToString().Trim();
        }

        // Source renderTodo: hidden when there are no items; title falls back to 'To-do'.
        public static DevNotes BuildDevNotes(string title, string sub, IEnumerable<KeyValuePair<string, bool>> items)
        {
            var n = new DevNotes();
            if (items == null) return n;
            foreach (var it in items)
            {
                if (n.Items.Count >= 30) break;
                string t = Plain(it.Key, 160);
                if (t.Length > 0) n.Items.Add(new KeyValuePair<string, bool>(t, it.Value));
            }
            string tt = Plain(title, 60);
            n.Title = tt.Length > 0 ? tt : "To-do";
            n.Sub = Plain(sub, 120);
            return n;
        }

        // Source lobbyStatus: wait text + #qline suffix, shown only while queued inside a sector.
        public static string QueueWait(string queueMode, int count, int? seconds) =>
            queueMode == "solo" ? "Waiting for a human opponent · no bots or countdown"
                : count + " pilots · launching in " + (seconds?.ToString(CultureInfo.InvariantCulture) ?? "…") + " s";
        public static string QueueLine(bool queued, string queueMode, int count, int? seconds, bool inSector) =>
            queued && inSector ? QueueWait(queueMode, count, seconds) + " · cancel from the Esc menu" : "";

        // Source #forfeit text. sector!=null/"" means a persistent sector; otherwise an arena/tutorial match.
        public static string LeaveLabel(string sector, string mode, bool trial, bool practice)
        {
            if (!string.IsNullOrEmpty(sector) && sector != "tut" && !CompetitiveArena(sector))
                return SectorNotices.LeaveLabel(sector);
            if (mode == "tut" || sector == "tut") return "Leave tutorial";
            if (trial) return "End ship trial";
            if (mode == "duel") return "Concede duel";
            if (practice) return "Leave practice";
            return "Leave match";
        }

        // Source #leavenote (empty for sectors).
        public static string LeaveNote(string sector, string mode, bool trial, bool practice)
        {
            if (!string.IsNullOrEmpty(sector) && sector != "tut" && !CompetitiveArena(sector)) return "";
            if (mode == "tut" || sector == "tut") return "You can replay the lesson any time.";
            if (trial) return "Return to the Hub when you finish your trial.";
            if (mode == "duel") return "Leaving concedes the duel.";
            if (practice) return "Practice does not affect your rating.";
            return "Leaving now counts as a loss.";
        }

        static bool CompetitiveArena(string s) => s == "tdm" || s == "dom" || s == "solo" || s == "duel";

        // Source: click-again-within-4s arming applies to Leave match / Log off / Concede labels.
        public static bool NeedsConfirm(string label) =>
            label != null && (label.StartsWith("Leave match", StringComparison.Ordinal)
                || label.StartsWith("Log off", StringComparison.Ordinal)
                || label.StartsWith("Concede", StringComparison.Ordinal));
        public const string ConfirmLabel = "Click again to confirm";
        public const double ConfirmSeconds = 4.0;

        public static string BoardTitle(string sector) => SectorNotices.ScoreboardTitle(sector);

        // Static 'Latest update' dispatch panel from public/_head.html (December 11, 2026).
        public const string ChangelogDate = "DECEMBER 11, 2026";
        public static readonly string[][] Changelog =
        {
            new[] { "v26.1 · At the dock", "The camera follows the repair robot and the station music fades as you arrive and leave. Dock at the Hub for the Workshop, Hangar and Exchange." },
            new[] { "v26.1 · Under boost", "Exhaust trails animate twice as fast while boosting. Holding boost and air brake together for more than 15 seconds overloads the engine and destroys your ship." },
            new[] { "Ring docking", "Lower your gear, level out and approach the Hub ring below 12 m/s. Dock for a full hull repair, an itemized unloading receipt and access to station services." },
            new[] { "Hub Exchange", "Trade with other pilots, fund a buy order or pin one to track the cargo you need on your next flight." },
            new[] { "Flight and fishing", "All 16 player hulls fly 10% faster. Below 10 m/s, tap the opposite throttle to stop. Craft four kinds of bait to change what bites and how it handles." },
            new[] { "Hangar finishes", "Collect 40 new paint colors, paint your landing gear and change fleet liveries at the dock. Each of the seven skills unlocks a livery at level 60." },
            new[] { "Thruster trails", "Craft six exhaust colors at Engineering level 5. Six more trail effects are earned through achievements." },
            new[] { "Black Rim wrecks", "Check the cargo warning before crossing. After a loss, your receipt shows what dropped into the wreck and what came home with the ship." },
            new[] { "On the radio", "Listen for Docked at the station and Adrift out in flight." },
        };
        public const string ThanksNote = "Thanks for flying with us. Use Feedback to report a problem or suggest a change.";
    }
}
