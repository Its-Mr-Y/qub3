#nullable enable
using System;

namespace Qub3.Native.ArrivalAssist
{
    /// <summary>Default means unknown; Known(null) is distinct for nullable sector values.</summary>
    public readonly struct SourceArrivalKnown<T>
    {
        private readonly T value;
        public bool IsKnown { get; }
        public T Value => IsKnown ? value : throw new InvalidOperationException("Fact is unknown.");
        private SourceArrivalKnown(T value) { this.value = value; IsKnown = true; }
        public static SourceArrivalKnown<T> Known(T value) => new SourceArrivalKnown<T>(value);
    }

    /// <summary>Known facts at the scheduling site, not a copy of callback metadata.</summary>
    public sealed class SourceArrivalRequestFacts
    {
        public string? Sector { get; }
        public bool HasSectorText { get; }
        public SourceArrivalRequestFacts(string? sector, bool hasSectorText)
        { Sector = sector; HasSectorText = hasSectorText; }
    }

    /// <summary>Known current catalog name and arrival string, read at callback time.</summary>
    public sealed class SourceArrivalMetadata
    {
        public string Name { get; }
        public string Arrival { get; }
        public SourceArrivalMetadata(string name, string arrival)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Arrival = arrival ?? throw new ArgumentNullException(nameof(arrival));
        }
    }

    /// <summary>Current keyName(BK.*) results, including while gamepad is active.</summary>
    public sealed class SourceArrivalKeyLabels
    {
        public string Engine { get; }
        public string Gear { get; }
        public string Chat { get; }
        public SourceArrivalKeyLabels(string engine, string gear, string chat)
        {
            Engine = engine ?? throw new ArgumentNullException(nameof(engine));
            Gear = gear ?? throw new ArgumentNullException(nameof(gear));
            Chat = chat ?? throw new ArgumentNullException(nameof(chat));
        }
    }

    public enum SourceArrivalPlanStatus { Unknown = 0, NoRequest = 1, CallbackRequested = 2 }
    public enum SourceArrivalCallbackStatus { Unknown = 0, NoWrite = 1, CenterMessage = 2 }

    public readonly struct SourceArrivalPlanResult
    {
        public SourceArrivalPlanStatus Status { get; }
        public SourceArrivalCallbackPlan? Callback { get; }
        internal SourceArrivalPlanResult(SourceArrivalPlanStatus status, SourceArrivalCallbackPlan? callback)
        { Status = status; Callback = callback; }
    }

    public sealed class SourceArrivalCenterMessage
    {
        public string Heading { get; }
        public string Detail { get; }
        public double DurationSeconds { get; }
        internal SourceArrivalCenterMessage(string heading, string detail, double durationSeconds)
        { Heading = heading; Detail = detail; DurationSeconds = durationSeconds; }
    }

    public readonly struct SourceArrivalCallbackResult
    {
        public SourceArrivalCallbackStatus Status { get; }
        public SourceArrivalCenterMessage? Message { get; }
        internal SourceArrivalCallbackResult(SourceArrivalCallbackStatus status, SourceArrivalCenterMessage? message)
        { Status = status; Message = message; }
    }

    /// <summary>
    /// Reusable immutable callback description. Caller owns the 700ms dispatch;
    /// there is no consumed flag, epoch, clock, state, or local-alive guard.
    /// </summary>
    public sealed class SourceArrivalCallbackPlan
    {
        public SourceArrivalRequestFacts CapturedFacts { get; }
        public int DelayMilliseconds => 700;
        internal SourceArrivalCallbackPlan(SourceArrivalRequestFacts facts) { CapturedFacts = facts; }

        public SourceArrivalCallbackResult Evaluate(
            SourceArrivalKnown<string?> currentSector,
            SourceArrivalKnown<SourceArrivalMetadata> currentMetadata = default,
            SourceArrivalKnown<SourceArrivalKeyLabels> currentKeyLabels = default)
        {
            if (!currentSector.IsKnown) return default;
            if (!string.Equals(currentSector.Value, CapturedFacts.Sector, StringComparison.Ordinal))
                return new SourceArrivalCallbackResult(SourceArrivalCallbackStatus.NoWrite, null);

            if (CapturedFacts.Sector == "hub")
            {
                if (!currentKeyLabels.IsKnown) return default;
                var keys = currentKeyLabels.Value ?? throw new ArgumentException("Known labels cannot be null.", nameof(currentKeyLabels));
                return Write("The Hub", "Esc for menu · " + keys.Engine + " engines · " + keys.Gear +
                    " gear · " + keys.Chat + " chat · land on the lit terrace", 4);
            }

            if (!currentMetadata.IsKnown) return default;
            var metadata = currentMetadata.Value ?? throw new ArgumentException("Known metadata cannot be null.", nameof(currentMetadata));
            return Write(metadata.Name, SourceArrivalMessage.StripFirstSentence(metadata.Arrival), 3.5);
        }

        private static SourceArrivalCallbackResult Write(string heading, string detail, double duration)
            => new SourceArrivalCallbackResult(SourceArrivalCallbackStatus.CenterMessage,
                new SourceArrivalCenterMessage(heading, detail, duration));
    }

    /// <summary>Pure bounded projection of _partB.js 1632..1647; no notice-state dependency.</summary>
    public static class SourceArrivalMessage
    {
        public static SourceArrivalPlanResult Plan(SourceArrivalKnown<SourceArrivalRequestFacts> requestFacts)
        {
            if (!requestFacts.IsKnown) return default;
            var facts = requestFacts.Value ?? throw new ArgumentException("Known request facts cannot be null.", nameof(requestFacts));
            // Only null and empty strings are false in the supported JS sector domain.
            if (string.IsNullOrEmpty(facts.Sector) || (facts.Sector != "hub" && !facts.HasSectorText))
                return new SourceArrivalPlanResult(SourceArrivalPlanStatus.NoRequest, null);
            return new SourceArrivalPlanResult(SourceArrivalPlanStatus.CallbackRequested,
                new SourceArrivalCallbackPlan(facts));
        }

        // /^[^.]*\.\s*/ has no dot wildcard: negated class includes all line terminators.
        // Implement JS whitespace explicitly; .NET \s would admit NEL and omit BOM.
        internal static string StripFirstSentence(string arrival)
        {
            int period = arrival.IndexOf('.');
            if (period < 0) return arrival;
            int end = period + 1;
            while (end < arrival.Length && IsJavaScriptWhitespace(arrival[end])) end++;
            return arrival.Substring(end);
        }

        private static bool IsJavaScriptWhitespace(char c)
            => (c >= '\u0009' && c <= '\u000D') || c == '\u0020' || c == '\u00A0' ||
               c == '\u1680' || (c >= '\u2000' && c <= '\u200A') || c == '\u2028' ||
               c == '\u2029' || c == '\u202F' || c == '\u205F' || c == '\u3000' || c == '\uFEFF';
    }
}
