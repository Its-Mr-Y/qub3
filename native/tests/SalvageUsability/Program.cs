using System;
using System.IO;
using Qub3.Native;

static class SalvageUsabilityChecks
{
    static int checks;
    static void Eq(bool ok, string label) { if (!ok) throw new Exception("salvage usability: " + label); checks++; }
    static NativeHackSession Session(bool container, int seed)
    {
        var puzzle = NativeHackPuzzle.Generate(seed, container, 12, 5);
        return new NativeHackSession { Id = 4, Puzzle = puzzle,
            Clicks = new int[puzzle.Width * puzzle.Height] };
    }
    static void Layout(int w, int h, int columns)
    {
        Eq(NativeSalvageUsability.TryLayout(w, h, columns, columns, out var p), "viewport " + w + "×" + h);
        Eq(p.Panel.X >= 0 && p.Panel.Y >= 0 && p.Panel.Right <= w && p.Panel.Bottom <= h, "panel contained");
        Eq(p.Tile >= 12 && p.Tile <= 49 && p.Grid.X >= p.Panel.X && p.Grid.Right <= p.Panel.Right
            && p.Grid.Y >= p.Panel.Y && p.Grid.Bottom <= p.Legend.Bottom, "grid contained");
        Eq(p.TileAt(columns * columns - 1, columns).Right <= p.Grid.Right + .001
            && p.TileAt(columns * columns - 1, columns).Bottom <= p.Grid.Bottom + .001, "last tile contained");
        Eq(p.Legend.Width >= 48 && p.Legend.Height >= 32 && p.Legend.Right <= p.Panel.Right
            && p.Legend.Bottom <= p.Submit.Y && p.Legend.Bottom <= p.Abort.Y, "scrollable legend above actions");
        Eq(p.Submit.Width >= 50 && p.Submit.Right < p.Abort.X && p.Abort.Right <= p.Panel.Right
            && p.Submit.Bottom <= p.Panel.Bottom && p.Abort.Bottom <= p.Panel.Bottom, "both actions reachable");
        Eq(p.Stacked == (p.Panel.Width < 560), "responsive orientation");
    }
    static void Main(string[] args)
    {
        var nav = new NativeSalvageUsability.Navigation();
        var wreck = Session(false, 1234);
        var container = Session(true, 1235);
        Eq(nav.Bind(wreck) && nav.Selected == 0, "first accepted puzzle");
        nav.Step(-1, 0);
        Eq(nav.Selected == 4, "left wraps same row");
        nav.Step(0, -1);
        Eq(nav.Selected == 24, "up wraps same column");
        nav.Choose(500);
        Eq(nav.Selected == 0, "out-of-range clamped");
        nav.Choose(17);
        Eq(!nav.Bind(wreck) && nav.Selected == 17, "same puzzle retains selection");
        Eq(nav.Bind(container) && nav.Selected == 0, "different accepted puzzle resets selection");
        nav.Choose(35);
        nav.Step(1, 0);
        Eq(nav.Selected == 30, "container last-column row wrap");
        Eq(nav.Bind(null) && nav.Selected == 0 && nav.Bind(wreck), "retirement resets");
        foreach (int width in new[] { 320, 360, 480, 558, 580, 630, 1280 })
            foreach (int height in new[] { 240, 320, 480, 590, 720 })
                foreach (int columns in new[] { 5, 6 }) Layout(width, height, columns);
        Eq(!NativeSalvageUsability.TryLayout(180, 200, 6, 6, out _), "too-small width refused");
        Eq(!NativeSalvageUsability.TryLayout(320, 180, 6, 6, out _), "too-small height refused");
        // Read-only host guard: don't substitute local grants or bypass once-only send.
        string root = args[0];
        string game = File.ReadAllText(Path.Combine(root, "native/Unity/Assets/QUB3/Core/Game.cs"));
        string view = File.ReadAllText(Path.Combine(root, "native/Unity/Assets/QUB3/Runtime/NativeSalvageView.cs"));
        Eq(game.Contains("h == null || h.Sent || h.Generation != Generation")
            && game.Contains("h.Sent = true;") && game.Contains("[\"t\"] = \"hackdone\""), "Game once-only send untouched");
        Eq(view.Contains("SyncSelection(h);") && view.Contains("navigation.Selected == i")
            && view.Contains("GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2)")
            && view.Contains("GUI.BeginScrollView(area") && view.Contains("UI(layout.Submit)")
            && view.Contains("UI(layout.Abort)"), "view consumes layout, selection, scroll, actions");
        Console.WriteLine("PASS " + checks + " scoped salvage navigation, 70 layouts, lifecycle and source-wiring assertions; no player run");
    }
}
