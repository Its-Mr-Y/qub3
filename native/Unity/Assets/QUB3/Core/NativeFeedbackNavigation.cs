namespace Qub3.Native
{
    public enum NativeFeedbackAction { None, Close, Send }

    // Form-only selected row; physical-release/device admission belongs to NativeFlightInput.
    // No controller text keyboard is promised: typing remains a focused IMGUI text area.
    public sealed class NativeFeedbackNavigation
    {
        public const int CloseRow = 0, CategoryRow = 1, SendRow = 2;
        public int Selected { get; private set; }

        public NativeFeedbackAction Step(NativeFeedbackDraft draft, bool up, bool down,
            bool left, bool right, bool accept, bool cancel)
        {
            if (draft == null || !draft.Open) return NativeFeedbackAction.None;
            if (cancel) return NativeFeedbackAction.Close;
            if (draft.Sending) return NativeFeedbackAction.None;
            if (up != down) Selected = (Selected + (up ? 2 : 1)) % 3;
            if (Selected == CategoryRow && left != right)
            {
                string next = draft.Category == "Suggestion"
                    ? left ? "Balance" : "Bug report"
                    : draft.Category == "Bug report"
                        ? left ? "Suggestion" : "Balance"
                        : left ? "Bug report" : "Suggestion";
                draft.SetCategory(next);
            }
            if (!accept) return NativeFeedbackAction.None;
            if (Selected == CloseRow) return NativeFeedbackAction.Close;
            return Selected == SendRow ? NativeFeedbackAction.Send : NativeFeedbackAction.None;
        }

        public void Reset() { Selected = CloseRow; }
    }
}
