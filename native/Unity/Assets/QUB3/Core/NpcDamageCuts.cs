using System;

namespace Qub3.Native
{
    // Browser cutSet(hull, stage) = first floor(len * 0.1 * stage) entries of the hull cut order.
    // Returns the half-open index range of cuts newly removed going prevStage -> stage.
    public static class NpcDamageCuts
    {
        public static void NewRange(int cutCount, int prevStage, int stage, out int from, out int to)
        {
            from = (int)Math.Floor(cutCount * .1 * Math.Max(0, prevStage));
            to = Math.Min(cutCount, (int)Math.Floor(cutCount * .1 * Math.Max(0, stage)));
            if (to < from) to = from;
        }
    }
}
