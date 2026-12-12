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
