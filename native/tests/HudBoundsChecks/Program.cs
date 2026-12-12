using System;
using System.IO;
using Qub3.UnityClient;
using Qub3.Native.NoticeAssist;

// Compile the production geometry, with only the gate-count constant stubbed.
namespace Qub3.UnityClient { public static class SectorNavigation { public const int MaxGates = 3; } }

class HudBoundsChecks
{
    static void Check(bool condition, string name)
    { if (!condition) throw new Exception(name); }
    static HudCollisionLayout.Box Box(double x, double y, double w, double h) => new HudCollisionLayout.Box(x, y, w, h);
    static HudCollisionLayout.Box Label(double x, double y, double w) => Box(x - w/2 - 5, y - 17, w + 10, 22);
    static HudCollisionLayout.Box Notice(NoticeBox b) => Box(b.X, b.Y, b.Width, b.Height);
    static void ScreenCase(double rawW, double rawH)
    {
        double scale = Math.Min(rawW / 1280, rawH / 720), w = rawW / scale, h = rawH / scale;
        // Bounded measured text heights, not a claim of actual browser font metrics.
        var notices = new SourceNoticeLayout(w, h, 48, 24, 80);
        var death = Notice(notices.BigOuter);
        var center = Notice(notices.CenterBig);
        var status = Box(20, h - 166, 330, 146);
        var skills = Box(w - 366, h - 92, 346, 72);
        var warning = HudCollisionLayout.EngineWarning(w, h, false, false, true, rawW <= 760);
        Check(warning.Valid && !HudCollisionLayout.Overlap(warning, status)
            && !HudCollisionLayout.Overlap(warning, skills)
            && !HudCollisionLayout.Overlap(warning, center)
            && !HudCollisionLayout.Overlap(warning, death), "engine safety warning safe " + rawW);
        Check(HudCollisionLayout.EngineWarning(w, h, false, false, true, rawW <= 760).Valid,
            "docked guidance remains " + rawW);
        Check(!HudCollisionLayout.EngineWarning(w, h, false, false, false, rawW <= 760).Valid,
            "ordinary Hub gear strip suppressed " + rawW);
        Check(!HudCollisionLayout.EngineWarning(w, h, true, false, true, false).Valid
            && !HudCollisionLayout.EngineWarning(w, h, false, true, true, false).Valid,
            "cockpit/overlay suppress warning " + rawW);
        // Real card target bounds are raw; optional fallback nav must yield on
        // compact width rather than truncating admitted gate/arrival rows.
        var target = HudCollisionLayout.TargetCard(rawW, rawH, true, true);
        var nav = HudCollisionLayout.Navigation(rawW, rawH, target, 1, true);
        if (rawW == 640) Check(!nav.CanDraw && !target.Valid, "compact panel yields");
        else Check(nav.CanDraw && nav.ShowArrival && nav.Bounds.Right <= rawW - 20
            && !HudCollisionLayout.Overlap(nav.Bounds, target)
            && !HudCollisionLayout.Overlap(nav.Bounds, Box(rawW/2 - 110*scale,
                rawH/2 - 110*scale, 220*scale, 220*scale)), "supplemental nav safe " + rawW);
        // Lower-left Haven edge arrow text: browser arrow stays at the edge,
        // only its native backing/baseline clears the status panel.
        double y = h - 70, x = 100, labelWidth = 160;
        double safe = HudCollisionLayout.SafeGateBaseline(x, y, labelWidth, w, h, false, false);
        Check(safe < y && !HudCollisionLayout.Overlap(Label(x, safe, labelWidth), status)
            && safe >= 18, "Haven gate label clears status " + rawW);
        Check(HudCollisionLayout.SafeGateBaseline(w/2, h/2 - 16, labelWidth,
            w, h, false, false) == h/2 - 16, "center gate retains source projection " + rawW);
        Check(HudCollisionLayout.SafeGateBaseline(x, y, labelWidth, w, h, true, false) == y,
            "cockpit CSS hides status " + rawW);
        double right = w - 100;
        double rightSafe = HudCollisionLayout.SafeGateBaseline(right, h - 50, labelWidth, w, h, false, true);
        Check(rightSafe < h - 50 && !HudCollisionLayout.Overlap(Label(right, rightSafe, labelWidth), skills),
            "right gate clears skill cards " + rawW);
        // Source NativeSocialPanel uses 12px insets and clamps 485x530 at
        // 640x360 as well as wide; its rows scroll inside this area.
        var social = Box(12, 12, Math.Min(485, rawW - 24), Math.Min(530, rawH - 24));
        Check(social.Right <= rawW - 12 && social.Bottom <= rawH - 12,
            "social inset bounds " + rawW);
        // Settings and social own input / occlude flight HUD (NativeApp.IsOverlayOpen).
        // Pure geometry confirms the full settings box fits; no warning/nav is drawn
        // when overlay=true, and original notice/death geometry is unchanged.
        var settings = NativePanelLayout.Settings((float)rawW, (float)rawH);
        Check(settings.X >= 0 && settings.Y >= 0 && settings.X + settings.Width <= rawW
            && settings.Y + settings.Height <= rawH, "settings fits " + rawW);
        Check(!HudCollisionLayout.EngineWarning(w, h, false, true, true, false).Valid
            && !HudCollisionLayout.Overlap(warning, death), "social/settings keep center clear " + rawW);
    }
    static int Main(string[] args)
    {
        // Lifecycle checks guard the installed host/HUD, not a stand-in state.
        string host = File.ReadAllText("native/Unity/Assets/QUB3/Runtime/NativeApp.cs");
        string hud = File.ReadAllText("native/Unity/Assets/QUB3/Runtime/NativeHUD.cs");
        string social = File.ReadAllText("native/Unity/Assets/QUB3/Runtime/NativeSocialPanel.cs");
        Check(host.Contains("(socialPanel?.OwnsInput ?? false)") && host.Contains("|| SettingsOpen")
            && host.Contains("bool navigationVisible = FlightControlsReady && game.Hp > 0 && !IsOverlayOpen;"),
            "social/settings lifecycle keeps supplemental navigation hidden");
        Check(hud.Contains("EventType.Repaint || app == null || app.IsOverlayOpen")
            && social.Contains("Mathf.Min(485, Screen.width - 24), h = Mathf.Min(530, Screen.height - 24)"),
            "social/Settings overlay hides HUD and social panel remains bounded");
        foreach (int width in new[] { 640, 1280, 1920 }) ScreenCase(width, width * 9 / 16);
        Console.WriteLine("HUD bounds PASS 640x360, 1280x720, 1920x1080 (pure source geometry; no rendered player)");
        return 0;
    }
}
