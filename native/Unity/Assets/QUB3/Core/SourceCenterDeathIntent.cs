#nullable enable
using System;
using System.Globalization;

namespace Qub3.Native.NoticeAssist
{
    // A projection of the ORIGINAL center DOM cache, not native life/respawn state.
    // Undefined is a known JS value; Unknown means the caller lacks the fact.
    public enum SourceDeathValueKind { Unknown, Undefined, Null, Value }

    public readonly struct SourceDeathName
    {
        public SourceDeathValueKind Kind { get; }
        public string? Text { get; }
        SourceDeathName(SourceDeathValueKind kind, string? text) { Kind = kind; Text = text; }
        public static SourceDeathName Undefined => new SourceDeathName(SourceDeathValueKind.Undefined, null);
        public static SourceDeathName Null => new SourceDeathName(SourceDeathValueKind.Null, null);
        public static SourceDeathName Known(string text) => new SourceDeathName(SourceDeathValueKind.Value,
            text ?? throw new ArgumentNullException(nameof(text)));
        internal string SourceText => Kind == SourceDeathValueKind.Value ? Text!
            : Kind == SourceDeathValueKind.Null ? "null"
            : Kind == SourceDeathValueKind.Undefined ? "undefined"
            : throw new ArgumentException("The deathBy.name fact is unknown.");
    }

    public readonly struct SourceRespawnValue
    {
        public SourceDeathValueKind Kind { get; }
        public double Number { get; }
        SourceRespawnValue(SourceDeathValueKind kind, double number) { Kind = kind; Number = number; }
        public static SourceRespawnValue Undefined => new SourceRespawnValue(SourceDeathValueKind.Undefined, 0);
        public static SourceRespawnValue Null => new SourceRespawnValue(SourceDeathValueKind.Null, 0);
        public static SourceRespawnValue Known(double number) => new SourceRespawnValue(SourceDeathValueKind.Value, number);
        internal string Countdown
        {
            get
            {
                if (Kind == SourceDeathValueKind.Unknown) throw new ArgumentException("The respawnT fact is unknown.");
                double n = Kind == SourceDeathValueKind.Value ? Number : 0;
                // JS (respawnT || 0), followed by max(0, ceil(...)). NaN is falsy.
                if (double.IsNaN(n) || n <= 0) return "0";
                if (double.IsPositiveInfinity(n)) return "Infinity";
                // Exact decimal integer formatting, no culture, JS exponent guessing or clamp.
                if (n > 9007199254740991d)
                    throw new ArgumentOutOfRangeException(nameof(Number), "Positive finite values beyond JS MAX_SAFE_INTEGER are outside this projection.");
                return ((long)Math.Ceiling(n)).ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    public readonly struct SourceDeathCenterCache
    {
        public SourceDeathValueKind Kind { get; }
        public string? Text { get; }
        SourceDeathCenterCache(SourceDeathValueKind kind, string? text) { Kind = kind; Text = text; }
        public static SourceDeathCenterCache Undefined => new SourceDeathCenterCache(SourceDeathValueKind.Undefined, null);
        public static SourceDeathCenterCache Null => new SourceDeathCenterCache(SourceDeathValueKind.Null, null);
        public static SourceDeathCenterCache Known(string text) => new SourceDeathCenterCache(SourceDeathValueKind.Value,
            text ?? throw new ArgumentNullException(nameof(text)));
        internal void RequireKnown()
        {
            if (Kind == SourceDeathValueKind.Unknown) throw new ArgumentException("The original center._d cache is unknown.");
        }
    }

    public readonly struct SourceDeathHudFacts
    {
        public SourceNoticeFact Alive { get; }
        public SourceNoticeFact OverExactlyNull { get; }
        public SourceNoticeFact HasDeathBy { get; }
        public SourceDeathName DeathByName { get; }
        public SourceRespawnValue Respawn { get; }
        public SourceDeathHudFacts(SourceNoticeFact alive, SourceNoticeFact overExactlyNull,
            SourceNoticeFact hasDeathBy, SourceDeathName deathByName, SourceRespawnValue respawn)
        { Alive = alive; OverExactlyNull = overExactlyNull; HasDeathBy = hasDeathBy; DeathByName = deathByName; Respawn = respawn; }
    }

    public readonly struct SourceDeathCenterEffect
    {
        public bool Admitted { get; }
        public bool ResetCache { get; }
        public bool RefreshDeathTimer { get; }
        public bool RewriteCenter { get; }
        public string? Subtitle { get; }
        public const string Heading = "Destroyed";
        public const double DeathSeconds = 0.2;
        internal SourceDeathCenterEffect(bool admitted, bool reset, bool refresh, bool rewrite, string? subtitle)
        { Admitted = admitted; ResetCache = reset; RefreshDeathTimer = refresh; RewriteCenter = rewrite; Subtitle = subtitle; }
    }

    /// <summary>
    /// Exact bounded _partB.js hudDOM death writer, evaluated AFTER the HUD prefix.
    /// No clocks, Unity, Game, wire, life mutation, respawn requests or scope inference.
    /// Pure intent can be evaluated repeatedly; it does not tick or commit anything.
    /// </summary>
    public static class SourceCenterDeathIntent
    {
        static void Known(SourceNoticeFact value, string name)
        {
            if (value != SourceNoticeFact.Yes && value != SourceNoticeFact.No)
                throw new ArgumentException("A known yes/no fact is required.", name);
        }
        public static SourceDeathCenterEffect Evaluate(SourceNoticeHudContext hud,
            SourceDeathHudFacts facts, SourceDeathCenterCache cache)
        {
            if (hud.State != SourceNoticeGameState.Match && hud.State != SourceNoticeGameState.Other)
                throw new ArgumentException("The source HUD state is unknown.", nameof(hud));
            Known(hud.LocalPresent, nameof(hud.LocalPresent));
            if (hud.LocalPresent == SourceNoticeFact.No || hud.State != SourceNoticeGameState.Match)
                return default;
            Known(facts.Alive, nameof(facts.Alive));
            // The source short-circuits: alive does not read G.over, name or respawn.
            if (facts.Alive == SourceNoticeFact.Yes)
                return new SourceDeathCenterEffect(true, true, false, false, null);
            Known(facts.OverExactlyNull, nameof(facts.OverExactlyNull));
            if (facts.OverExactlyNull == SourceNoticeFact.No)
                return new SourceDeathCenterEffect(true, true, false, false, null);
            Known(facts.HasDeathBy, nameof(facts.HasDeathBy));
            string subtitle = (facts.HasDeathBy == SourceNoticeFact.Yes
                ? "by " + facts.DeathByName.SourceText + " · " : "") + "respawn in " + facts.Respawn.Countdown;
            cache.RequireKnown();
            bool rewrite = cache.Kind != SourceDeathValueKind.Value || !string.Equals(cache.Text, subtitle, StringComparison.Ordinal);
            return new SourceDeathCenterEffect(true, false, true, rewrite, subtitle);
        }
    }
}
