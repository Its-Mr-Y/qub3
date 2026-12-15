using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class Program
{
    static int assertions;
    static void Check(bool condition,string message)
    { assertions++; if (!condition) throw new Exception("normal launch: "+message); }
    static NativeApp.NormalLaunchFeatures Select(params string[] args)
    {
        // Environment.GetCommandLineArgs always includes the executable name.
        return NativeApp.ResolveLaunchFeatures(new[] { "QUB3.exe" }.Concat(args).ToArray());
    }
    static void Minor(int expected,params string[] args)
    {
        var chosen=Select(args);
        using var session=new Session("http://127.0.0.1:1",chosen.Minor); // no Connect/SignIn
        Check(chosen.Minor==expected && session.RequestedMinor==expected,
            "exact local protocol selection: "+string.Join(" ",args));
        Check(chosen.Tutorial==(expected==12) && chosen.Race==(expected>=11)
            && chosen.Salvage==(expected>=10) && chosen.Matches==(expected>=9)
            && chosen.Social==(expected>=8) && chosen.Mining==(expected>=7)
            && chosen.Fishing==(expected>=6) && chosen.Skills==(expected>=5)
            && chosen.Combat==(expected>=4) && chosen.Sectors==(expected>=3),
            "reviewed feature chain: "+expected);
    }
    static void Main()
    {
        Minor(12); // ordinary launch, not the old Hub-only minor2
        Minor(12,"--native-server","https://example.invalid/");
        Minor(12,"--native-tutorial");
        Minor(11,"--native-races"); Minor(10,"--native-salvage");
        Minor(9,"--native-matches"); Minor(8,"--native-social");
        Minor(7,"--native-mining"); Minor(6,"--native-fishing");
        Minor(5,"--native-skills"); Minor(4,"--native-combat");
        Minor(3,"--native-sectors"); Minor(4,"--native-targeting");
        Minor(2,"--native-settings-smoke"); Minor(2,"--native-signup-smoke");
        Minor(2,"--native-tutorial-smoke"); Minor(2,"--native-remote-check");
        Minor(2,"--native-unknown-option");
        Minor(7,"--native-mining-smoke"); Minor(6,"--native-fishing-smoke");
        Minor(5,"--native-skills-smoke"); Minor(4,"--native-combat-smoke");
        Minor(3,"--native-sector-smoke"); Minor(3,"--native-death-smoke");
        var normal=Select();
        Check(normal.Targeting && normal.Tutorial && normal.Minor==12,
            "ordinary launch enables native targeting alongside the tutorial base");
        var explicitTarget=Select("--native-targeting");
        Check(explicitTarget.Targeting && !explicitTarget.Tutorial && explicitTarget.Minor==4,
            "isolated optional target experiment stays explicit");
        // Existing loopback gate applies before automated sign-in; choosing all
        // features does not turn ordinary launch into a fixture or auth bypass.
        Check(!ServerEndpoint.AutomationAllowed(
            new[]{"QUB3.exe","--native-mining-smoke"},"https://example.invalid/"),
            "remote smoke may never drive a real endpoint");
        Check(ServerEndpoint.AutomationAllowed(new[]{"QUB3.exe"},"https://example.invalid/"),
            "ordinary HTTPS server address remains permitted for manual account UI");
        Check(!NativeTutorialSmokeGuard.Admit(new[]{"QUB3.exe"},
            "http://127.0.0.1:18080",true,true,true,true,true,true,true,false),
            "normal launch never triggers fixture tutorial smoke");
        var trial=new[]{"QUB3.exe","--native-tutorial","--native-tutorial-smoke",
            "--native-server","http://127.0.0.1:19491",
            "--native-tutorial-smoke-account","nativefixture"};
        Check(NativeTutorialSmokeGuard.Admit(trial,"http://127.0.0.1:19491",
            true,true,true,true,true,true,true,false)
            && Select(trial.Skip(1).ToArray()).Minor==12,
            "explicit local tutorial fixture alone retains exact guard and protocol12");
        Check(!NativeTutorialSmokeGuard.Admit(trial,"https://example.invalid/",
            true,true,true,true,true,true,true,false),"remote fixture tutorial refused");
        // Current Core welcome verification still fails closed for a 1.12 request
        // against an older or incomplete server; the selector cannot authorize it.
        Check(!Session.TutorialWelcome(new JObject { ["t"]="welcome",
            ["protocol"]=new JObject { ["name"]="qub3-native",["major"]=1,["minor"]=11,
                ["features"]=new JArray("tutorial-intent") } }),
            "older server cannot claim protocol12/tutorial capability");
        Check(!Session.TutorialWelcome(new JObject { ["t"]="welcome",
            ["protocol"]=new JObject { ["name"]="qub3-native",["major"]=1,["minor"]=12,
                ["features"]=new JArray("tutorial-intent") } }),
            "incomplete 1.12 welcome cannot bypass earlier real feature chain");
        bool insecureEndpointRefused=false;
        try { ServerEndpoint.Parse("http://example.invalid/"); }
        catch (ArgumentException) { insecureEndpointRefused=true; }
        Check(insecureEndpointRefused,"normal 1.12 never permits insecure remote HTTP credentials");
        Check(!NativeApp.ResolveLaunchFeatures(null).Tutorial
            && NativeApp.ResolveLaunchFeatures(null).Minor==2,
            "unknown argument list cannot gain full features");
        Console.WriteLine("PASS normal launch source feature matrix: "+assertions+" assertions; no Unity/player/network");
    }
}
