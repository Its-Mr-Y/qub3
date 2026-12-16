using System;
using Qub3.Native;

static class DeathPresentationTests
{
    static int checks;

    static void Check(bool value, string message)
    {
        ++checks;
        if (!value)
            throw new Exception("FAIL: " + message);
    }

    static void Eq(string actual, string expected, string message) =>
        Check(actual == expected, message + ": " + actual);

    public static void Run()
    {
        var d = new DeathPresentation();
        d.Match(11, 4, 7, 20, true);
        d.Snapshot(7, true, 0, 100, 100, 99);
        Check(!d.WasDamaged(99), "first health sample is not damage");
        d.Snapshot(7, true, 0, 98, 100, 99.1);
        Check(d.WasDamaged(99.2) && !d.WasDamaged(99.45), "source 0.35 second damage pulse");
        d.Other(8, true);
        d.Other(9, true);
        d.Kill(9, 8, "Attacker", "Target", null, 100);
        Eq(d.Feed[0].Text, "Attacker destroyed Target", "other kill");
        Check(d.Alive && !d.Show, "other kill never kills pilot");
        d.Kill(9, 8, "Attacker", "Target", null, 101);
        Check(d.Feed.Count == 1, "duplicate other kill");
        d.Kill(7, 9, "You", "Attacker", null, 101);
        Eq(d.Feed[0].Text, "You destroyed Attacker", "own kill feed line");
        Check(d.TryTakeCue(out var cue) && cue.Big == "Kill" && cue.Small == "Attacker" && cue.Seconds == 1.2,
            "own kill center confirmation");
        d.Ghost(8, "Target", true, 102);
        Eq(
            d.Feed[0].Text,
            "Target logged off: their ship stays in space for 60 s",
            "ghost departure"
        );
        d.Ghost(8, "Target", false, 103);
        Eq(d.Feed[0].Text, "Target is back in their ship", "ghost reclaim");
        d.Ghost(7, "You", true, 103);
        Check(d.Feed.Count == 4, "own ghost ignored");
        d.Kill(8, 7, "Target", "You", null, 104);
        Check(
            d.Show && !d.Alive && !d.HasCountdown && d.Killer == "Target",
            "own kill without invented timer"
        );
        Eq(d.Detail, "by Target · respawning…", "no countdown uses current respawning wording");
        d.Expire(104.9);
        Check(d.Show && !d.HasCountdown && d.Seconds == 0,
            "elapsed presentation time never invents a countdown or revives");
        d.Kill(8, 7, "Target", "You", null, 105);
        Check(d.Feed.Count == 5, "duplicate own kill");
        d.Snapshot(7, false, 5.01, 0, 0, 104);
        Eq(d.Detail, "by Target · respawn in 6", "browser ceil authoritative time");
        d.Snapshot(7, false, 0, 0, 0, 104);
        Eq(d.Detail, "by Target · respawn in 0", "zero never triggers local spawn");
        Check(d.Show && !DeathPresentation.CanRequestRespawn, "no request capability");
        d.Snapshot(8, true, 9, 100, 100, 105);
        Check(d.Show, "other snapshot cannot revive");
        d.Expire(106.9);
        Check(d.Feed.Count == 5, "seven second feed boundary");
        d.Expire(108.1);
        Check(d.Feed.Count < 5, "feed expiry");
        d.Spawned(8, 21);
        Check(d.Show, "other spawn cannot revive");
        d.Spawned(7, 20);
        Check(d.Show, "duplicate spawn cannot revive");
        d.Spawned(7, 21);
        Check(!d.Show && d.Alive && d.Killer == null && !d.HasCountdown, "new spawn clears death");
        d.Snapshot(7, false, 1.01, 0, 0, 110);
        Eq(d.Detail, "respawn in 2", "snapshot-only death (missing k)");
        d.Snapshot(7, true, 0, 100, 100, 111);
        Check(!d.Show && d.Killer == null, "server alive restores presentation");
        d.Match(11, 5, 7, 24, false);
        Check(
            d.Show && !d.HasCountdown && d.Feed.Count == 0 && d.Epoch == 5,
            "initial dead next match"
        );
        Eq(d.Detail, "respawning…", "initial dead has no invented countdown");
        d.Snapshot(7, false, 1.2, 0, 0, 113);
        Eq(d.Detail, "respawn in 2", "initial dead countdown");
        d.Kill(8, 7, "Target", "You", "whale", 112);
        Check(d.Cause == null && d.Feed.Count == 0, "initial dead duplicate kill");
        d.Removed(8);
        Check(d.Show, "other rem cannot reset");
        d.Removed(7);
        Check(!d.Show && !d.HasShip, "local rem tears down");
        d.Match(12, 6, 42, 1, true);
        d.Kill(0, 42, null, "You", "whale", 120);
        Eq(d.Cause, "Destroyed", "retired whale cause reads as a plain death");
        d.Match(12, 6, 42, 2, true);
        d.Kill(0, 42, null, "You", "overload", 130);
        Eq(d.Cause, "Engine overload · Boost and air brake held together", "overload original meaning");
        Eq(d.Feed[0].Text, "You lost their ship to an engine overload", "overload feed");
        d.Match(12, 6, 42, 3, true);
        d.Other(8, true);
        d.Kill(0, 8, null, "Other", null, 200);
        d.Expire(206.999);
        Check(d.Feed.Count == 1, "feed retained before seven seconds");
        d.Expire(207);
        Check(d.Feed.Count == 0, "indexed expiry exact boundary");
        d.Other(9, true);
        d.Kill(0, 9, null, "Another", null, 208);
        d.Expire(216);
        Check(d.Feed.Count == 0, "indexed expiry repeat");
        // Lead's source change widens aggregate HP+shield: two int maxima do not
        // wrap into a negative health reading or trigger a spurious damage flash.
        d.Match(14, 9, 50, 1, true);
        d.Snapshot(50, true, 0, int.MaxValue, int.MaxValue, 300);
        d.Snapshot(50, true, 0, int.MaxValue, int.MaxValue - 1, 300.1);
        Check(!d.WasDamaged(300.2), "large health sum does not overflow and spuriously pulse");
        d.Snapshot(50, true, 0, int.MaxValue - 5, int.MaxValue, 300.3);
        Check(d.WasDamaged(300.4), "large health aggregate detects actual damage");
        d.Reset();
        Check(!d.Show && d.Feed.Count == 0, "disconnect/fatal/signout resets");
        Console.WriteLine("PASS " + checks + " actual C#9 death presentation assertions");
    }
}
