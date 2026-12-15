namespace Qub3.Native
{
    // Browser _partB/_partC: #forfeit label/#leavenote by match kind, and the
    // two-click "Click again to confirm" arm that expires after 4 seconds.
    public sealed class MatchLeaveConfirm
    {
        public const double ArmSeconds = 4;
        double armedAt = -1;
        public bool Armed(double now) => armedAt >= 0 && now - armedAt < ArmSeconds;
        public void Reset() { armedAt = -1; }
        // Returns true when the click should actually send the leave.
        public bool Click(double now)
        {
            if (Armed(now)) { armedAt = -1; return true; }
            armedAt = now;
            return false;
        }
        public static string Label(string mode, bool? practice, string trial) =>
            trial != null ? "End ship trial" : mode == "duel" ? "Concede duel"
            : practice == true ? "Leave practice" : "Leave match";
        public static string Note(string mode, bool? practice, string trial) =>
            trial != null ? "Return to the Hub when you finish your trial."
            : mode == "duel" ? "Leaving concedes the duel."
            : practice == true ? "Practice does not affect your rating."
            : "Leaving now counts as a loss.";
        public static string RatingSuffix(string mode) => mode == "solo" ? " · 1v1" : "";
    }
}
