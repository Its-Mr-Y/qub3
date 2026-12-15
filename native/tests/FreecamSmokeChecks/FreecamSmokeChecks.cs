using System;
using Qub3.Native;

internal static class FreecamSmokeChecks
{
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static void Main()
    {
        string url = "http://127.0.0.1:18092";
        string[] good = { "QUB3", "--native-server", url, "--native-sectors", "--native-freecam-smoke", "--profile-native" };
        bool Admit(string[] a, string e = null, bool cap = true, bool started = true, bool prior = false) =>
            NativeFreecamSmokeGuard.Admit(a, e ?? url, cap, started, prior);
        Check(Admit(good), "explicit unique 1.3 admission");
        Check(!Admit(good, cap: false) && !Admit(good, started: false) && !Admit(good, prior: true),
            "no early authentication or mismatched requested capability");
        Check(!Admit(good, "http://127.0.0.1:18093"), "parsed endpoint mismatch");
        Check(Admit(good, url + "/"), "host-normalized root slash admitted");
        Check(!Admit(good, url + "//") && !Admit(good, url + "/extra"), "only the single root slash is equal");
        void Refuse(params string[] a) => Check(!Admit(a), "bad flags admitted: " + string.Join(" ", a));
        Refuse("QUB3", "--native-sectors", "--native-freecam-smoke");
        Refuse("QUB3", "--native-server", url, "--native-freecam-smoke");
        Refuse("QUB3", "--native-server", url, "--native-sectors", "--native-freecam-smoke", "--native-freecam-smoke");
        Refuse("QUB3", "--native-server", url, "--native-server", url, "--native-sectors", "--native-freecam-smoke");
        Refuse("QUB3", "--native-server", url, "--native-sectors", "--native-sectors", "--native-freecam-smoke");
        foreach (var extra in new[] { "--native-combat", "--native-social", "--native-matches", "--native-smoke", "--native-remote-check", "--native-notice-check" })
            Refuse("QUB3", "--native-server", url, "--native-sectors", "--native-freecam-smoke", extra);
        foreach (string bad in new[] { "http://127.0.0.1:18080", "https://127.0.0.1:18092", "http://localhost:18092",
            "http://127.0.0.1:18092/extra", "http://127.0.0.1:18092@evil", "http://127.0.0.1:0" })
            Check(!NativeFreecamSmokeGuard.Admit(new[] { "QUB3", "--native-server", bad,
                "--native-sectors", "--native-freecam-smoke" }, bad, true, true, false), "external endpoint admitted");
        bool Scope(int sg = 2, int em = 7, long ee = 43, int os = 5, long seq = 60, long ack = 55,
            bool ready = true, bool hidden = false) => NativeFreecamSmokeGuard.Scope(2, sg, 7, em, 43,
                ee, 5, 2, 7, 43, os, ready, ready, hidden, seq, ack);
        Check(Scope(), "private current own/ACK scope");
        Check(!Scope(sg: 1) && !Scope(em: 8) && !Scope(ee: 44) && !Scope(os: 6)
            && !Scope(seq: 0) && !Scope(ack: 0) && !Scope(ack: 61) && !Scope(ready: false)
            && !Scope(hidden: true), "stale generation/mid/epoch/spawn/ACK/own admitted");
        var neutral = SourceFreecam.Neutral(true, false);
        Check(NativeFreecamSmokeGuard.Neutral(neutral, true, false), "source neutral");
        neutral.FirePrimary = true;
        Check(!NativeFreecamSmokeGuard.Neutral(neutral, true, false), "fire cannot leak");
        neutral = SourceFreecam.Neutral(false, true); neutral.Strafe = .1;
        Check(!NativeFreecamSmokeGuard.Neutral(neutral, false, true), "ship axis cannot leak");
        neutral = SourceFreecam.Neutral(false, true);
        Check(!NativeFreecamSmokeGuard.Neutral(neutral, false, false), "gear must be retained");
        Check(NativeFreecamSmokeGuard.DispatchedAfterStep(42, 42, 42, 41, 42), "post-step draw");
        Check(!NativeFreecamSmokeGuard.DispatchedAfterStep(42, 41, 42, 41, 42)
            && !NativeFreecamSmokeGuard.DispatchedAfterStep(42, 42, 43, 41, 42)
            && !NativeFreecamSmokeGuard.DispatchedAfterStep(42, 42, 42, 42, 42),
            "pre-step / stale-draw / synthetic sequence must fail");
        // Actual Core: ordinary menu/fire-disabled command metadata is not a wire fire
        // receipt. The build8 refusal did NOT record which field failed; do not infer
        // that this is its cause or weaken the strict freecam neutral predicate.
        var denied = FireInput.Sample(new FireButtons(), false, Q4.Identity, 12345);
        var menuCommand = SourceFreecam.Neutral(false, false);
        menuCommand.FireTimeMs = denied.ClientMilliseconds;
        menuCommand.FireAimPrimary = denied.AimPrimary;
        menuCommand.FireAimSecondary = denied.AimSecondary;
        Check(!denied.Primary && !denied.Secondary && menuCommand.FireTimeMs == 12345
            && !NativeFreecamSmokeGuard.Neutral(menuCommand, false, false)
            && menuCommand.Wire().Count == 9 && (menuCommand.Flags & 64) == 64,
            "menu metadata is non-wire but strict freecam predicate still rejects it");
#if MENU_SMOKE_PROBE
        // The extracted PRODUCTION observer method is compiled with the actual Core.
        Check(Qub3.UnityClient.MenuNeutralProbe.Run(menuCommand, false, false),
            "menu-only non-wire finite time accepted, strict freecam guard unchanged");
        void RefuseMenu(Command c, string reason) => Check(!Qub3.UnityClient.MenuNeutralProbe.Run(c, false, false), reason);
        var altered = menuCommand; altered.FirePrimary = true; RefuseMenu(altered, "primary fire leaked");
        altered = menuCommand; altered.FireSecondary = true; RefuseMenu(altered, "secondary fire leaked");
        altered = menuCommand; altered.FishingTool = true; RefuseMenu(altered, "fishing tool leaked");
        altered = menuCommand; altered.MiningTool = true; RefuseMenu(altered, "mining tool leaked");
        altered = menuCommand; altered.SkillMask = 4; RefuseMenu(altered, "skill leaked");
        altered = menuCommand; altered.Yaw = .01; RefuseMenu(altered, "yaw leaked");
        altered = menuCommand; altered.Strafe = .01; RefuseMenu(altered, "strafe leaked");
        altered = menuCommand; altered.Throttle = .01; RefuseMenu(altered, "throttle leaked");
        altered = menuCommand; altered.Boost = true; RefuseMenu(altered, "boost leaked");
        altered = menuCommand; altered.Stop = true; RefuseMenu(altered, "stop leaked");
        altered = menuCommand; altered.Brake = false;
        Check(Qub3.UnityClient.MenuNeutralProbe.Run(altered, false, false), "ordinary menu does not require brake");
        altered = menuCommand; altered.EngineOff = true; RefuseMenu(altered, "engine toggle leaked");
        altered = menuCommand; altered.GearDown = true; RefuseMenu(altered, "gear toggle leaked");
        altered = menuCommand; altered.FireTimeMs = -1; RefuseMenu(altered, "negative timestamp");
        altered = menuCommand; altered.FireTimeMs = double.NaN; RefuseMenu(altered, "NaN timestamp");
        altered = menuCommand; altered.FireTimeMs = double.PositiveInfinity; RefuseMenu(altered, "infinite timestamp");
        Console.WriteLine("PASS extracted actual observer menu predicate: metadata only, 16 action/flag/time negatives");
#endif
        Console.WriteLine("freecam smoke guards: admission, negative flags, scope, neutrality, post-step dispatch PASS");
    }
}
