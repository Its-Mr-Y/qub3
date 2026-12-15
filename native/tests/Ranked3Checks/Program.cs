using System;
using Qub3.Native;
static class P {
  static int Main() {
    var c = new MatchLeaveConfirm();
    if (c.Click(10)) return 1;            // first click arms
    if (!c.Armed(12)) return 2;
    if (c.Armed(14.1)) return 3;          // expired
    if (c.Click(14.2)) return 4;          // re-arms
    if (!c.Click(15)) return 5;           // second click confirms
    if (c.Armed(15.1)) return 6;
    if (MatchLeaveConfirm.Label("duel", false, null) != "Concede duel") return 7;
    if (MatchLeaveConfirm.Label("tdm", true, null) != "Leave practice") return 8;
    if (MatchLeaveConfirm.Label("tdm", false, "fighter") != "End ship trial") return 9;
    if (MatchLeaveConfirm.Note("tdm", false, null) != "Leaving now counts as a loss.") return 10;
    if (MatchLeaveConfirm.RatingSuffix("solo") != " · 1v1") return 11;
    Console.WriteLine("Ranked3Checks OK"); return 0;
  }
}
