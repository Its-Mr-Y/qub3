#nullable enable
using System;

namespace Qub3.Native.NoticeAssist
{
    // Caller-driven lifecycle shell, not an automatic Game.Note/Host event bridge.
    // Bind one instance to one actual accepted owner. Predicate must test current
    // session/world/generation/MID/actor/spawn/root/readiness as applicable; unknown
    // is not current. Source visibility and HUD-call admission remain separate.
    public sealed class ScopedSourceNotices : IDisposable
    {
        readonly Func<bool> ownerIsCurrent;
        readonly SourceNoticeState state;
        bool retired;
        public bool IsRetired => retired;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Pure read: unlike TrySnapshot, never calls Current or retires an owner.
        public SourceNoticeSnapshot DiagnosticSnapshot => state.Snapshot;
#endif
        public ScopedSourceNotices(SourceNoticeSnapshot knownInitialState, Func<bool> currentOwner)
        {
            ownerIsCurrent = currentOwner ?? throw new ArgumentNullException(nameof(currentOwner));
            state = new SourceNoticeState(knownInitialState);
        }
        public ScopedSourceNotices(SourceNoticeSnapshot knownInitialState,
            SourceDeathCenterCache knownCache, Func<bool> currentOwner)
        {
            ownerIsCurrent = currentOwner ?? throw new ArgumentNullException(nameof(currentOwner));
            state = new SourceNoticeState(knownInitialState, knownCache);
        }
        public SourceDeathCenterEffect? HudTickWithDeath(SourceNoticeHudContext context,
            double nowMilliseconds, double dtSeconds, SourceDeathHudFacts facts,
            out SourceNoticeHudEffect prefix)
        {
            prefix = default;
            return Current() ? state.HudTickWithDeath(context, nowMilliseconds, dtSeconds, facts, out prefix)
                : (SourceDeathCenterEffect?)null;
        }
        bool Current()
        {
            if (retired) return false;
            if (ownerIsCurrent()) return true;
            retired = true; // Terminal; an old owner cannot reactivate after a new spawn.
            return false;
        }
        public SourceNoticeRoute? RouteKnownNote(string? message, SourceNoticeRouteContext context, double nowMilliseconds)
            => Current() ? state.RouteKnownNote(message, context, nowMilliseconds) : (SourceNoticeRoute?)null;
        public bool CenterMessage(string big, string? small, double durationSeconds)
        {
            if (!Current()) return false;
            state.CenterMessage(big, small, durationSeconds); return true;
        }
        public SourceNoticeHudEffect? HudTick(SourceNoticeHudContext context, double nowMilliseconds, double dtSeconds)
            => Current() ? state.HudTick(context, nowMilliseconds, dtSeconds) : (SourceNoticeHudEffect?)null;
        public bool ClearBigNoteLikeDropSource()
        {
            if (!Current()) return false;
            state.ClearBigNoteLikeDropSource(); return true;
        }
        // Pure with respect to notice timers, but rejects/terminally retires stale owner.
        public bool TrySnapshot(out SourceNoticeSnapshot? snapshot)
        {
            snapshot = Current() ? state.Snapshot : null; return snapshot != null;
        }
        public void Retire() { retired = true; }
        public void Dispose() => Retire();
    }
}
