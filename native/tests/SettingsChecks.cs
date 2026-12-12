using System;
using System.Collections.Generic;
using Qub3.UnityClient;

class Test
{
    sealed class Memory : ISettingsStore
    {
        public readonly Dictionary<string, string> Data = new Dictionary<string, string>();

        public string Read(string key) => Data.TryGetValue(key, out var value) ? value : null;

        public void Write(string key, string value)
        {
            if (
                !key.StartsWith(NativeSettings.Prefix)
                && !key.StartsWith(NativeSettings.AudioPrefix)
            )
                throw new Exception("unauthorized key");
            Data[key] = value;
        }
    }

    static void Eq<T>(T a, T b)
    {
        if (!Equals(a, b))
            throw new Exception("Expected " + b + " got " + a);
    }

    static void Main()
    {
        var m = new Memory();
        var s = NativeSettings.Load(m);
        Eq(s.FrameCap, 0);
        Eq(s.Fov, 70);
        Eq(s.Master, .8f);
        Eq(s.Music, .65f);
        Eq(s.Engine, 1f);
        Eq(s.BackgroundMute, true);
        Eq(s.Vsync, true);
        Eq(s.Cockpit, false);
        Eq(s.EnhancedGraphics, true);
        foreach (int cap in NativeSettings.FrameCaps)
        {
            s.FrameCap = cap;
            s.Save(m);
            Eq(NativeSettings.Load(m).FrameCap, cap);
        }
        s.FrameCap = 5;
        s.Fov = 999;
        s.Master = float.NaN;
        s.Music = float.PositiveInfinity;
        s.Engine = float.NegativeInfinity;
        s.Save(m);
        Eq(s.FrameCap, 0);
        Eq(s.Fov, 100);
        Eq(s.Master, .8f);
        Eq(s.Music, .65f);
        Eq(s.Engine, 1f);
        m.Data[NativeSettings.Prefix + "frameCap"] = "nan";
        m.Data[NativeSettings.Prefix + "fov"] = "-2147483648";
        m.Data[NativeSettings.AudioPrefix + "master"] = "Infinity";
        m.Data[NativeSettings.AudioPrefix + "music"] = "-4";
        m.Data[NativeSettings.AudioPrefix + "eng"] = "9";
        m.Data[NativeSettings.Prefix + "vsync"] = "true";
        s = NativeSettings.Load(m);
        Eq(s.FrameCap, 0);
        Eq(s.Fov, 60);
        Eq(s.Master, .8f);
        Eq(s.Music, 0f);
        Eq(s.Engine, 1f);
        Eq(s.Vsync, true);
        foreach (string bad in new[] { "NaN", "Infinity", "-Infinity", "garbage" })
        {
            m.Data[NativeSettings.AudioPrefix + "eng"] = bad;
            Eq(NativeSettings.Load(m).Engine, 1f);
        }
        m.Data[NativeSettings.AudioPrefix + "eng"] = "-3";
        Eq(NativeSettings.Load(m).Engine, 0f);
        m.Data[NativeSettings.AudioPrefix + "eng"] = "0.4";
        Eq(NativeSettings.Load(m).Engine, .4f);
        s.Reset();
        Eq(s.Fov, 70);
        Eq(s.Music, .65f);
        Eq(s.Engine, 1f);
        s.Engine = .35f;
        s.Save(m);
        Eq(NativeSettings.Load(m).Engine, .35f);
        s.Reset();
        s.Save(m);
        Eq(NativeSettings.Load(m).Engine, 1f);
        s.Adjust(2, 1);
        Eq(s.FrameCap, 30);
        s.Adjust(3, -999);
        Eq(s.Fov, 60);
        s.Adjust(3, int.MaxValue);
        Eq(s.Fov, 100);
        s.Adjust(3, int.MinValue);
        Eq(s.Fov, 60);
        s.Adjust(5, 999);
        Eq(s.Master, 1f);
        s.Adjust(7, -999);
        Eq(s.Engine, 0f);
        s.Adjust(7, 999);
        Eq(s.Engine, 1f);
        s.Adjust(8, -1);
        Eq(s.BackgroundMute, false);
        s.Adjust(9, -1);
        Eq(s.EnhancedGraphics, false);
        s.Save(m);
        Eq(NativeSettings.Load(m).EnhancedGraphics, false);
        Eq(m.Data.Count, 10);
        string[] allowed = { "fullscreen", "vsync", "frameCap", "fov", "cockpit", "enhancedGraphics" };
        string[] audioAllowed = { "master", "music", "eng", "bgMute" };
        foreach (var key in m.Data.Keys)
        {
            var stem = key.StartsWith(NativeSettings.AudioPrefix)
                ? key.Substring(NativeSettings.AudioPrefix.Length)
                : key.Substring(NativeSettings.Prefix.Length);
            if (
                Array.IndexOf(
                    key.StartsWith(NativeSettings.AudioPrefix) ? audioAllowed : allowed,
                    stem
                ) < 0
            )
                throw new Exception("unknown preference key: " + key);
        }
        foreach (var key in m.Data.Keys)
            if (key.Contains("account") || key.Contains("token") || key.Contains("progress"))
                throw new Exception("authority leak");
        Console.WriteLine("settings model PASS");
    }
}
