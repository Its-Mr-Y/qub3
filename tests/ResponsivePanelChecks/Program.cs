using System;
using Qub3.UnityClient;

internal static class ResponsivePanelChecks
{
    static int assertions;
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        assertions++;
    }

    static void Close(float actual, float expected, string name) =>
        Check(Math.Abs(actual - expected) <= .001f, name + " expected " + expected + " got " + actual);

    static void Fits(NativePanelLayout.Bounds outer, NativePanelLayout.Bounds inner,
        float width, float height, string name)
    {
        Check(outer.X >= 0 && outer.Y >= 0 && outer.Width > 0 && outer.Height > 0
            && outer.X + outer.Width <= width && outer.Y + outer.Height <= height, name + " panel bounds");
        Check(inner.X >= outer.X && inner.Y >= outer.Y && inner.Width > 100
            && inner.Height > 100 && inner.X + inner.Width <= outer.X + outer.Width
            && inner.Y + inner.Height <= outer.Y + outer.Height, name + " content bounds");
    }

    static void Main()
    {
        foreach (var size in new [] { (640f, 360f), (760f, 420f), (800f, 600f),
            (1024f, 630f), (1280f, 720f), (1920f, 1080f) })
        {
            var a = NativePanelLayout.Account(size.Item1, size.Item2);
            var m = NativePanelLayout.Menu(size.Item1, size.Item2);
            var s = NativePanelLayout.Settings(size.Item1, size.Item2);
            Fits(a, a.Inset(25, 20, 25, 20), size.Item1, size.Item2, "account " + size);
            Fits(m, m.Inset(20, 20, 20, 10), size.Item1, size.Item2, "menu " + size);
            Fits(s, s.Inset(14, 12, 14, 12), size.Item1, size.Item2, "settings " + size);
            Check(a.Inset(25, 20, 25, 20).Height >= 300 || size.Item2 == 360,
                "account scroll viewport " + size);
            Check(m.Inset(20, 20, 20, 10).Height >= 300 || size.Item2 == 360,
                "menu scroll viewport " + size);
        }
        // Preserve the exact prior outer and inner panels when the old box fit.
        foreach (var size in new [] { (1024f, 630f), (1280f, 720f), (1920f, 1080f) })
        {
            var a = NativePanelLayout.Account(size.Item1, size.Item2);
            var m = NativePanelLayout.Menu(size.Item1, size.Item2);
            var s = NativePanelLayout.Settings(size.Item1, size.Item2);
            Close(a.X, size.Item1 * .5f - 265, "legacy account x");
            Close(a.Y, size.Item2 * .5f - 315, "legacy account y");
            Close(a.Width, 530, "legacy account width");
            Close(a.Inset(25, 20, 25, 20).Height, 570, "legacy account content height");
            Close(m.X, size.Item1 * .5f - 240, "legacy menu x");
            Close(m.Y, size.Item2 * .5f - 265, "legacy menu y");
            Close(m.Width, 480, "legacy menu width");
            Close(m.Inset(20, 20, 20, 10).Height, 470, "legacy menu content height");
            Close(s.X, size.Item1 * .5f - 260, "legacy settings x");
            Close(s.Y, 20, "legacy settings y");
            Close(s.Height, size.Item2 - 40, "legacy settings height");
        }
        // Exact 640x360 budget: scroll is mandatory for all three forms/menus.
        var account = NativePanelLayout.Account(640, 360);
        Close(account.Y, 10, "640 account y");
        Close(account.Height, 340, "640 account height");
        Close(account.Inset(25, 20, 25, 20).Height, 300, "640 account scroll area");
        var menu = NativePanelLayout.Menu(640, 360);
        Close(menu.Y, 10, "640 menu y");
        Close(menu.Inset(20, 20, 20, 10).Height, 310, "640 menu scroll area");
        Close(NativePanelLayout.Settings(640, 360).Height, 320, "640 settings height");
        // Measured content rows keep mouse wheel position until selected row leaves
        // viewport; a long death/Rim receipt can push Resume/Settings out of sight.
        Close(NativePanelLayout.KeepVisible(0, 400, 436, 180), 256, "scroll down to Settings");
        Close(NativePanelLayout.KeepVisible(256, 80, 116, 180), 80, "scroll up to Resume");
        Close(NativePanelLayout.KeepVisible(80, 100, 136, 180), 80, "preserve wheel while row visible");
        Close(NativePanelLayout.KeepVisible(100, 0, 20, 0), 100, "missing viewport doesn't move");
        Close(NativePanelLayout.KeepVisible(100, 200, 190, 80), 100, "invalid selection doesn't move");
        Close(NativePanelLayout.MenuScroll(300, 20, 56, 180, false), 300,
            "pointer wheel may hide selected row without snap-back");
        Close(NativePanelLayout.MenuScroll(300, 20, 56, 180, true), 20,
            "new pad or keyboard request follows selected row");
        Close(NativePanelLayout.MenuScroll(0, 400, 436, 180, true), 256,
            "new navigation scrolls to deep receipt action");
        Console.WriteLine("PASS responsive panels " + assertions + " assertions; no GUI/player claims");
    }
}
