#nullable enable
using System;
namespace Qub3.Native.ArrivalAssist
{
    public enum ScopedArrivalDispatchStatus
    {
        Unknown = 0, AwaitingKnownFacts = 1, NoWrite = 2, CenterMessage = 3,
        AlreadyConsumed = 4, Retired = 5
    }
    public readonly struct ScopedArrivalDispatchResult
    {
        public ScopedArrivalDispatchStatus Status { get; }
        public SourceArrivalCenterMessage? Message { get; }
        internal ScopedArrivalDispatchResult(ScopedArrivalDispatchStatus status, SourceArrivalCenterMessage? message)
        { Status = status; Message = message; }
    }
    /// <summary>
    /// Optional native ownership/one-shot shell, NOT original browser policy.
    /// The caller owns scheduling and must call DispatchDue only after the original
    /// 700ms callback is due. No clock, Update, coroutine, callback queue or Host hook.
    /// Bind one instance to one accepted owner; false permanently retires it.
    /// Unknown callback facts withhold dispatch without consuming it. A known
    /// sector mismatch consumes the original one-shot callback without writing.
    /// </summary>
    public sealed class ScopedSourceArrival : IDisposable
    {
        readonly SourceArrivalCallbackPlan plan;
        readonly Func<bool> ownerIsCurrent;
        bool consumed, retired;
        public int DelayMilliseconds => plan.DelayMilliseconds;
        public bool IsConsumed => consumed;
        public bool IsRetired => retired;
        public ScopedSourceArrival(SourceArrivalCallbackPlan callbackPlan, Func<bool> currentOwner)
        {
            plan = callbackPlan ?? throw new ArgumentNullException(nameof(callbackPlan));
            ownerIsCurrent = currentOwner ?? throw new ArgumentNullException(nameof(currentOwner));
        }
        public ScopedArrivalDispatchResult DispatchDue(SourceArrivalKnown<string?> currentSector,
            SourceArrivalKnown<SourceArrivalMetadata> currentMetadata = default,
            SourceArrivalKnown<SourceArrivalKeyLabels> currentKeyLabels = default)
        {
            if (retired) return Result(ScopedArrivalDispatchStatus.Retired);
            if (!ownerIsCurrent()) { retired = true; return Result(ScopedArrivalDispatchStatus.Retired); }
            if (consumed) return Result(ScopedArrivalDispatchStatus.AlreadyConsumed);
            var result = plan.Evaluate(currentSector, currentMetadata, currentKeyLabels);
            if (result.Status == SourceArrivalCallbackStatus.Unknown)
                return Result(ScopedArrivalDispatchStatus.AwaitingKnownFacts);
            consumed = true;
            if (result.Status == SourceArrivalCallbackStatus.NoWrite)
                return Result(ScopedArrivalDispatchStatus.NoWrite);
            return new ScopedArrivalDispatchResult(ScopedArrivalDispatchStatus.CenterMessage, result.Message);
        }
        static ScopedArrivalDispatchResult Result(ScopedArrivalDispatchStatus status)
            => new ScopedArrivalDispatchResult(status, null);
        public void Retire() { retired = true; }
        public void Dispose() => Retire();
    }
}
