using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;

static class WhaleChecks
{
    static int checks;
    static void Check(bool condition, string why)
    {
        if (!condition) throw new InvalidOperationException(why);
        checks++;
    }
    static void Near(double actual, JToken expected, string why, double tolerance = 1e-8)
    {
        double value = (double)expected;
        Check(Math.Abs(actual - value) <= tolerance, why + " actual=" + actual + " original=" + value);
    }
    static bool Read(string json) => WhalePresentation.TryRead(JObject.Parse(json), out _);
    static void Main(string[] args)
    {
        if (args.Length < 1 || args.Length > 2) throw new ArgumentException("Pass pinned original whaleFrame and optional caller-clock recording paths");
        var fixture = JObject.Parse(File.ReadAllText(args[0]));
        Check((string)fixture["kind"] == "SOURCE_EXECUTED_ORIGINAL_RENDER_MATH_NOT_NATIVE_PLAYER", "original-method fixture provenance");
        foreach (JObject item in (JArray)fixture["records"])
        {
            var input = (JObject)item["input"];
            var output = (JObject)item["output"];
            var packet = new JObject {
                ["id"] = input["id"].DeepClone(), ["phase"] = input["phase"].DeepClone(),
                ["age"] = input["age"].DeepClone(), ["p"] = new JArray(120, 1, 35),
                ["dir"] = new JArray(1, 0, 0),
                ["cloud"] = (bool)input["cloud"] ? (JToken)new JArray(4, 5, 6) : JValue.CreateNull(),
                ["portal"] = (bool)input["portal"] ? (JToken)new JArray(9, 8, 7) : JValue.CreateNull(),
            };
            Check(WhalePresentation.TryRead(packet, out var model), "actual source packet parsed");
            double now = (double)input["now"], received = (double)input["received"],
                dt = (double)input["dt"], jaw = (double)input["previousJaw"];
            var frame = model.Evaluate(now, received, dt, jaw);
            Near(frame.TailX, output["tailX"], "source tail rotation");
            Near(frame.FinZ, output["finZ"], "source pectoral rotation");
            Near(-frame.FinZ, output["rightFinZ"], "source right pectoral mirror");
            Near(frame.JawX, output["jawX"], "source jaw ease");
            Near(frame.Fade, output["fade"], "source cloud disappearance fade");
            Near(frame.MistOpacity, output["mistOpacity"], "source seeded mist opacity");
            Near(frame.EyeOpacity, output["eyeOpacity"], "source calm/angry eye fade");
            Near(frame.BodyBlend, output["bodyBlend"], "source body follow smoothing");
            Check(frame.CloudVisible == (bool)output["cloudVisible"], "source cloud phase visibility");
            Check(frame.PortalVisible == (bool)output["portalVisible"], "source portal visibility");
            Check(frame.Clipping == (bool)output["clipping"], "source wormhole clipping decision");
            Check(((int)output["eye"] == (frame.Angry ? 0xff2b27 : 0x88fff0))
                && ((int)output["eyeGlow"] == (frame.Angry ? 0xff190d : 0x66ffe2)),
                "original eye/glow palette controlled by source phase");
            if (frame.PortalVisible)
            {
                Near(frame.PortalScale, output["portalScale"], "source portal aperture scaling");
                Near(frame.DiscRotation, output["discRotation"], "source spiral turn");
                Near(frame.LipOpacity, output["lipOpacity"], "source lip pulse");
            }
        }
        const string good = "{\"id\":42,\"phase\":\"chase\",\"age\":2.75,\"p\":[7,8,9],\"dir\":[0,0,1],\"cloud\":[9,8,7],\"portal\":null}";
        Check(Read(good), "valid original source shape");
        var sparse = JObject.Parse(good);
        sparse.Remove("portal");
        Check(WhalePresentation.TryRead(sparse, out var unknown)
            && !unknown.PortalFieldPresent && unknown.Portal == null, "missing portal stays unknown, not a fabricated coordinate");
        sparse.Remove("cloud");
        Check(WhalePresentation.TryRead(sparse, out unknown)
            && !unknown.CloudFieldPresent && unknown.Cloud == null, "missing cloud stays unknown");
        foreach (var malformed in new[] {
            good.Replace("\"phase\":\"chase\"", "\"phase\":\"attack\""),
            good.Replace("\"phase\":\"chase\"", "\"other\":\"chase\""),
            good.Replace("\"age\":2.75", "\"age\":\"2.75\""),
            good.Replace("\"age\":2.75", "\"age\":-1"),
            good.Replace("\"id\":42", "\"id\":\"42\""),
            good.Replace("\"p\":[7,8,9]", "\"p\":[7,8]"),
            good.Replace("\"p\":[7,8,9]", "\"p\":[7,8,\"9\"]"),
            good.Replace("\"dir\":[0,0,1]", "\"dir\":[0,0,0]"),
            good.Replace("\"dir\":[0,0,1]", "\"dir\":null"),
            good.Replace("\"cloud\":[9,8,7]", "\"cloud\":[1,2]"),
            good.Replace("\"portal\":null", "\"portal\":[1,2,\"3\"]"),
        }) Check(!Read(malformed), "malformed source receipt never creates whale");
        var valid = JObject.Parse(good);
        WhalePresentation.TryRead(valid, out var state);
        bool futureRejected = false;
        try { state.Evaluate(double.NaN, 0, .01, 0); }
        catch (ArgumentOutOfRangeException) { futureRejected = true; }
        Check(futureRejected, "non-finite render time rejected");
        var first = state.Evaluate(10, 10.2, .1, 0);
        var same = state.Evaluate(10, 10, .1, 0);
        Check(Math.Abs(first.Age - same.Age) < 1e-12, "pre-Pump captured clock does not create negative age");
        var capped = state.Evaluate(999, 0, .1, 0);
        Check(Math.Abs(capped.Age - (state.Age + .25)) < 1e-12, "server extrapolation bounded at .25s");
        // Controls that must disagree with the executed-source receipt.
        var chase = (JObject)((JArray)fixture["records"])[2];
        var expected = (JObject)chase["output"];
        double tail = (double)expected["tailX"], mist = (double)expected["mistOpacity"];
        Check(Math.Abs(tail - Math.Sin(.15 * 3.8) * .11) > 1e-3,
            "wrong calm tail amplitude differs from original chase");
        Check(Math.Abs(mist - .31) > 1e-2,
            "wrong forced cloud-phase mist differs from original chase");
        var cloud = (JObject)((JArray)fixture["records"])[12];
        Check(Math.Abs((double)cloud["output"]["fade"] - 1) > .9,
            "wrong no-fade cloud variant differs at departure");
        if (args.Length == 2)
        {
            var clockCases = JArray.Parse(File.ReadAllText(args[1]));
            Check(clockCases.Count == 3, "original RAF caller clock cases");
            foreach (JObject clock in clockCases)
            {
                double rawSeconds = (double)clock["rawMs"] / 1000;
                double dt = WhalePresentation.BrowserFrameSeconds(rawSeconds);
                Near(dt, clock["dt"], "actual whale browser-only frame cap", 1e-12);
                Check(WhalePresentation.TryRead(JObject.Parse(
                    "{\"id\":42,\"phase\":\"chase\",\"age\":0.2,\"p\":[80,0,0],\"dir\":[1,0,0]}"),
                    out var animated), "authoritative whale clock sample");
                var rendered = animated.Evaluate(10, 9.9, dt, 0);
                Near(rendered.JawX, clock["jaw"], "original RAF caller jaw ease", 1e-12);
                Near(rendered.BodyBlend, clock["bodyBlend"], "original RAF caller body follow", 1e-12);
                if ((double)clock["rawMs"] == 80 || (double)clock["rawMs"] == 0)
                {
                    double wrong = .39 * (1 - Math.Exp(-rawSeconds * 12));
                    Check(Math.Abs(rendered.JawX - wrong) > .01,
                        "uncapped/zero raw caller cannot pass original jaw sample");
                }
            }
            bool badClock = false;
            try { WhalePresentation.BrowserFrameSeconds(double.NaN); }
            catch (ArgumentOutOfRangeException) { badClock = true; }
            Check(badClock, "nonfinite whale-only caller fails closed");
        }
        Console.WriteLine("PASS " + checks + " original-source/actual WhalePresentation assertions");
    }
}
