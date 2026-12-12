#nullable enable
using System;
using System.Text.RegularExpressions;

namespace Qub3.Native.NoticeAssist
{
    // Unknown is deliberately the default. Callers must withhold publication/ticks
    // until the facts are known; Game.Note text polling cannot supply these facts.
    public enum SourceNoticeGameState { Unknown = 0, Match = 1, Other = 2 }
    public enum SourceNoticeFact { Unknown = 0, No = 1, Yes = 2 }
    public enum SourceNoticeRoute { LossIntent, BigNote, Station, MatchCenter, Menu }

    public readonly struct SourceNoticeRouteContext
    {
        public SourceNoticeGameState State { get; }
        public SourceNoticeFact StationOn { get; }
        public SourceNoticeFact HasLoss { get; }
        public SourceNoticeRouteContext(SourceNoticeGameState state, SourceNoticeFact stationOn,
            SourceNoticeFact hasLoss)
        { State = state; StationOn = stationOn; HasLoss = hasLoss; }
    }

    public readonly struct SourceNoticeHudContext
    {
        public SourceNoticeGameState State { get; }
        public SourceNoticeFact LocalPresent { get; }
        public SourceNoticeHudContext(SourceNoticeGameState state, SourceNoticeFact localPresent)
        { State = state; LocalPresent = localPresent; }
    }

    // Known projection within the centerMsg writer's string/null domain, NOT an
    // arbitrary DOM/death writer import. No default/optimistic empty constructor.
    public sealed class SourceNoticeSnapshot
    {
        public string CenterBig { get; }
        public string CenterSmall { get; }
        public bool CenterHasSmall => CenterSmall.Length != 0;
        public string CenterCombinedText => CenterBig + CenterSmall;
        public double CenterSeconds { get; }
        public string BigText { get; }
        public double NoteUntilMilliseconds { get; }
        public string? StationMessage { get; } // G.stationNote preserves known null.
        public string StationText => StationMessage ?? ""; // DOM textContent null -> "".
        public string MenuText { get; }
        // Relative explicit _d=null writes in this model, NOT the death cache value.
        public ulong CenterCacheResetCount { get; }

        public SourceNoticeSnapshot(string centerBig, string? centerSmall, double centerSeconds,
            string bigText, double noteUntilMilliseconds, string? stationMessage, string menuText)
            : this(centerBig, centerSmall, centerSeconds, bigText, noteUntilMilliseconds,
                stationMessage, menuText, 0) { }

        internal SourceNoticeSnapshot(string centerBig, string? centerSmall, double centerSeconds,
            string bigText, double noteUntilMilliseconds, string? stationMessage, string menuText,
            ulong centerCacheResetCount)
        {
            CenterBig = centerBig ?? throw new ArgumentNullException(nameof(centerBig));
            CenterSmall = centerSmall ?? "";
            SourceNoticeState.RequireFinite(centerSeconds, nameof(centerSeconds));
            SourceNoticeState.RequireFinite(noteUntilMilliseconds, nameof(noteUntilMilliseconds));
            CenterSeconds = centerSeconds;
            BigText = bigText ?? throw new ArgumentNullException(nameof(bigText));
            NoteUntilMilliseconds = noteUntilMilliseconds;
            StationMessage = stationMessage;
            MenuText = menuText ?? throw new ArgumentNullException(nameof(menuText));
            CenterCacheResetCount = centerCacheResetCount;
        }
    }

    public readonly struct SourceNoticeHudEffect
    {
        public bool Admitted { get; }
        // Even already-empty big text is assigned '' on every admitted expired tick.
        public bool BigTextAssignedEmpty { get; }
        public bool CenterClearedAndCacheReset { get; }
        internal SourceNoticeHudEffect(bool admitted, bool big, bool center)
        { Admitted = admitted; BigTextAssignedEmpty = big; CenterClearedAndCacheReset = center; }
    }

