using System;
using System.Collections.Generic;
using Qub3.Native;

static class P
{
    static int fails;
    static void Eq(object a, object b, string n) { if (!Equals(a, b)) { fails++; Console.WriteLine("FAIL " + n + ": " + a + " != " + b); } }
    static KeyValuePair<string, bool> I(string t, bool d) => new KeyValuePair<string, bool>(t, d);
    static int Main()
    {
        { bool whale = false; foreach (var e in MenuParity.Changelog) if (e[0].Contains("Whale")) whale = true; Eq(whale, false, "no whale tip"); Eq(MenuParity.Changelog[0][0].StartsWith("v32.5 · ", StringComparison.Ordinal), true, "live changelog head"); }
        Eq(MenuParity.LeaveLabel("rim", null, false, false), "Leave Black Rim (your cargo is kept)", "rim");
        Eq(MenuParity.LeaveLabel("drift", null, false, false), "Leave the Drift", "drift");
        Eq(MenuParity.LeaveLabel("tdm", "tdm", false, false), "Leave match", "arena");
        Eq(MenuParity.LeaveLabel("duel", "duel", false, true), "Concede duel", "duel");
        Eq(MenuParity.LeaveLabel("tdm", "tdm", true, true), "End ship trial", "trial");
        Eq(MenuParity.LeaveLabel("tut", "tut", false, false), "Leave tutorial", "tut");
        Eq(MenuParity.LeaveNote("hub", null, false, false), "", "sector note empty");
        Eq(MenuParity.LeaveNote("tdm", "tdm", false, false), "Leaving now counts as a loss.", "note");
        Eq(MenuParity.NeedsConfirm(MenuParity.LeaveLabel("rim", null, false, false)), false, "no PvP warning for rim");
        Eq(MenuParity.NeedsConfirm("Leave match") && !MenuParity.NeedsConfirm("Leave the Drift"), true, "confirm");
        Eq(MenuParity.QueueLine(true, "solo", 0, null, true), "Waiting for a human opponent · no bots or countdown · cancel from the Esc menu", "q solo");
        Eq(MenuParity.QueueLine(true, "tdm", 3, 12, true), "3 pilots · launching in 12 s · cancel from the Esc menu", "q team");
        Eq(MenuParity.QueueLine(true, "tdm", 3, 12, false), "", "q not in sector");
        Eq(MenuParity.BoardTitle("rim"), null, "no FFA scoreboard in Black Rim");
        Eq(MenuParity.BoardTitle("crucible"), "The Crucible · Solaris vs Obsidian", "warfront title");
        Eq(MenuParity.BoardTitle("hub"), null, "title hub");
        var n = MenuParity.BuildDevNotes("  <b>Hi</b>\u0007 ", "sub\nline", new[] { I("Skybox‮", true), I("   ", false), I(new string('x', 500), false) });
        Eq(n.Items.Count, 2, "empty dropped"); Eq(n.Items[0].Key, "Skybox", "bidi stripped"); Eq(n.Items[1].Key.Length, 160, "cap");
        Eq(n.Title, "<b>Hi</b>", "title plain"); Eq(n.Sub, "sub line", "sub");
        Eq(MenuParity.BuildDevNotes(null, null, new List<KeyValuePair<string, bool>>()).Visible, false, "hidden");
        Eq(MenuParity.BuildDevNotes("", "", new[] { I("a", false) }).Title, "To-do", "fallback title");
        Console.WriteLine(fails == 0 ? "MenuParityChecks OK" : "MenuParityChecks FAILED");
        return fails;
    }
}
