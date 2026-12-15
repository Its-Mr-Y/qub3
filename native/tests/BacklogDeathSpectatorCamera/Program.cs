using System;
using Qub3.Native;

class SpectatorChecks
{
    static int cases;
    static void Check(bool yes, string why) { cases++; if (!yes) throw new Exception(why); }
    static bool Near(double a, double b, double e = 1e-8) => Math.Abs(a - b) < e;
    static readonly SpectatorScope S = new SpectatorScope(12, 777, 44, 9, 2, 1);
    static readonly V3 Death = new V3(10, 20, 30);
    static SpectatorActor A(int id, int team, long order, bool alive = true, bool hidden = false,
        int gen = 12, long epoch = 777, int mid = 44, int spawn = 1, int poseSpawn = 1,
        bool pose = true, string name = "Same name", double r = 10) =>
        new SpectatorActor(id, team, gen, epoch, mid, spawn, poseSpawn, order, alive, hidden, pose,
            name, "Scout", new V3(100, 5, -25), Q4.Identity, r);
    static DeathSpectatorCameraPolicy Begin(int killer = 5)
    {
        var c = new DeathSpectatorCameraPolicy();
        Check(c.Begin(S, true, Death, Q4.Identity, killer, killer == 0 ? 0 : 1, killer == 0 ? 0 : 2, killer == 0 ? -1 : 1,
            killer == 0 ? null : "Same name", killer == 0 ? null : "Scout",
            killer == 0 ? null : "Laser", killer == 0 ? null : (Q4?)Q4.Identity), "admitted death");
        return c;
    }
    static SpectatorFrame Tick(DeathSpectatorCameraPolicy c, double dt, double clock,
        SpectatorActor[] actors, SpectatorScope scope = default, bool alive = false) =>
        c.Frame(scope.Valid ? scope : S, alive, true, dt, clock, new V3(1, 2, 3), actors);
    static void Main()
    {
        var actors = new[] { A(6, 1, 3), A(5, 0, 2), A(7, 1, 4) };
        var c = Begin();
        var f = Tick(c, .05, 2, actors);
        Check(f.Active && f.Orbit && f.TargetId == 0 && f.Label == "Killed by Same name · Scout · Laser", "first 1.2 orbit label");
        Check(Near(f.Position.X, 10 + Math.Cos(.6) * 45) && Near(f.Position.Y, 36)
            && Near(f.Position.Z, 30 + Math.Sin(.6) * 45) && Near(f.LookAt.X, 10), "global-scene-phase 45/+16 orbit");
        for (int i = 0; i < 23; i++) f = Tick(c, .05, 3, actors);
        Check(Near(c.DeathSeconds, 1.2) && !f.Orbit && f.TargetId == 5, "1.2 exact boundary: killer chase");
        double k = 1 - Math.Exp(-.05 * 8);
        Check(Near(f.Position.X, 1 + (100 - 1) * k)
            && Near(f.Position.Y, 2 + (5 + 11.7 - 2) * k)
            && Near(f.Position.Z, 3 + (-25 + 38.5 - 3) * k), "chase +radius and exp position easing");
        Check(f.Label.Contains("Laser") && c.KillSlot == 1, "known exact killer slot label");
        c.Click(true);
        f = Tick(c, .05, 3.1, actors);
        Check(c.DeathSeconds > 4.5 && c.SpectatorIndex == 1 && f.TargetId == 7
            && f.Label == "Spectating Same name · click to switch", "click cycles teammates by id not shared callsign");
        c.Click(true);
        Check(Tick(c, .05, 3.2, actors).TargetId == 6, "click wraps candidates in source insertion order");
        c.Click(false);
        Check(c.SpectatorIndex == 2, "non-admitted click ignored");
        c = Begin(); for (int i = 0; i < 24; i++) Tick(c, .05, 3, actors);
        Check(Tick(c, .05, 3, new[] { A(5, 0, 2, alive: false), A(6, 1, 3) }).TargetId == 6,
            "dead killer falls through to living teammate before 4.5");
        c.Click(true); c.Click(true);
        Check(Tick(c, .05, 3.3, new[] { A(6, 1, 3), A(7, 1, 4, alive: false), A(5, 0, 2) }).TargetId == 6,
            "removed teammate reselect by current source order");
        Check(Tick(c, .05, 4, new[] { A(6, 1, 3, hidden: true), A(5, 0, 2) }).Orbit,
            "hidden candidate never followed even if previous camera pose known");
        Check(Tick(c, .05, 4, new[] { A(6, 1, 3, poseSpawn: 0), A(5, 0, 2) }).Orbit,
            "stale remote spawn never followed");
        Check(Tick(c, .05, 4, new[] { A(6, 1, 3, pose: false) }).Orbit, "unknown remote pose falls back orbit");
        Check(Tick(c, .05, 4, new[] { A(6, 1, 3, gen: 11) }).Orbit, "other-generation remote pose rejected");
        Check(Tick(c, .05, 4, new[] { A(6, 1, 3, epoch: 778) }).Orbit, "other-epoch remote pose rejected");
        Check(Tick(c, .05, 4, new[] { A(6, 1, 3, mid: 43) }).Orbit, "other-match remote pose rejected");
        Check(Tick(c, .05, 4, new[] { A(6, 1, 3, name: "Same name"), A(9, 1, 5) }).TargetId == 6,
            "self must never be spectator candidate");
        c = Begin(); for (int i = 0; i < 24; i++) Tick(c, .05, 3, actors);
        Check(Tick(c, .05, 4, new[] { A(5, 0, 4, spawn: 1), A(6, 1, 3) }).TargetId == 6,
            "same numeric killer ID re-registered with new admission order is NOT killer");
        Check(Tick(c, .05, 4, new[] { A(5, 0, 2, spawn: 2), A(6, 1, 3) }).TargetId == 6,
            "same numeric killer ID new spawn is NOT previous killer");
        Check(Tick(c, .05, 4, new[] { A(6, 1, 3) }).TargetId == 6,
            "removed killer cannot resurrect by name lookup");
        c = Begin(); f = Tick(c, .05, 2, new[] { A(5, 0, 4), A(6, 1, 3) });
        Check(f.Orbit && f.Label == "", "replaced killer does not retain old caption in death orbit");
                c.Clear(); Check(!Tick(c, .05, 3, actors).Active, "clear stops output");
        c = Begin(0); f = Tick(c, .05, 2, Array.Empty<SpectatorActor>());
        Check(f.Orbit && f.Label == "", "no known killer/no teammates: orbit without invented label");
        for (int i = 0; i < 26; i++) f = Tick(c, .05, 2, Array.Empty<SpectatorActor>());
        Check(f.Orbit, "no teammate past 1.2 still orbit");
        Check(!Tick(c, .05, 3, actors, new SpectatorScope(13, 777, 44, 9, 2, 1)).Active && !c.Active,
            "generation reset clears spectator state");
        c = Begin(); Check(!Tick(c, .05, 3, actors, new SpectatorScope(12, 778, 44, 9, 2, 1)).Active,
            "epoch reset clears state");
        c = Begin(); Check(!Tick(c, .05, 3, actors, new SpectatorScope(12, 777, 45, 9, 2, 1)).Active,
            "match reset clears state");
        c = Begin(); Check(!Tick(c, .05, 3, actors, new SpectatorScope(12, 777, 44, 9, 3, 1)).Active,
            "new-spawn clears state");
        c = Begin(); Check(!Tick(c, .05, 3, actors, alive: true).Active,
            "revival clears state");
        c = Begin(); Check(!c.Frame(S, false, false, .016, 4, Death, actors).Active,
            "match end clears state");
        c = Begin(); double before = c.DeathSeconds;
        Check(!c.Frame(S, false, true, double.NaN, 4, Death, actors).Active
            && Near(c.DeathSeconds, before), "bad frame clock never advances death clock");
        var invalid = new DeathSpectatorCameraPolicy();
        Check(!invalid.Begin(S, false, Death, Q4.Identity, 0, 0, 0, -1, null, null, null, null), "must have accepted death");
        Check(invalid.Begin(S, true, Death, Q4.Identity, S.OwnShip, 0, 0, -1, "self", null, null, null)
            && invalid.KillerId == 0, "self-kill is accepted death but cannot chase self");
        Check(!invalid.Begin(S, true, new V3(double.NaN, 0, 0), Q4.Identity, 0, 0, 0, -1, null, null, null, null),
            "missing own death pose cannot fabricate death");
        Check(!DeathSpectatorCameraPolicy.Finite(new Q4(1e308,0,0,1)),
            "finite coordinates with overflowing quaternion norm cannot produce a pose");
        c = Begin(); var zeroFrame = Tick(c, 0, 7, actors);
        Check(zeroFrame.Active && Near(c.DeathSeconds, .016), "zero frame uses source .016 fallback");
        Console.WriteLine("PASS actual DeathSpectatorCameraPolicy " + cases + " scoped original-source checks");
    }
}
