using System;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Qub3.Native
{
    // Memory-only draft. Failed/unknown deliveries retry with the same reference; only an
    // accepted, matching server receipt clears the text. Closing or replacing the host session
    // invalidates in-flight completions, not the draft. IMGUI is called on the main thread.
    public sealed class NativeFeedbackDraft
    {
        public string Text { get; private set; } = "";
        public string Category { get; private set; } = "Suggestion";
        public string Message { get; private set; } = "";
        public bool Sending { get; private set; }
        public bool Open { get; private set; }
        string pendingId;
        int epoch;

        public static bool ValidCategory(string value) =>
            value == "Suggestion" || value == "Bug report" || value == "Balance";
        public static bool ValidId(string value)
        {
            if (value == null || value.Length != 32) return false;
            foreach (char c in value)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }
        public void Show() { Open = true; }
        public void Close() { Open = false; Invalidate(); }
        // Browser sign-out replaces the page and drops its in-memory suggestion. An
        // account switch must not offer a prior account's draft or idempotency ID.
        public void Forget()
        {
            Open = false;
            Invalidate();
            Text = "";
            Category = "Suggestion";
            pendingId = null;
        }
        public void Invalidate()
        {
            epoch++;
            Sending = false;
            Message = "";
            // Keep pendingId: an unknown receipt can be retried idempotently after reconnect.
        }
        public void SetText(string value)
        {
            if (Sending) return;
            value = value ?? "";
            if (value.Length > 4000) value = value.Substring(0, 4000);
            if (Text == value) return;
            Text = value;
            pendingId = null;
            Message = "";
        }
        public void SetCategory(string value)
        {
            if (Sending || !ValidCategory(value) || Category == value) return;
            Category = value;
            pendingId = null;
            Message = "";
        }
        // Host supplies the current session's transport and a generation/identity predicate.
        // Captured transport is never silently swapped during an awaiting request.
        public async Task Submit(Func<string, string, string, Task<string>> send, Func<bool> stillCurrent)
        {
            if (!Open || Sending) return;
            if (send == null || stillCurrent == null || !stillCurrent())
            {
                Message = "Sign in before sending a suggestion.";
                return;
            }
            string normalized = Normalize(Text);
            if (normalized.Length < 5 || normalized.Length > 4000)
            {
                Message = "Please write at least 5 characters.";
                return;
            }
            if (pendingId == null)
            {
                var bytes = new byte[16];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
                pendingId = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            }
            int requestEpoch = epoch;
            string id = pendingId;
            Sending = true;
            Message = "Sending…";
            try
            {
                string status = await send(id, Category, normalized);
                if (epoch != requestEpoch) return;
                if (!stillCurrent())
                {
                    Message = "Session changed. Your text is still here; retry safely.";
                    return;
                }
                if (status != "queued" && status != "sent")
                    throw new NativeFeedbackException("Invalid feedback receipt. Your text is still here.");
                Text = "";
                pendingId = null;
                Message = status == "sent"
                    ? "Thank you! Your feedback was accepted by the mail server."
                    : "Thank you! Your feedback is saved and queued for email delivery.";
            }
            catch (Exception e)
            {
                if (epoch != requestEpoch) return;
                if (!stillCurrent())
                {
                    Message = "Session changed. Your text is still here; retry safely.";
                    return;
                }
                Message = e is NativeFeedbackException ? e.Message
                    : e is System.OperationCanceledException ? "The request timed out. Your text is still here; retry safely."
                    : "Could not send. Your text is still here; retry safely.";
            }
            finally
            {
                if (epoch == requestEpoch) Sending = false;
            }
        }
        static string Normalize(string value)
        {
            // Original monitor.js strips control codes before length validation and persistence.
            var chars = new System.Text.StringBuilder();
            foreach (char c in value)
                if (!(c <= 8 || c == 11 || c == 12 || (c >= 14 && c <= 31) || c == 127)) chars.Append(c);
            return chars.ToString().Trim();
        }
    }
}
