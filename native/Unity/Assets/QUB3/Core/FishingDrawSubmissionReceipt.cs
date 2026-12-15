#if DEVELOPMENT_BUILD || UNITY_EDITOR
namespace Qub3.Native.ProposedFishing
{
    // Developer observation only: the caller records near links AFTER the actual Unity draw call.
    // Not GPU pixel visibility, shader correctness, or a prediction of the server's outcome.
    public sealed class FishingDrawSubmissionReceipt
    {
        public int Frame { get; private set; } = -1;
        public int NearSubmittedLinks { get; private set; }
        public int FarEnabledVertices { get; private set; }
        object actor, line;

        public void Begin(int frame, object currentActor, object currentLine)
        {
            Frame = frame; actor = currentActor; line = currentLine;
            NearSubmittedLinks = FarEnabledVertices = 0;
        }
        public void AfterNearSubmission(int frame, int submittedLinks)
        {
            if (frame == Frame && submittedLinks > 0) NearSubmittedLinks = submittedLinks;
        }
        public void AfterFarRendererUpdate(int frame, bool enabled, int drawCount)
        {
            if (frame == Frame && enabled && drawCount >= 2) FarEnabledVertices = drawCount;
        }
        public FishingDrawSubmissionSnapshot Read(int frame, object currentActor, object currentLine)
        {
            if (frame != Frame || currentActor == null || currentLine == null
                || !object.ReferenceEquals(actor, currentActor) || !object.ReferenceEquals(line, currentLine))
                return new FishingDrawSubmissionSnapshot(frame, 0, 0);
            return new FishingDrawSubmissionSnapshot(Frame, NearSubmittedLinks, FarEnabledVertices);
        }
    }
    // Passive draw-path triage. Not a submission: only the AFTER-draw receipt above
    // can attest either Unity path. The view writes once per attempted own draw and
    // reads through the same current scope/actor/line gate as OwnRopeReceiptForSmoke.
    public enum FishingDrawRefusal
    {
        None, SceneCaptureRejected, SceneRocksRetired, OwnActorOrLineChanged,
        OwnRopeRemoved, RouteBlocked, GroupHidden, NoDrawableGeometry
    }
    public sealed class FishingDrawRefusalReceipt
    {
        int frame = -1;
        object actor, line;
        FishingDrawRefusal reason;
        public void Retire() { frame = -1; actor = line = null; reason = FishingDrawRefusal.None; }
        public void Begin(int currentFrame, object currentActor, object currentLine)
        {
            frame = currentFrame; actor = currentActor; line = currentLine;
            reason = FishingDrawRefusal.None;
        }
        public void Record(int currentFrame, FishingDrawRefusal value)
        {
            if (frame == currentFrame) reason = value;
        }
        public FishingDrawRefusal Read(int currentFrame, object currentActor, object currentLine)
        {
            if (frame != currentFrame || currentActor == null || currentLine == null
                || !object.ReferenceEquals(actor, currentActor) || !object.ReferenceEquals(line, currentLine))
                return FishingDrawRefusal.None;
            return reason;
        }
    }
    public readonly struct FishingDrawSubmissionSnapshot
    {
        public readonly int Frame, NearSubmittedLinks, FarEnabledVertices;
        public bool HasCurrentSubmission => NearSubmittedLinks > 0 || FarEnabledVertices >= 2;
        public FishingDrawSubmissionSnapshot(int frame, int near, int far)
        {
            Frame = frame; NearSubmittedLinks = near; FarEnabledVertices = far;
        }
    }
}
#endif
