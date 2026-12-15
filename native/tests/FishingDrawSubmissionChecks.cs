using System;
using Qub3.Native.ProposedFishing;

internal static class FishingDrawSubmissionChecks
{
    static int cases;
    static void Require(bool ok, string description)
    {
        cases++;
        if (!ok) throw new InvalidOperationException(description);
    }
    static int Main()
    {
        var draw = new FishingDrawSubmissionReceipt();
        var actor = new object(); var line = new object();
        Require(!draw.Read(100, actor, line).HasCurrentSubmission, "not begun has no receipt");
        draw.Begin(100, actor, line);
        Require(!draw.Read(100, actor, line).HasCurrentSubmission, "desired state is not a submission");
        draw.AfterNearSubmission(100, 0);
        Require(draw.Read(100, actor, line).NearSubmittedLinks == 0, "zero links are not drawn");
        draw.AfterFarRendererUpdate(100, false, 9);
        Require(!draw.Read(100, actor, line).HasCurrentSubmission, "disabled far renderer is not a draw");
        draw.AfterFarRendererUpdate(100, true, 1);
        Require(draw.Read(100, actor, line).FarEnabledVertices == 0, "one far vertex is not a line");
        draw.AfterNearSubmission(100, 4);
        Require(draw.Read(100, actor, line).NearSubmittedLinks == 4, "positive near submission");
        Require(!draw.Read(101, actor, line).HasCurrentSubmission, "prior frame cannot prove current draw");
        Require(!draw.Read(100, new object(), line).HasCurrentSubmission, "wrong actor cannot prove draw");
        Require(!draw.Read(100, actor, new object()).HasCurrentSubmission, "wrong line cannot prove draw");
        draw.Begin(101, actor, line);
        Require(!draw.Read(101, actor, line).HasCurrentSubmission, "same identity next frame needs new draw");
        draw.AfterFarRendererUpdate(101, true, 2);
        var far = draw.Read(101, actor, line);
        Require(far.NearSubmittedLinks == 0 && far.FarEnabledVertices == 2 && far.HasCurrentSubmission,
            "far enabled renderer + two vertices; near retired");
        draw.Begin(101, actor, new object());
        Require(!draw.Read(101, actor, line).HasCurrentSubmission, "same-frame line replacement retires prior line");
        draw.Begin(102, new object(), line);
        Require(!draw.Read(102, actor, line).HasCurrentSubmission, "actor replacement retires prior actor");
        draw.AfterNearSubmission(101, 14);
        draw.AfterFarRendererUpdate(101, true, 14);
        Require(!draw.Read(102, actor, line).HasCurrentSubmission, "old frame updates cannot revive receipt");
        Console.WriteLine("FishingDrawSubmissionChecks PASS " + cases + " actual compiled helper checks");
        return 0;
    }
}
