using System;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;

// Pure bounds and source-executed browser checks, never a Unity screenshot test.
static class HudCollisionChecks
{
    static int assertions;
    static void Need(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new Exception(message);
    }
    static void Near(double a, double b, string message) =>
        Need(Math.Abs(a - b) < 1e-6, message + " actual " + a + ", expected " + b);

    static void Main(string[] args)
    {
        if (args.Length != 1) throw new Exception("Pass source-executed original target oracle JSON");
        string host = File.ReadAllText("native/Unity/Assets/QUB3/Runtime/NativeApp.cs");
        Need(host.Contains("Mathf.Max(48f, (float)nav.Bounds.Height)"),
            "zero-gate heading must pass unchanged native Draw entry guard");
        string css = File.ReadAllText("public/_head.html");
        Need(Regex.IsMatch(css, @"#targetcard\{position:absolute;right:20px;top:124px;width:230px;padding:10px 12px;"),
            "original source card CSS changed");
        Need(css.Contains("@media(max-width:760px)") && css.Contains("#targetcard{display:none!important}"),
            "original source narrow card gate changed");
        JObject original = JObject.Parse(File.ReadAllText(args[0]));
        JArray fixture = (JArray)original["fixtures"];
        Need(fixture.Count == 1024 && original["source"].ToString().Contains("unchanged browser drawHUD"),
            "original browser source trace absent");
        foreach (JObject row in fixture)
        {
            bool selectedProjected = (bool)row["bracket"];
            Need(selectedProjected == ((string)row["label"] != null),
                "original browser target name appears only with projected bracket");
            Need(((string)row["card"]).Contains("Original target ·"),
                "original target HUD card comes from original targetHUD");
        }
        foreach (JObject row in (JArray)original["negatives"])
            Need(!(bool)row["drawn"] && !(bool)row["label"], "original malformed/offscreen label gate");

        // The actual preexisting NativeHUD draws 40/60/80px for 1/2/3 source rows;
        // the new pure helper is shared with that very same Fill call.
        for (int mask = 0; mask < 4; mask++)
        {
            var card = HudCollisionLayout.TargetCard(1280, 720, (mask & 1) != 0, (mask & 2) != 0);
            Need(card.Valid, "source card admitted");
            Near(card.X, 1004, "original card right20,width256");
            Near(card.Y, 124, "original card top124");
            Near(card.Right, 1260, "original card ends right20");
            Near(card.Height, 40 + ((mask & 1) != 0 ? 20 : 0) + ((mask & 2) != 0 ? 20 : 0),
                "current NativeHUD source row height");
            var logical = HudCollisionLayout.LogicalTargetCard(1280, (mask & 1) != 0, (mask & 2) != 0);
            Near(card.X, logical.X, "card used by original fixed native draw");
        }
        foreach (var size in new[] { (1024d, 768d), (1280d, 720d), (1920d, 1080d),
            (2560d, 1080d), (3840d, 2160d) })
        {
            double w = size.Item1, h = size.Item2, scale = Math.Min(w / 1280, h / 720);
            var card = HudCollisionLayout.TargetCard(w, h, true, true);
            Near(card.Right, w - 20 * scale, "card responsive source right");
            Near(card.Y, 124 * scale, "card responsive source top");
            Near(card.Width, 256 * scale, "card responsive width");
            foreach (int gateCount in new[] { 0, 1, 3, 4, 8 })
                foreach (bool arrival in new[] { false, true })
                {
                    var old = HudLayoutIntent.Navigation(gateCount, arrival, 210);
                    var without = HudCollisionLayout.Navigation(w, h, default, gateCount, arrival);
                    Need(without.CanDraw, "full-size unreserved panel should remain visible");
                    Near(without.Bounds.X, w - 390, "old x without overlap");
                    Near(without.Bounds.Y, 130, "old y without overlap");
                    Near(without.Bounds.Height, old.Height, "original row admission without overlap");
                    var with = HudCollisionLayout.Navigation(w, h, card, gateCount, arrival);
                    Need(with.CanDraw, "target-card panel should relocate when required");
                    Need(!HudCollisionLayout.Overlap(with.Bounds, card), "target-card must not cover native navigation");
                    Near(with.Bounds.Y, HudCollisionLayout.Overlap(without.Bounds, card)
                        ? card.Bottom + 8 : 130, "minimal card clearance, unchanged if already safe");
                    Near(with.Bounds.Height, old.Height, "preserve rows after relocation");
                }
        }
        var screenshot = HudCollisionLayout.TargetCard(1280, 720, true, true);
        var nav = HudCollisionLayout.Navigation(1280, 720, screenshot, 1, false);
        Near(nav.Bounds.Y, 212, "actual lead Lockjaw screenshot collision correction");
        Need(HudCollisionLayout.Overlap(screenshot, new HudCollisionLayout.Box(890, 130, 360, 77)),
            "negative control: old panel really collided with selected source card");
        for (int width = 320; width <= 760; width += 40)
        {
            Need(!HudCollisionLayout.TargetCard(width, 360, true, true).Valid,
                "browser <=760px card must stay hidden");
            Need(!HudCollisionLayout.Navigation(width, 360, default, 1, false).CanDraw,
                "too-small viewport must not overlay reticle or ship with 360px panel");
        }
        Need(!HudCollisionLayout.TargetCard(double.NaN, 720, true, true).Valid, "nonfinite target width");
        Need(!HudCollisionLayout.TargetCard(1280, -1, true, true).Valid, "negative target height");
        Need(!HudCollisionLayout.Navigation(double.PositiveInfinity, 720, default, 1, false).CanDraw,
            "nonfinite viewport width");
        Need(!HudCollisionLayout.Navigation(1280, double.NaN, default, 1, false).CanDraw,
            "nonfinite viewport height");
        Need(!HudCollisionLayout.Navigation(1280, 720, default, -1, false).CanDraw,
            "malformed gate count");
        Need(!HudCollisionLayout.Navigation(1280, 720, default, 9, true).CanDraw,
            "oversized gate count");
        Need(!HudCollisionLayout.Navigation(1280, 260, default, 3, true).CanDraw,
            "preserve rows after relocation rather than silently truncating");
        // A short viewport with a target must yield instead of truncating gate text.
        Need(!HudCollisionLayout.Navigation(800, 450,
            HudCollisionLayout.TargetCard(800, 450, true, true), 3, true).CanDraw,
            "no font shrink or overlaid reticle when target+gate compete");
        Console.WriteLine("PASS HUD target-card collision: " + assertions +
            " source/browser and pure layout checks; no Editor/player/pixel claim");
    }
}
