using System;
using System.Collections.Generic;
using Qub3.UnityClient;

partial class Program
{
    static int checks;

    static void Need(bool ok, string message)
    {
        checks++;
        if (!ok)
            throw new Exception(message);
    }

    static void Main()
    {
        int cases = 0;
        var heights = new HashSet<float>();
        for (int i = 48; i <= 720; i++)
        {
            heights.Add(i);
            heights.Add(i + .125f);
        }
        foreach (
            int n in new[]
            {
                35,
                48,
                57,
                59,
                77,
                79,
                101,
                121,
                125,
                165,
                169,
                209,
                210,
                211,
                385,
                409,
            }
        )
        {
            heights.Add(n);
            heights.Add(MathF.BitDecrement(n));
            heights.Add(MathF.BitIncrement(n));
        }
        foreach (float height in heights)
            for (int count = 0; count <= SectorNavigation.MaxGates; count++)
                foreach (bool arrival in new[] { false, true })
                {
                    if (height < 48)
                        continue; // unchanged real Draw entry guard
                    var old = OriginalBudget(count, arrival, height);
                    var plan = HudLayoutIntent.Navigation(count, arrival, height);
                    Need(plan.CanDraw, "lost valid Draw");
                    Need(old.rows == plan.GateRows, "changed gate admission at " + height);
                    Need(old.arrival == plan.ShowArrival, "changed arrival admission at " + height);
                    Need(
                        plan.Height <= height && plan.Height >= 28,
                        "panel clipped heading or exceeds budget"
                    );
                    double y = 30;
                    if (plan.ShowArrival)
                    {
                        Need(y + 22 <= plan.Height - 5, "arrival clipped");
                        y += 24;
                    }
                    for (int i = 0; i < plan.GateRows; i++)
                    {
                        Need(y + 42 <= plan.Height - 5, "gate clipped");
                        y += 44;
                    }
                    cases++;
                }
        Need(
            HudLayoutIntent.Navigation(4, false, 210).GateRows == 4,
            "base35 negative control: fourth gate lost"
        );
        Need(
            HudLayoutIntent.Navigation(0, true, 57).ShowArrival,
            "base35 negative control: arrival lost"
        );
        Need(
            HudLayoutIntent.Navigation(1, false, 210).Height == 77,
            "one gate panel should shrink from210 to77"
        );
        Need(
            HudLayoutIntent.Navigation(1, true, 210).Height == 101,
            "arrival plus one gate height"
        );
        Need(HudLayoutIntent.Navigation(0, false, 210).Height == 33, "empty panel height");
        foreach (
            double bad in new[]
            {
                double.NaN,
                double.PositiveInfinity,
                double.NegativeInfinity,
                -1,
                0,
                32.9,
            }
        )
            Need(!HudLayoutIntent.Navigation(1, true, bad).CanDraw, "invalid budget accepted");
        Need(!HudLayoutIntent.Navigation(-1, true, 210).CanDraw, "negative count");
        Need(!HudLayoutIntent.Navigation(9, true, 210).CanDraw, "excess count");
        Need(
            HudLayoutIntent.Navigation(8, true, 1e300).GateRows == 8,
            "huge finite budget overflow"
        );
        foreach (
            var viewport in new[]
            {
                (320, 180),
                (360, 640),
                (600, 600),
                (601, 600),
                (640, 360),
                (800, 600),
                (1024, 768),
                (1280, 720),
                (1920, 1080),
                (2560, 1080),
                (3840, 2160),
            }
        )
        {
            double scale = Math.Min(viewport.Item1 / 1280.0, viewport.Item2 / 720.0);
            double cargoBottom = HudLayoutIntent.CargoTop + HudLayoutIntent.CargoHeight;
            Need(HudLayoutIntent.NoticeTop(false) == 45, "Hub notice changed");
            Need(
                HudLayoutIntent.NoticeTop(true) - cargoBottom == 8,
                "notice/cargo logical overlap"
            );
            Need(
                Math.Abs((HudLayoutIntent.NoticeTop(true) - cargoBottom) * scale - 8 * scale)
                    < 1e-10,
                "logical/native coordinate confusion"
            );
        }
        Console.WriteLine(
            $"PASS {checks} actual installed HUD layout checks /{cases} original native Draw-admission cases /11 viewports; not actual GUI/font/pixel execution"
        );
    }
}
