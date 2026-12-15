using System;
using Qub3.Native;

static class P
{
    static int fail;
    static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }
    static int Count(double? siege, double? repair, double? bulwark, int color = -1)
    {
        var f = new SourceStatusParticleField(new Random(3));
        var actor = new object();
        for (int i = 0; i < 200; i++)
        {
            f.BeginFrame(.016);
            f.Offer(5, actor, 1, 2, 0, 3, "g", 0, true, true, 4, null, new V3(0, 0, 0), new V3(0, 0, 1), false,
                siege, repair, bulwark);
            f.EndFrame();
        }
        int n = 0;
        for (int i = 0; i < f.Count; i++) if (color < 0 || f.Get(i).Color == color) n++;
        return n;
    }
    static int Main()
    {
        Ok(Count(null, null, null) == 0, "no flags: no status particles");
        Ok(Count(1, null, null, 0xff9a3d) > 0, "remote siege flag: orange cubes");
        Ok(Count(null, 1, null, 0x6dffa0) > 0, "remote repair flag: green cubes");
        Ok(Count(null, null, 1, 0x5fb4ff) > 0, "remote bulwark flag: blue cubes");
        Ok(Count(null, 1, 1, 0x6dffa0) == 0 && Count(null, 1, 1, 0x5fb4ff) > 0, "bulwark overrides repair color");
        return fail;
    }
}
