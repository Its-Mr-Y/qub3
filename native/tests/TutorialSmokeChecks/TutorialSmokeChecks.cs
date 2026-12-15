using System;
using Qub3.Native;

internal static class TutorialSmokeChecks
{
    static int count;
    static readonly string Endpoint = "http://127.0.0.1:19050";
    static readonly string[] Good = { "--native-tutorial-smoke", "--native-tutorial", "--native-server",
        "http://127.0.0.1:19050", "--native-tutorial-smoke-account", "nativefixture" };
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
        count++;
    }
    static bool Admit(string[] args, string endpoint = null, bool tutorial = true, bool race = true,
        bool salvage = true, bool matches = true, bool social = true, bool mining = true,
        bool fishing = true, bool authenticated = false)
        => NativeTutorialSmokeGuard.Admit(args, endpoint ?? Endpoint, tutorial, race,
            salvage, matches, social, mining, fishing, authenticated);
    static string[] With(params string[] additional)
    {
        var result = new string[Good.Length + additional.Length];
        Good.CopyTo(result, 0); additional.CopyTo(result, Good.Length); return result;
    }
    static string[] Replace(int position, string value)
    { var result = (string[])Good.Clone(); result[position] = value; return result; }
    static void Main()
    {
        Check(Admit(Good), "literal-loopback-exact-opt-ins-fixture");
        Check(Admit(With("--native-tutorial-smoke-start-x", ".49",
            "--native-tutorial-smoke-start-y", ".38")), "optional-both-start-pointer-coordinates");
        Check(Admit(With("--native-tutorial-smoke-start-x", ".49",
            "--native-tutorial-smoke-start-y", ".38", "--native-tutorial-smoke-finish-x", ".14",
            "--native-tutorial-smoke-finish-y", ".26")), "optional-start-and-finish-pointer-coordinates");
        Check(!Admit(With("--native-tutorial-smoke-finish-x", ".14")), "missing-finish-y-coordinate-refused");
        Check(!Admit(Replace(0, "--native-tutorial-smoke-typo")), "missing-observer-opt-in");
        Check(!Admit(Replace(1, "--native-races")), "race-is-not-tutorial-capability12");
        Check(!Admit(Replace(3, "http://127.0.0.1:18080"), "http://127.0.0.1:18080"), "default-server-blocked");
        Check(!Admit(Good, "http://127.0.0.1:19051"), "host-argument-mismatch");
        Check(Admit(Good, Endpoint + "/"), "host-normalized-root-slash-admitted");
        Check(!Admit(Good, Endpoint + "//"), "double-slash-refused");
        Check(!Admit(Replace(3, "https://127.0.0.1:19050"), "https://127.0.0.1:19050"), "tls-not-explicit-http");
        Check(!Admit(Replace(3, "http://localhost:19050"), "http://localhost:19050"), "localhost-alias-rejected");
        Check(!Admit(Replace(3, "http://127.0.0.1:19050@evil"), "http://127.0.0.1:19050@evil"), "url-userinfo-rejected");
        Check(!Admit(Replace(3, "http://127.0.0.1:19050/path"), "http://127.0.0.1:19050/path"), "url-path-rejected");
        Check(!Admit(Replace(5, "realpilot")), "only-disposable-fixture-account");
        Check(!Admit(With("--native-server", Endpoint)), "duplicate-server-refused");
        Check(!Admit(With("--native-tutorial")), "duplicate-tutorial-flag-refused");
        Check(!Admit(With("--native-tutorial-smoke")), "duplicate-smoke-flag-refused");
        Check(!Admit(With("--native-fishing-smoke")), "competing-smoke-refused");
        Check(!Admit(With("--native-targeting")), "unknown-extra-native-capability-flag-refused");
        Check(!Admit(With("--native-tutorial-smoke-start-x", ".4")), "missing-y-coordinate-refused");
        Check(!Admit(With("--native-tutorial-smoke-start-x", "NaN",
            "--native-tutorial-smoke-start-y", ".4")), "malformed-nan-coordinate-refused");
        Check(!Admit(With("--native-tutorial-smoke-start-x", ".4",
            "--native-tutorial-smoke-start-x", ".5")), "duplicate-x-not-y-refused");
        Check(!Admit(Good, authenticated: true), "preauthenticated-session-refused");
        Check(!Admit(Good, tutorial: false), "configured-tutorial-flag-required");
        Check(!Admit(Good, fishing: false), "inherited-protocol6-required");
        Check(!Admit(Good, mining: false), "inherited-protocol7-required");
        Check(!Admit(Good, social: false), "inherited-protocol8-required");
        Check(!Admit(Good, matches: false), "inherited-protocol9-required");
        Check(!Admit(Good, salvage: false), "inherited-protocol10-required");
        Check(!Admit(Good, race: false), "inherited-protocol11-required");
        bool Scope(int generation=12, int session=12, int mid=9, int editsMid=9,
            long epoch=14, long editsEpoch=14, int spawn=5, int selfGen=12,
            int selfMid=9, long selfEpoch=14, int selfSpawn=5, bool ready=true, bool hidden=false)
            => NativeTutorialSmokeGuard.ExactScope(generation,session,mid,editsMid,epoch,
                editsEpoch,spawn,selfGen,selfMid,selfEpoch,selfSpawn,ready,hidden);
        Check(Scope(), "exact-current-private-self-scope");
        Check(!Scope(session: 11), "stale-session-generation-rejected");
        Check(!Scope(editsMid: 8), "wrong-edits-mid-rejected");
        Check(!Scope(editsEpoch: 13), "wrong-edits-world-epoch-rejected");
        Check(!Scope(selfGen: 11), "stale-self-generation-rejected");
        Check(!Scope(selfMid: 8), "wrong-self-mid-rejected");
        Check(!Scope(selfEpoch: 13), "stale-self-epoch-rejected");
        Check(!Scope(selfSpawn: 4), "wrong-self-spawn-rejected");
        Check(!Scope(spawn: -1), "missing-tut-spawn-rejected");
        Check(!Scope(ready: false), "world-edits-not-ready-rejected");
        Check(!Scope(hidden: true), "hidden-self-rejected");
        Console.WriteLine("tutorial smoke guard " + count + " PASS (source actual C#9)");
    }
}