    /// <summary>
    /// Bounded original notice routing and HUD-prefix projection only. No Unity,
    /// transport, Host bridge, Game.Note polling, lifecycle inference, or own clock.
    /// Every RouteKnownNote call is a publication, including identical messages.
    /// Snapshot reads have no expiry side effects. The caller owns scope admission.
    /// </summary>
    public sealed class SourceNoticeState
    {
        // Non-u JS /i does not fold non-ASCII into ASCII (notably long-s/Kelvin).
        // Fold ASCII only, then use a case-sensitive regex with ASCII JS digits.
        static readonly Regex BigPattern = new Regex(
            @"(?:cargo(?: hold)?|hold) full|needs mining level [0-9]+",
            RegexOptions.CultureInvariant);
        string centerBig, centerSmall, bigText, menuText;
        string? stationMessage;
        double centerSeconds, noteUntilMilliseconds;
        ulong centerCacheResetCount;
        SourceDeathCenterCache deathCache;
        public SourceDeathCenterCache DeathCache => deathCache;

        public SourceNoticeState(SourceNoticeSnapshot knownInitialState, SourceDeathCenterCache knownCache)
            : this(knownInitialState)
        { knownCache.RequireKnown(); deathCache = knownCache; }

        // Atomic caller entry: validate branch facts first, then preserve original
        // prefix-before-death order. Draw/Snapshot must never call this method.
        public SourceDeathCenterEffect HudTickWithDeath(SourceNoticeHudContext hud,
            double nowMilliseconds, double dtSeconds, SourceDeathHudFacts facts,
            out SourceNoticeHudEffect prefix)
        {
            SourceCenterDeathIntent.Evaluate(hud, facts, deathCache);
            prefix = HudTick(hud, nowMilliseconds, dtSeconds);
            return ApplyDeathHud(hud, facts);
        }

        // Call after HudTick at the same admitted source HUD invocation, never from Draw.
        // Unknown facts throw before this method changes state. A partial native HUD frame
        // is not authorized: the caller must possess all branch-required facts beforehand.
        public SourceDeathCenterEffect ApplyDeathHud(SourceNoticeHudContext hud, SourceDeathHudFacts facts)
        {
            var effect = SourceCenterDeathIntent.Evaluate(hud, facts, deathCache);
            if (!effect.Admitted) return effect;
            ulong next = effect.ResetCache ? checked(centerCacheResetCount + 1) : centerCacheResetCount;
            if (effect.ResetCache) deathCache = SourceDeathCenterCache.Null;
            if (effect.RewriteCenter)
            {
                deathCache = SourceDeathCenterCache.Known(effect.Subtitle!);
                centerBig = SourceDeathCenterEffect.Heading;
                centerSmall = effect.Subtitle!;
            }
            if (effect.RefreshDeathTimer) centerSeconds = SourceDeathCenterEffect.DeathSeconds;
            centerCacheResetCount = next;
            return effect;
        }

        public SourceNoticeState(SourceNoticeSnapshot knownInitialState)
        {
            if (knownInitialState == null) throw new ArgumentNullException(nameof(knownInitialState));
            centerBig = knownInitialState.CenterBig;
            centerSmall = knownInitialState.CenterSmall;
            centerSeconds = knownInitialState.CenterSeconds;
            bigText = knownInitialState.BigText;
            noteUntilMilliseconds = knownInitialState.NoteUntilMilliseconds;
            stationMessage = knownInitialState.StationMessage;
            menuText = knownInitialState.MenuText;
            // Reset effects are counted relative to construction, not imported history.
        }

        public SourceNoticeSnapshot Snapshot => new SourceNoticeSnapshot(centerBig, centerSmall,
            centerSeconds, bigText, noteUntilMilliseconds, stationMessage, menuText,
            centerCacheResetCount);

        /// <summary>Loss returns intent ONLY; does not retain data or mutate any slot.</summary>
        public SourceNoticeRoute RouteKnownNote(string? message, SourceNoticeRouteContext knownContext,
            double sourcePerformanceNowMilliseconds)
        {
            RequireState(knownContext.State);
            RequireFact(knownContext.StationOn, nameof(knownContext.StationOn));
            RequireFact(knownContext.HasLoss, nameof(knownContext.HasLoss));
            RequireFinite(sourcePerformanceNowMilliseconds, nameof(sourcePerformanceNowMilliseconds));
            if (knownContext.HasLoss == SourceNoticeFact.Yes) return SourceNoticeRoute.LossIntent;
            if (BigNote(message, knownContext.State, sourcePerformanceNowMilliseconds))
                return SourceNoticeRoute.BigNote;
            if (knownContext.StationOn == SourceNoticeFact.Yes)
            {
                stationMessage = message;
                return SourceNoticeRoute.Station;
            }
            if (knownContext.State == SourceNoticeGameState.Match)
            {
                CenterMessage("", message, 3.2);
                return SourceNoticeRoute.MatchCenter;
            }
            menuText = message ?? "";
            return SourceNoticeRoute.Menu;
        }

