using System;
using Qub3.Native;
static class Checks
{
    static int Main()
    {
        bool ok = SectorEdgeWarning.Active(true, true, 2950, 3000)
            && !SectorEdgeWarning.Active(true, true, 2900, 3000)
            && !SectorEdgeWarning.Active(false, true, 2999, 3000)
            && !SectorEdgeWarning.Active(true, false, 2999, 3000);
        Console.WriteLine(ok ? "Rim2Checks OK" : "Rim2Checks FAIL");
        return ok ? 0 : 1;
    }
}
