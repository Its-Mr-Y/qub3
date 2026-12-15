using System;
using Qub3.UnityClient;

static class Checks
{
    static int fail;
    static void T(bool ok, string name) { if (!ok) { fail++; Console.WriteLine("FAIL " + name); } }
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-9;

    static int Main()
    {
        var R = typeof(ShipEnhancedEngineFlameRules);
        T(ShipEnhancedEngineFlameRules.Visible(true, true, true, false, 1000, false, 0.5), "all gates pass");
        T(!ShipEnhancedEngineFlameRules.Visible(false, true, true, false, 1000, false, 0.5), "setting off");
        T(!ShipEnhancedEngineFlameRules.Visible(true, false, true, false, 1000, false, 0.5), "dead");
        T(!ShipEnhancedEngineFlameRules.Visible(true, true, false, false, 1000, false, 0.5), "hidden");
        T(!ShipEnhancedEngineFlameRules.Visible(true, true, true, true, 1000, false, 0.5), "cloaked");
        T(!ShipEnhancedEngineFlameRules.Visible(true, true, true, false, 1440000, false, 0.5), "distance == 1200m excluded");
        T(ShipEnhancedEngineFlameRules.Visible(true, true, true, false, 1439999, false, 0.5), "just inside 1200m");
        T(!ShipEnhancedEngineFlameRules.Visible(true, true, true, false, 1000, true, 0.5), "engine off");
        T(!ShipEnhancedEngineFlameRules.Visible(true, true, true, false, 1000, false, null), "unknown throttle hides");
        T(ShipEnhancedEngineFlameRules.Visible(true, true, true, false, 1000, false, 0.0), "zero throttle still shows");
        T(Near(ShipEnhancedEngineFlameRules.Width(1, false), 0.18), "width min");
        T(Near(ShipEnhancedEngineFlameRules.Width(100, false), 2), "width max");
        T(Near(ShipEnhancedEngineFlameRules.Width(10, true), 1.25), "width boost");
        T(Near(ShipEnhancedEngineFlameRules.Length(10, 0, false), 1), "len idle");
        T(Near(ShipEnhancedEngineFlameRules.Length(10, 1, false), 4), "len full thr");
        T(Near(ShipEnhancedEngineFlameRules.Length(10, 1, true), 7.5), "len boost");
        T(Near(ShipEnhancedEngineFlameRules.Length(10, 5, false), 4), "throttle clamped");
        T(Near(ShipEnhancedEngineFlameRules.Length(0.2, 1, false), 0.4), "size.z floor 1");
        Console.WriteLine(fail == 0 ? "OK" : "FAILED " + fail);
        return fail == 0 ? 0 : 1;
    }
}
