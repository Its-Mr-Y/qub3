using System;
using System.Collections.Generic;
using Qub3.Native;
using Qub3.UnityClient;

static class HapticChecks
{
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    static HapticPulse Take(SourceHaptics q, int generation = 1, long epoch = 2, int mid = 3, int own = 7)
    {
        Check(q.TryTake(generation, epoch, mid, own, out HapticPulse pulse), "expected accepted pulse");
        return pulse;
    }
    static void Empty(SourceHaptics q) => Check(q.Pending == 0, "unexpected pulse");
    static void Pulse(HapticPulse p, string kind, float strong, float weak, int duration)
    {
        Check(p.Kind == kind && Math.Abs(p.Strong - strong) < .00001f
            && Math.Abs(p.Weak - weak) < .00001f && p.DurationMs == duration, "wrong " + kind + " pulse");
    }
    static void Main()
    {
        var s = new NativeSettings();
        Check(s.Vibration, "original browser rumble default true");
        s.Adjust(11, -1); Check(!s.Vibration && s.Sfx == 1, "vibration off independent of effects");
        s.Adjust(11, 1); Check(s.Vibration && s.Sfx == 1, "vibration on independent of effects");
        var store = new Memory(); s.Save(store);
        Check(store.Data[NativeSettings.Prefix + "vibration"] == "1", "allowlisted local vibration key");
        store.Data[NativeSettings.Prefix + "vibration"] = "0";
        Check(!NativeSettings.Load(store).Vibration, "persistent off");
        store.Data[NativeSettings.Prefix + "vibration"] = "invalid";
        Check(NativeSettings.Load(store).Vibration, "invalid defaults to browser true");
        s.Reset(); Check(s.Vibration && s.Sfx == 1, "reset both prefs");

        var q = new SourceHaptics();
        q.Begin(1, 2, 3, 7, 1, true, 10);
        q.Snapshot(1, 2, 3, 7, true, 100, 0, 11.05); Empty(q); // no invented prior health
        q.Snapshot(1, 2, 3, 7, true, 40, 0, 11.1);
        q.Snapshot(1, 2, 3, 7, true, 100, 0, 11.2); // coalesced net 0 may not erase damage
        Pulse(Take(q), "damage", .2f, .3f, 120); Empty(q);
        q.Snapshot(1, 2, 3, 7, false, 0, 0, 11.3);
        Pulse(Take(q), "damage", 100f / 300f, .3f, 120);
        Pulse(Take(q), "death", 1, 1, 500); Empty(q); // fatal damage must precede death
        q.Kill(1, 2, 3, 7, 9, 7, true, 11.31); Empty(q); // snapshot already killed this life
        q.Kill(1, 2, 3, 7, 7, 7, true, 11.32); Empty(q); // self-kill never awards kill
        q.Spawn(1, 2, 3, 7, 2, 12);
        q.Kill(1, 2, 3, 7, 9, 7, false, 13.1); Empty(q);
        q.Kill(1, 2, 3, 7, 9, 7, true, 13.2); Pulse(Take(q), "death", 1, 1, 500);
        q.Kill(1, 2, 3, 7, 9, 7, true, 13.3); Empty(q);
        q.Spawn(1, 2, 3, 7, 2, 13.5); Empty(q); // duplicate spawn does not refresh same life
        q.Spawn(1, 2, 3, 7, 3, 14); q.Snapshot(1, 2, 3, 7, true, 120, 0, 14.1);
        q.Kill(1, 2, 3, 7, 7, 8, false, 14.2); Empty(q);
        q.Kill(1, 2, 3, 7, 7, 8, true, 14.3); Pulse(Take(q), "kill", .2f, .5f, 150);
        q.Kill(2, 2, 3, 7, 7, 8, true, 14.4); Empty(q);
        q.Kill(1, 3, 3, 7, 7, 8, true, 14.4); Empty(q);
        q.Kill(1, 2, 4, 7, 7, 8, true, 14.4); Empty(q);
        q.Kill(1, 2, 3, 8, 7, 8, true, 14.4); Empty(q);
        q.Snapshot(1, 2, 3, 7, true, 119, 0, 14.5); Empty(q); // >1 strict damage
        q.Snapshot(1, 2, 3, 7, true, 117, 0, 14.6);
        Pulse(Take(q), "damage", .15f, .3f, 120); Empty(q);
        q.Snapshot(1, 2, 3, 7, true, -1, 0, 14.7); Empty(q); // invalid cannot seed damage
        q.Snapshot(1, 2, 3, 7, true, 20, 0, 14.8); Empty(q);
        q.Snapshot(1, 2, 3, 7, true, 18, 0, 14.9);
        Pulse(Take(q), "damage", .15f, .3f, 120);
        q.DropPending(); Check(q.Current(1, 2, 3, 7), "focus stop preserves scoped life");
        for (int i = 0; i < 1000; i++) q.Kill(1, 2, 3, 7, 7, 8, true, 15);
        Check(q.Pending == 32, "presentation queue must be bounded");
        Check(!q.TryTake(1, 2, 4, 7, out _), "stale MID must never play"); Empty(q);
        q.Begin(2, 3, 5, 7, 1, true, 30);
        q.Snapshot(2, 3, 5, 7, true, 100, 0, 30.1);
        q.Snapshot(2, 3, 5, 7, false, 0, 0, 30.2);
        Check(q.Pending == 1 && Take(q, 2, 3, 5).Kind == "damage", "early death grace");
        q.Snapshot(2, 3, 5, 7, false, 0, 0, 31.2);
        Check(Take(q, 2, 3, 5).Kind == "death", "death after source grace");
        q.Clear(); Empty(q);
        var self = new SourceHaptics();
        self.Begin(1, 2, 3, 7, 1, true, 10);
        self.Kill(1, 2, 3, 7, 7, 7, true, 12);
        Pulse(Take(self), "kill", .2f, .5f, 150);
        Pulse(Take(self), "death", 1, 1, 500);
        self.Kill(1, 2, 3, 7, 7, 7, true, 12.1); Empty(self);
        var stale = new SourceHaptics();
        stale.Begin(1, 2, 3, 7, 1, true, 10);
        stale.Snapshot(1, 2, 3, 7, true, 100, 0, 11);
        stale.Snapshot(1, 2, 3, 7, true, 40, 0, 11.1);
        Check(stale.Pending == 1, "old accepted damage exists before spawn");
        stale.Spawn(1, 2, 3, 7, 2, 11.2);
        Empty(stale); Check(stale.OwnSpawn == 2, "accepted new life retires prior pulse");
        stale.Snapshot(1, 2, 3, 7, true, 100, 0, 11.3); Empty(stale);
        stale.Spawn(1, 2, 3, 7, 2, 11.4); Empty(stale); // duplicate cannot start life
        stale.Snapshot(1, 2, 3, 7, true, 40, 0, 11.5);
        Pulse(Take(stale), "damage", .2f, .3f, 120); Empty(stale);
        stale.Kill(1, 2, 4, 7, 7, 7, true, 11.6); Empty(stale); // wrong MID

        var death = new DeathPresentation(); death.Match(1, 2, 7, 1, true);
        death.Other(8, true);
        Check(death.Kill(7, 8, "Own", "Enemy", null, 12), "accepted remote kill");
        Check(!death.Kill(7, 8, "Own", "Enemy", null, 12.1), "duplicate remote kill rejected");
        Check(death.Kill(8, 7, "Enemy", "Own", null, 12.2), "accepted own death");
        Check(!death.Kill(8, 7, "Enemy", "Own", null, 12.3), "duplicate own death rejected");
        Console.WriteLine("PASS actual C#9 Core haptic queue, accepted kill dedupe, preferences");
    }
    sealed class Memory : ISettingsStore
    {
        public readonly Dictionary<string, string> Data = new Dictionary<string, string>();
        public string Read(string key) => Data.TryGetValue(key, out string value) ? value : null;
        public void Write(string key, string value) => Data[key] = value;
    }
}
