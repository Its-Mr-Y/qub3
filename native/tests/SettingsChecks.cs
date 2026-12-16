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
                && !key.StartsWith(NativeSettings.VisualPrefix)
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
        Eq(s.Sfx, 1f);
        Eq(s.BackgroundMute, true);
        Eq(s.Vibration, true);
        Eq(s.VisualBloom, true);
        Eq(s.VisualShadows, true);
        Eq(s.VisualAtmosphere, true);
        Eq(s.VisualMaterials, true);
        Eq(s.VisualDetail, true);
        Eq(s.VisualCombat, true);
        Eq(s.VisualQuality, NativeVisualQuality.Ultra);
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
        s.Sfx = float.NaN;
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
        m.Data[NativeSettings.AudioPrefix + "sfx"] = "Infinity";
        m.Data[NativeSettings.Prefix + "vibration"] = "0";
        m.Data[NativeSettings.VisualPrefix + "bloom"] = "0";
        m.Data[NativeSettings.VisualPrefix + "shadows"] = "0";
        m.Data[NativeSettings.VisualPrefix + "atmosphere"] = "0";
        m.Data[NativeSettings.VisualPrefix + "materials"] = "0";
        m.Data[NativeSettings.VisualPrefix + "detail"] = "0";
        m.Data[NativeSettings.VisualPrefix + "combat"] = "0";
        m.Data[NativeSettings.Prefix + "quality"] = "medium";
        m.Data[NativeSettings.Prefix + "vsync"] = "true";
        s = NativeSettings.Load(m);
        Eq(s.FrameCap, 0);
        Eq(s.Fov, 60);
        Eq(s.Master, .8f);
        Eq(s.Music, 0f);
        Eq(s.Engine, 1f);
        Eq(s.Vsync, true);
        Eq(s.Vibration, false);
        Eq(s.VisualBloom, false);
        Eq(s.VisualShadows, false);
        Eq(s.VisualAtmosphere, false);
        Eq(s.VisualMaterials, false);
        Eq(s.VisualDetail, false);
        Eq(s.VisualCombat, false);
        Eq(s.VisualQuality, NativeVisualQuality.Medium);
        foreach (string bad in new[] { "NaN", "Infinity", "-Infinity", "garbage" })
        {
            m.Data[NativeSettings.AudioPrefix + "eng"] = bad;
            Eq(NativeSettings.Load(m).Engine, 1f);
        }
        m.Data[NativeSettings.AudioPrefix + "eng"] = "-3";
        Eq(NativeSettings.Load(m).Engine, 0f);
        m.Data[NativeSettings.AudioPrefix + "eng"] = "0.4";
        Eq(NativeSettings.Load(m).Engine, .4f);
        foreach (string bad in new[] { "NaN", "Infinity", "-Infinity", "garbage" })
        {
            m.Data[NativeSettings.AudioPrefix + "sfx"] = bad;
            Eq(NativeSettings.Load(m).Sfx, 1f);
        }
        m.Data[NativeSettings.AudioPrefix + "sfx"] = "-3";
        Eq(NativeSettings.Load(m).Sfx, 0f);
        m.Data[NativeSettings.AudioPrefix + "sfx"] = "7";
        Eq(NativeSettings.Load(m).Sfx, 1f);
        m.Data[NativeSettings.AudioPrefix + "sfx"] = "0.4";
        Eq(NativeSettings.Load(m).Sfx, .4f);
        m.Data[NativeSettings.VisualPrefix + "bloom"] = "bad";
        Eq(NativeSettings.Load(m).VisualBloom, true);
        m.Data[NativeSettings.VisualPrefix + "bloom"] = "0";
        Eq(NativeSettings.Load(m).VisualBloom, false);
        m.Data[NativeSettings.VisualPrefix + "bloom"] = "1";
        foreach (string bad in new[] { "Medium", "LOW", "Ultra", "unknown", "", "1", "NaN", "high ", "false" })
        {
            m.Data[NativeSettings.Prefix + "quality"] = bad;
            Eq(NativeSettings.Load(m).VisualQuality, NativeVisualQuality.Ultra);
        }
        m.Data[NativeSettings.Prefix + "quality"] = "low";
        Eq(NativeSettings.Load(m).VisualQuality, NativeVisualQuality.Low);
        m.Data[NativeSettings.Prefix + "quality"] = "high";
        Eq(NativeSettings.Load(m).VisualQuality, NativeVisualQuality.High);
        m.Data[NativeSettings.Prefix + "quality"] = "ultra";
        Eq(NativeSettings.Load(m).VisualQuality, NativeVisualQuality.Ultra);
        m.Data[NativeSettings.Prefix + "quality"] = "medium";
        foreach (var key in new[] { NativeSettings.VisualPrefix + "shadows", NativeSettings.VisualPrefix + "atmosphere", NativeSettings.VisualPrefix + "materials", NativeSettings.VisualPrefix + "detail", NativeSettings.VisualPrefix + "combat" })
        {
            m.Data[key] = "garbage";
            Eq(NativeSettings.Load(m).VisualShadows, key == NativeSettings.VisualPrefix + "shadows");
            Eq(NativeSettings.Load(m).VisualAtmosphere, key == NativeSettings.VisualPrefix + "atmosphere");
            Eq(NativeSettings.Load(m).VisualMaterials, key == NativeSettings.VisualPrefix + "materials");
            Eq(NativeSettings.Load(m).VisualDetail, key == NativeSettings.VisualPrefix + "detail");
            Eq(NativeSettings.Load(m).VisualCombat, key == NativeSettings.VisualPrefix + "combat");
            m.Data[key] = "0";
        }
        s.Reset();
        Eq(s.Fov, 70);
        Eq(s.Music, .65f);
        Eq(s.Engine, 1f);
        Eq(s.Sfx, 1f);
        Eq(s.Vibration, true);
        Eq(s.VisualBloom, true);
        Eq(s.VisualShadows, true);
        Eq(s.VisualAtmosphere, true);
        Eq(s.VisualMaterials, true);
        Eq(s.VisualDetail, true);
        Eq(s.VisualCombat, true);
        Eq(s.VisualQuality, NativeVisualQuality.Ultra);
        s.Engine = .35f;
        s.Sfx = .45f;
        s.Vibration = false;
        s.VisualBloom = false;
        s.VisualShadows = false;
        s.VisualAtmosphere = false;
        s.VisualMaterials = false;
        s.VisualDetail = false;
        s.VisualCombat = false;
        s.VisualQuality = NativeVisualQuality.Low;
        s.Save(m);
        Eq(NativeSettings.Load(m).Engine, .35f);
        Eq(NativeSettings.Load(m).Sfx, .45f);
        Eq(NativeSettings.Load(m).Vibration, false);
        Eq(NativeSettings.Load(m).VisualBloom, false);
        Eq(NativeSettings.Load(m).VisualShadows, false);
        Eq(NativeSettings.Load(m).VisualAtmosphere, false);
        Eq(NativeSettings.Load(m).VisualMaterials, false);
        Eq(NativeSettings.Load(m).VisualDetail, false);
        Eq(NativeSettings.Load(m).VisualCombat, false);
        Eq(NativeSettings.Load(m).VisualQuality, NativeVisualQuality.Low);
        s.Reset();
        s.Save(m);
        Eq(NativeSettings.Load(m).Engine, 1f);
        Eq(NativeSettings.Load(m).Sfx, 1f);
        Eq(NativeSettings.Load(m).Vibration, true);
        Eq(NativeSettings.Load(m).VisualBloom, true);
        Eq(NativeSettings.Load(m).VisualShadows, true);
        Eq(NativeSettings.Load(m).VisualAtmosphere, true);
        Eq(NativeSettings.Load(m).VisualMaterials, true);
        Eq(NativeSettings.Load(m).VisualDetail, true);
        Eq(NativeSettings.Load(m).VisualCombat, true);
        Eq(NativeSettings.Load(m).VisualQuality, NativeVisualQuality.Ultra);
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
        Eq(s.Sfx, 1f);
        s.Adjust(7, 999);
        Eq(s.Engine, 1f);
        s.Adjust(8, -1);
        Eq(s.BackgroundMute, false);
        s.Adjust(10, -999);
        Eq(s.Sfx, 0f);
        s.Adjust(10, 999);
        Eq(s.Sfx, 1f);
        s.Adjust(11, -1);
        Eq(s.Vibration, false);
        s.Adjust(11, 1);
        Eq(s.Vibration, true);
        s.Adjust(12, -1);
        Eq(s.VisualBloom, false);
        Eq(s.EnhancedGraphics, true);
        Eq(s.Vibration, true);
        s.Adjust(12, 1);
        Eq(s.VisualBloom, true);
        s.Adjust(13, -1);
        Eq(s.VisualShadows, false);
        Eq(s.EnhancedGraphics, true);
        s.Adjust(14, -1);
        Eq(s.VisualQuality, NativeVisualQuality.High);
        s.Adjust(14, -1);
        Eq(s.VisualQuality, NativeVisualQuality.Medium);
        s.Adjust(14, -999);
        Eq(s.VisualQuality, NativeVisualQuality.Low);
        s.Adjust(14, 1);
        Eq(s.VisualQuality, NativeVisualQuality.Medium);
        s.Adjust(14, 1);
        Eq(s.VisualQuality, NativeVisualQuality.High);
        s.Adjust(14, 1);
        Eq(s.VisualQuality, NativeVisualQuality.Ultra);
        s.Adjust(14, 1);
        Eq(s.VisualQuality, NativeVisualQuality.Cinematic);
        s.Save(m);
        Eq(NativeSettings.Load(m).VisualQuality, NativeVisualQuality.Cinematic);
        s.Adjust(14, 999);
        Eq(s.VisualQuality, NativeVisualQuality.Cinematic);
        s.Adjust(14, -1);
        Eq(s.VisualQuality, NativeVisualQuality.Ultra);
        s.Adjust(15, -1);
        Eq(s.VisualAtmosphere, false);
        s.Adjust(16, -1);
        Eq(s.VisualMaterials, false);
        Eq(s.VisualDetail, true);
        s.Adjust(17, -1);
        Eq(s.VisualDetail, false);
        s.Adjust(16, 1);
        Eq(s.VisualMaterials, true);
        s.Adjust(16, -1);
        Eq(s.VisualMaterials, false);
        s.Adjust(89, -1);
        Eq(s.VisualCombat, false);
        Eq(s.EnhancedGraphics, true);
        s.Adjust(89, 1);
        Eq(s.VisualCombat, true);
        s.Adjust(9, -1);
        Eq(s.VisualBloom, true);
        Eq(s.VisualShadows, false);
        Eq(s.VisualAtmosphere, false);
        Eq(s.VisualMaterials, false);
        Eq(s.VisualDetail, false);
        Eq(s.VisualCombat, true);
        Eq(s.EnhancedGraphics, false);
        s.Save(m);
        Eq(NativeSettings.Load(m).EnhancedGraphics, false);
        Eq(m.Data.Count, 27);
        Eq(m.Data[NativeSettings.VisualPrefix + "reducedCameraMotion"], "0");
        Eq(m.Data[NativeSettings.VisualPrefix + "renderScale"], "1");
        Eq(m.Data[NativeSettings.VisualPrefix + "combat"], "1");
        string[] allowed = { "fullscreen", "windowMode", "vsync", "frameCap", "fov", "cockpit", "enhancedGraphics", "vibration", "quality" };
        string[] visualAllowed = { "bloom", "shadows", "atmosphere", "materials", "detail", "combat", "renderScale", "reducedCameraMotion", "dynRes", "ssr", "ssao", "godRays", "lensFx" };
        string[] audioAllowed = { "master", "music", "eng", "sfx", "bgMute" };
        foreach (var key in m.Data.Keys)
        {
            bool audio = key.StartsWith(NativeSettings.AudioPrefix);
            bool visual = key.StartsWith(NativeSettings.VisualPrefix);
            var stem = audio ? key.Substring(NativeSettings.AudioPrefix.Length)
                : visual ? key.Substring(NativeSettings.VisualPrefix.Length)
                : key.Substring(NativeSettings.Prefix.Length);
            if (
                Array.IndexOf(
                    audio ? audioAllowed : visual ? visualAllowed : allowed,
                    stem
                ) < 0
            )
                throw new Exception("unknown preference key: " + key);
        }
        // The current settings expose four separate visual effects, not one quality umbrella.
        // Exercise both values and reload each preference rather than only accepting its key.
        foreach (bool enabled in new[] { false, true })
        {
            s.VisualSsr = s.VisualSsao = s.VisualGodRays = s.VisualLensFx = enabled;
            s.Save(m);
            var effects = NativeSettings.Load(m);
            Eq(effects.VisualSsr, enabled);
            Eq(effects.VisualSsao, enabled);
            Eq(effects.VisualGodRays, enabled);
            Eq(effects.VisualLensFx, enabled);
            foreach (string effect in new[] { "ssr", "ssao", "godRays", "lensFx" })
                Eq(m.Data[NativeSettings.VisualPrefix + effect], enabled ? "1" : "0");
        }
        s.VisualQuality = (NativeVisualQuality)(-50);
        s.Save(m);
        Eq(s.VisualQuality, NativeVisualQuality.Ultra);
        Eq(m.Data[NativeSettings.Prefix + "quality"], "ultra");
        s.VisualQuality = (NativeVisualQuality)999;
        s.Save(m);
        Eq(s.VisualQuality, NativeVisualQuality.Ultra);
        Eq(m.Data[NativeSettings.Prefix + "quality"], "ultra");
        foreach (var key in m.Data.Keys)
            if (key.Contains("account") || key.Contains("token") || key.Contains("progress"))
                throw new Exception("authority leak");
        s.ResolutionChoiceMade = true;
        s.ResolutionWidth = 3440;
        s.ResolutionHeight = 1440;
        s.Save(m);
        Eq(m.Data[NativeSettings.Prefix + "resolution"], "3440x1440");
        var resLoaded = NativeSettings.Load(m);
        Eq(resLoaded.ResolutionChoiceMade, true);
        Eq(resLoaded.ResolutionWidth, 3440);
        Eq(resLoaded.ResolutionHeight, 1440);
        s.Reset();
        Eq(s.ResolutionWidth, 0);
        Eq(s.ResolutionHeight, 0);
        s.Save(m);
        Eq(m.Data[NativeSettings.Prefix + "resolution"], "auto");
        Console.WriteLine("settings model PASS");
    }
}
