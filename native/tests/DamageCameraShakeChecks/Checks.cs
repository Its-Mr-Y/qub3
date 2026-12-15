using System;
using Qub3.UnityClient;

sealed class Checks
{
    static void Yes(bool ok, string label) { if (!ok) throw new Exception(label); }
    static void Near(double actual, double expected, string label) => Yes(Math.Abs(actual - expected) < 1e-10, label);
    static void Main()
    {
        var a = new DamageCameraShake();
        var b = new DamageCameraShake();
        var s = new DamageCameraShake.Scope(12, 88, 4, 9, 2);
        DamageCameraShake.Offset Step(DamageCameraShake model, int hp, int shield, bool damage = false,
            bool cockpit = false, bool active = true, bool reduced = false, double dt = 0.016) =>
            model.Frame(s, active, damage, hp, shield, dt, cockpit, reduced);
        Step(a, 100, 100); Step(b, 100, 100);
        Near(a.Intensity, 0, "no initial/replayed damage");
        Step(a, 99, 100); Step(b, 99, 100);
        Near(a.Intensity, 0, "unaccepted damage must not shake");
        var chase = Step(a, 50, 100, true, dt: 0);
        var chase2 = Step(b, 50, 100, true, dt: 0);
        Near(a.Intensity, 49.0 / 250, "damage / 250 source magnitude");
        Near(chase.X, chase2.X, "deterministic X"); Near(chase.Y, chase2.Y, "deterministic Y");
        Yes(Math.Abs(chase.X) <= a.Intensity * .6 && Math.Abs(chase.Y) <= a.Intensity * .6,
            "chase offset bounded");
        a.Frame(s, true, true, 0, 0, 0, false, false);
        Near(a.Intensity, (49.0 + 150) / 250, "additive own damage");
        a.Frame(s, true, true, 0, 0, 0, false, false);
        Near(a.Intensity, 199.0 / 250, "same snapshot cannot pulse twice");
        a.Frame(s, true, true, 0, 0, 0, false, false);
        a.Frame(s, true, true, 0, 0, 0, false, false);
        a.Frame(s, true, true, 0, 0, 0, false, false);
        a.Frame(s, true, true, 0, 0, 0, false, false);
        a.Frame(s, true, true, 0, 0, 0, false, false);
        Near(a.Intensity, 199.0 / 250, "damage cannot grow without new loss");
        a.Frame(s, true, true, 0, 0, .1, false, false);
        Near(a.Intensity, 199.0 / 250 - .25, "source intensity decay");
        a.Frame(s, true, true, 0, 0, 10, false, false);
        Near(a.Intensity, 0, "long resume frame clears stale pulse");
        a.Frame(s, true, true, 0, 0, 0, false, false);
        Near(a.Intensity, 0, "resume seeds health without replay");
        var max = new DamageCameraShake();
        max.Frame(s, true, false, 2000, 0, 0, false, false);
        var maxOffset = max.Frame(s, true, true, 0, 0, 0, false, false);
        Near(max.Intensity, 1, "source intensity capped");
        Yes(Math.Abs(maxOffset.X) <= .6 && Math.Abs(maxOffset.Y) <= .6, "source chase envelope");
        var cockpitModel = new DamageCameraShake();
        cockpitModel.Frame(s, true, false, 2000, 0, 0, true, false);
        var cockpit = cockpitModel.Frame(s, true, true, 0, 0, 0, true, false);
        Near(cockpit.X, maxOffset.X / 3, "cockpit X uses source 0.2/0.6 ratio");
        Near(cockpit.Y, maxOffset.Y / 3, "cockpit Y uses source 0.2/0.6 ratio");
        var cleared = max.Frame(s, false, true, 0, 0, 0, false, false);
        Near(max.Intensity, 0, "menu/death/freecam/terminal reset");
        Near(cleared.X, 0, "no offset when disabled");
        max.Frame(s, true, true, 0, 0, 0, false, false);
        Near(max.Intensity, 0, "resume cannot replay stale damage");
        max.Frame(s, true, false, 100, 100, 0, false, false);
        max.Frame(s, true, true, 50, 50, 0, false, false);
        Yes(max.Intensity > 0, "new scoped damage produces pulse");
        max.Frame(new DamageCameraShake.Scope(12, 89, 4, 9, 2), true, true,
            30, 30, 0, false, false);
        Near(max.Intensity, 0, "sector epoch resets pulse without first-frame damage");
        max.Frame(s, true, true, 0, 0, 0, false, true);
        Near(max.Intensity, 0, "reduced motion disables and retires pulse");
        max.Frame(s, true, false, 100, 100, 0, false, false);
        max.Frame(s, true, true, -1, 10, 0, false, false);
        Near(max.Intensity, 0, "invalid health resets pulse");
        Console.WriteLine("damage camera shake offset/lifecycle checks: pass");
    }
}
