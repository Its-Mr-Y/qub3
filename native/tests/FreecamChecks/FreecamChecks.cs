using System;
using Qub3.Native;

internal static class FreecamChecks
{
    static void Check(bool ok, string name)
    {
        if (!ok)
            throw new Exception(name);
    }

    static bool Near(double a, double b, double eps = 1e-9) => Math.Abs(a - b) <= eps;

    static int Main(string[] args)
    {
        var f = new SourceFreecam();
        var ship0 = new V3(120, -40, 310);
        var rot0 = Q4.EulerXYZ(new V3(.2, .6, 0));

        Check(!f.Start(false, ship0, rot0, 3.8, 1, 100L, 2, 3, "hub") && !f.Active,
            "admission gate rejects un-admitted freecam entry");

        Check(f.Start(true, ship0, rot0, 3.8, 1, 100L, 2, 3, "hub") && f.Active,
            "admitted freecam starts active");
        Check(f.SameScope(1, 100L, 2, 3, "hub"), "scope matches initial launch scope");
        Check(!f.SameScope(2, 100L, 2, 3, "hub"), "generation mismatch fails scope");
        Check(!f.SameScope(1, 101L, 2, 3, "hub"), "epoch mismatch fails scope");
        Check(!f.SameScope(1, 100L, 9, 3, "hub"), "mid mismatch fails scope");
        Check(!f.SameScope(1, 100L, 2, 4, "hub"), "spawn mismatch fails scope");
        Check(!f.SameScope(1, 100L, 2, 3, "sec1"), "sector mismatch fails scope");
        Check(f.Distance >= SourceFreecam.MinDistance && f.Distance <= SourceFreecam.MaxDistance,
            "initial orbit distance inside bounds");
        Check(Near((f.Position - ship0).Length, f.Distance),
            "initial camera sits on sphere around ship");
        Check(Near(f.Roll, 0), "orbit roll starts level");

        double startDist = f.Distance;
        f.Zoom(double.NaN);
        f.Zoom(double.PositiveInfinity);
        Check(Near(f.Distance, startDist), "zoom ignores non-finite notches");

        for (int i = 0; i < 40; i++) f.Zoom(1);
        Check(Near(f.Distance, SourceFreecam.MinDistance), "zoom in clamps at MinDistance");
        Check(Near((f.Position - ship0).Length, SourceFreecam.MinDistance),
            "zoom in keeps camera locked on ship sphere");

        for (int i = 0; i < 40; i++) f.Zoom(-1);
        Check(Near(f.Distance, SourceFreecam.MaxDistance), "zoom out clamps at MaxDistance");
        Check(Near((f.Position - ship0).Length, SourceFreecam.MaxDistance),
            "zoom out keeps camera locked on ship sphere");

        f.Zoom(12); // back to intermediate orbit radius
        double orbitRadius = f.Distance;
        double yaw0 = f.Yaw, pitch0 = f.Pitch;
        f.MouseLook(150, -80, 1, false);
        Check(!Near(f.Yaw, yaw0, 1e-4) && !Near(f.Pitch, pitch0, 1e-4),
            "MouseLook orbits yaw and pitch");
        Check(Near((f.Position - ship0).Length, orbitRadius),
            "MouseLook preserves orbit radius around ship");

        double pBeforeInv = f.Pitch;
        f.MouseLook(0, 50, 1, true);
        double deltaInverted = f.Pitch - pBeforeInv;
        f.MouseLook(0, 50, 1, false);
        double deltaNormal = f.Pitch - (pBeforeInv + deltaInverted);
        Check(deltaInverted > 0 && deltaNormal < 0, "MouseLook invert flag reverses vertical pitch");

        f.MouseLook(0, -100000, 1, false);
        Check(f.Pitch <= Math.PI * .48 + 1e-9, "MouseLook clamps upper pitch before gimbal flip");
        f.MouseLook(0, 100000, 1, false);
        Check(f.Pitch >= -Math.PI * .48 - 1e-9, "MouseLook clamps lower pitch before gimbal flip");

        // Zero stick update tracks ship movement exactly with zero free-fly drift.
        V3 offsetBeforeMove = f.Position - ship0;
        var ship1 = new V3(420, 115, -80);
        f.Update(ship1, .5, 0, 0, 1, false);
        Check(Near((f.Target - ship1).Length, 0), "Update moves orbit center to current ship position");
        Check(Near(((f.Position - ship1) - offsetBeforeMove).Length, 0),
            "zero stick leaves orbit offset unchanged when ship moves");

        // Right-stick look orbits around ship smoothly and matches smoke test expectations.
        V3 camBeforeStick = f.Position;
        for (int i = 0; i < 42; i++)
            f.Update(ship1, 1.0 / 30.0, .55, -.35, 1, false);
        Check((f.Position - camBeforeStick).Length > 10,
            "right-stick orbit sweeps camera past smoke threshold while centered on ship");
        Check(Near((f.Position - ship1).Length, orbitRadius),
            "right-stick orbit preserves orbit radius around ship");

        f.Update(ship1, double.NaN, .5, .5, 1, false);
        f.Update(ship1, .1, double.NaN, 0, 1, false);
        Check(Near((f.Position - ship1).Length, orbitRadius),
            "non-finite Update inputs cannot corrupt orbit");

        SourceFreecam.Dead(.05, .1, .15, out double deadX, out double deadY);
        Check(Near(deadX, 0) && Near(deadY, 0), "Dead zeroes stick input inside deadzone");
        SourceFreecam.Dead(.6, 0, .15, out double liveX, out double liveY);
        Check(liveX > .35 && liveX < .45 && Near(liveY, 0), "Dead scales stick input outside deadzone");

        f.Stop();
        Check(!f.Active, "Stop deactivates freecam");
        f.Zoom(2);
        f.MouseLook(100, 100, 1, false);
        f.Update(new V3(999, 999, 999), 1, 1, 1, 1, false);
        Check(!f.Active, "Zoom, MouseLook, Update remain inactive after Stop");

        Console.WriteLine("PASS orbit-locked SourceFreecam checks");
        return 0;
    }
}
