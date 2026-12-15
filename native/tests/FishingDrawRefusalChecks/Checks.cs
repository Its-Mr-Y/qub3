using System;
using Qub3.Native.ProposedFishing;

internal static class FishingDrawRefusalChecks
{
    static int assertions;
    static void Check(bool ok, string why)
    {
        assertions++;
        if (!ok) throw new InvalidOperationException(why);
    }
    static int Main()
    {
        var receipt = new FishingDrawRefusalReceipt();
        var draw = new FishingDrawSubmissionReceipt();
        object actor = new object(), line = new object();
        Check(receipt.Read(9, actor, line) == FishingDrawRefusal.None, "no attempt");
        receipt.Begin(9, actor, line);
        draw.Begin(9, actor, line);
        receipt.Record(8, FishingDrawRefusal.NoDrawableGeometry);
        Check(receipt.Read(9, actor, line) == FishingDrawRefusal.None, "wrong frame cannot claim submission");
        receipt.Record(9, FishingDrawRefusal.SceneCaptureRejected);
        Check(receipt.Read(9, actor, line) == FishingDrawRefusal.SceneCaptureRejected
              && !draw.Read(9, actor, line).HasCurrentSubmission, "failed capture is not draw");
        Check(receipt.Read(10, actor, line) == FishingDrawRefusal.None, "stale frame");
        Check(receipt.Read(9, new object(), line) == FishingDrawRefusal.None, "wrong actor");
        Check(receipt.Read(9, actor, new object()) == FishingDrawRefusal.None, "wrong line");
        receipt.Begin(9, actor, new object());
        Check(receipt.Read(9, actor, line) == FishingDrawRefusal.None, "same-frame replacement");
        receipt.Begin(10, actor, line);
        receipt.Record(10, FishingDrawRefusal.RouteBlocked);
        Check(receipt.Read(10, actor, line) == FishingDrawRefusal.RouteBlocked
              && !draw.Read(10, actor, line).HasCurrentSubmission, "blocked route not accepted draw");
        receipt.Retire(); // view Clear on world, generation, MID, epoch or spawn change
        Check(receipt.Read(10, actor, line) == FishingDrawRefusal.None, "scope retired");
        receipt.Begin(11, actor, line);
        receipt.Record(11, FishingDrawRefusal.None); // status alone must not change AFTER-call receipt
        Check(!draw.Read(11, actor, line).HasCurrentSubmission, "diagnostic never mints draw receipt");
        Console.WriteLine("PASS fishing refusal diagnostics " + assertions + " typed checks");
        return 0;
    }
}
