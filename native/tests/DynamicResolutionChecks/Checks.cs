using System;
using System.Collections.Generic;
using Qub3.UnityClient;

static class Checks
{
    sealed class Store : ISettingsStore
    {
        public readonly Dictionary<string, string> Data = new Dictionary<string, string>();
        public string Read(string key) => Data.TryGetValue(key, out string v) ? v : null;
        public void Write(string key, string value) => Data[key] = value;
    }
    static void Need(bool b, string m) { if (!b) throw new Exception("FAIL: " + m); }
    static bool Near(float a, float b) => Math.Abs(a - b) < .0001f;

    // Feed one 1000 ms window of constant frame time; returns K afterwards.
    static float Window(NativeDynamicResolution d, float ms, int cap = 0, bool enabled = true, bool flight = true)
    {
        for (float t = 0; t < 1000f; t += ms) d.Update(enabled, flight, ms, cap);
        return d.K;
    }

    static void Main()
    {
        // setting: default off, persists, whitelist key
        var st = new Store(); var s = NativeSettings.Load(st);
        Need(!s.DynamicResolution, "default off");
        s.Adjust(83, 1); Need(s.DynamicResolution, "adjust on"); s.Save(st);
        Need(st.Data[NativeSettings.VisualPrefix + "dynRes"] == "1", "persisted");
        Need(NativeSettings.Load(st).DynamicResolution, "reload on");
        s.Reset(); Need(!s.DynamicResolution, "reset off");

        var d = new NativeDynamicResolution();
        Need(d.K == 1f, "starts at 1");
        d.Update(true, true, 16f, 0); // first flight frame ignored
        // steady 16.7ms frames: avg == best -> no step down; stays 1
        Need(Window(d, 16.7f) == 1f, "steady stays 1");
        // slow window: best decays only slowly, so a jump to 40ms is >1.2x target -> step down .1
        Window(d, 16.7f);
        float k1 = Window(d, 40f);
        Need(Near(k1, .9f), "step down .1 got " + k1);
        float prev = k1;
        for (int i = 0; i < 20; i++) Window(d, 40f);
        Need(Near(d.K, .6f), "clamp at .6 got " + d.K);
        // recover to fast frames: avg < 1.05 * target (target = decayed best) -> up .05 per window
        float k2 = Window(d, 8f);
        Need(Near(k2, .65f) || Near(k2, .6f) || k2 > .6f, "steps up eventually");
        for (int i = 0; i < 40; i++) Window(d, 8f);
        Need(Near(d.K, 1f), "clamp at 1 got " + d.K);

        // fps cap raises target: 30ms frames with cap 30 are at target -> no step down
        var c = new NativeDynamicResolution();
        c.Update(true, true, 30f, 30);
        Need(Window(c, 33.3f, 30) == 1f, "capped steady stays 1");

        // reset when setting off / outside flight
        var r = new NativeDynamicResolution();
        r.Update(true, true, 16f, 0); Window(r, 16f); Window(r, 50f);
        Need(r.K < 1f, "dropped before reset");
        Need(r.Update(true, false, 50f, 0) && r.K == 1f, "reset outside flight");
        r.Update(true, true, 16f, 0); Window(r, 16f); Window(r, 50f); Need(r.K < 1f, "dropped again");
        Need(r.Update(false, true, 50f, 0) && r.K == 1f, "reset when off");

        // effective scale below fixed minimum is accepted for dynamic only
        Need(Near(NativeDynamicResolution.Effective(.5f, .6f), .3f), "effective .3");
        Need(!NativeRenderScaleSizing.TrySize(1280, 720, .3f, 8192, out _, out _), "fixed validation still rejects .3");
        Need(NativeRenderScaleSizing.TrySize(1280, 720, .5f * .6f, 8192, out int w, out int h, NativeRenderScaleSizing.DynamicMin)
            && w == 384 && h == 216, "dynamic accepts .3 -> " + w + "x" + h);
        Need(!NativeRenderScaleSizing.TrySize(1280, 720, .2f, 8192, out _, out _, NativeRenderScaleSizing.DynamicMin), "dynamic rejects .2");
        Need(NativeSettings.SafeRenderScale(.3f) == .5f, "setting clamp unchanged");
        Console.WriteLine("DynamicResolutionChecks OK");
    }
}