        /// <summary>Original bigNote writer; local-player presence is not a prerequisite.</summary>
        public bool BigNote(string? message, SourceNoticeGameState knownState,
            double sourcePerformanceNowMilliseconds)
        {
            RequireState(knownState);
            RequireFinite(sourcePerformanceNowMilliseconds, nameof(sourcePerformanceNowMilliseconds));
            if (knownState != SourceNoticeGameState.Match || !IsBigNoteMessage(message)) return false;
            double deadline = sourcePerformanceNowMilliseconds + 2500;
            RequireFinite(deadline, "computed deadline");
            bigText = message!; // A matching message cannot be null.
            noteUntilMilliseconds = deadline;
            return true;
        }

        public static bool IsBigNoteMessage(string? message)
        {
            if (string.IsNullOrEmpty(message)) return false;
            char[] chars = message!.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (chars[i] >= 'A' && chars[i] <= 'Z') chars[i] = (char)(chars[i] + ('a' - 'A'));
            return BigPattern.IsMatch(new string(chars));
        }

        /// <summary>small null/empty means no small child, not an empty child.</summary>
        public void CenterMessage(string big, string? small, double durationSeconds)
        {
            if (big == null) throw new ArgumentNullException(nameof(big));
            RequireFinite(durationSeconds, nameof(durationSeconds));
            ulong next = checked(centerCacheResetCount + 1);
            centerBig = big;
            centerSmall = small ?? "";
            centerSeconds = durationSeconds;
            centerCacheResetCount = next;
            deathCache = SourceDeathCenterCache.Null;
        }

        /// <summary>
        /// Call only for a known source-equivalent HUD invocation, not Draw/Sample.
        /// now is source performance.now ms; dt is independent source HUD seconds.
        /// Finite zero/negative dt and non-monotonic supplied now are not clamped.
        /// Early return leaves BOTH timers and all slots/cache effects untouched.
        /// </summary>
        public SourceNoticeHudEffect HudTick(SourceNoticeHudContext knownContext,
            double sourcePerformanceNowMilliseconds, double hudDtSeconds)
        {
            RequireState(knownContext.State);
            RequireFact(knownContext.LocalPresent, nameof(knownContext.LocalPresent));
            RequireFinite(sourcePerformanceNowMilliseconds, nameof(sourcePerformanceNowMilliseconds));
            RequireFinite(hudDtSeconds, nameof(hudDtSeconds));
            if (knownContext.LocalPresent == SourceNoticeFact.No ||
                knownContext.State != SourceNoticeGameState.Match)
                return new SourceNoticeHudEffect(false, false, false);
            double remaining = centerSeconds - hudDtSeconds;
            RequireFinite(remaining, "computed center seconds");
            bool expireBig = sourcePerformanceNowMilliseconds >= noteUntilMilliseconds;
            bool clearCenter = remaining <= 0 && (centerBig.Length != 0 || centerSmall.Length != 0);
            ulong next = clearCenter ? checked(centerCacheResetCount + 1) : centerCacheResetCount;
            // Source order: expire big text, then decrement and optionally clear center.
            if (expireBig) bigText = ""; // Do NOT reset noteUntil.
            centerSeconds = remaining;
            if (clearCenter) { centerBig = ""; centerSmall = ""; deathCache = SourceDeathCenterCache.Null; }
            centerCacheResetCount = next;
            return new SourceNoticeHudEffect(true, expireBig, clearCenter);
        }

        /// <summary>Only the two explicit dropGame statements, NOT a full game reset.</summary>
        public void ClearBigNoteLikeDropSource()
        { noteUntilMilliseconds = 0; bigText = ""; }

        internal static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentOutOfRangeException(name, "Only finite source values/intermediates are supported.");
        }
        static void RequireState(SourceNoticeGameState state)
        {
            if (state != SourceNoticeGameState.Match && state != SourceNoticeGameState.Other)
                throw new ArgumentException("Known match/other state is required.", nameof(state));
        }
        static void RequireFact(SourceNoticeFact fact, string name)
        {
            if (fact != SourceNoticeFact.No && fact != SourceNoticeFact.Yes)
                throw new ArgumentException("Known yes/no fact is required.", name);
        }
    }
}
