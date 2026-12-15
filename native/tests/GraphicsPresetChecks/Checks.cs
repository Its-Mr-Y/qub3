using System;
using System.Collections.Generic;
using Qub3.UnityClient;

sealed class Checks
{
    sealed class Store : ISettingsStore
    {
        public readonly Dictionary<string, string> Data = new Dictionary<string, string>();
        public string Read(string key) => Data.TryGetValue(key, out var value) ? value : null;
        public void Write(string key, string value)
        {
            if (!key.StartsWith(NativeSettings.Prefix, StringComparison.Ordinal)
                && !key.StartsWith(NativeSettings.AudioPrefix, StringComparison.Ordinal)
                && !key.StartsWith(NativeSettings.VisualPrefix, StringComparison.Ordinal))
                throw new Exception("foreign key " + key);
            Data[key] = value;
        }
    }
    static void Eq<T>(T actual, T expected)
    {
        if (!Equals(actual, expected)) throw new Exception("Expected " + expected + ", got " + actual);
    }
    static void Main()
    {
        var s = new NativeSettings();
        var store = new Store();
        Eq(s.GraphicsPreset, NativeGraphicsPreset.Custom);
        Eq(s.PresetChoiceMade, false);
        Eq(s.VisualQuality, NativeVisualQuality.Ultra);
        s.Master = .35f; s.VisualShadows = false; s.Fullscreen = false;
        foreach (var tier in new[] { NativeGraphicsPreset.Low, NativeGraphicsPreset.Medium, NativeGraphicsPreset.High, NativeGraphicsPreset.Ultra })
        {
            if (tier == NativeGraphicsPreset.Ultra)
            {
                s.EnhancedGraphics = false; s.VisualBloom = false; s.VisualShadows = false;
                s.VisualAtmosphere = false; s.VisualMaterials = false; s.VisualDetail = false; s.VisualCombat = false;
            }
            NativeGraphicsPresets.Apply(s, tier);
            Eq(s.GraphicsPreset, tier);
            Eq(s.PresetChoiceMade, true);
            Eq(s.FrameCap, tier == NativeGraphicsPreset.Low ? 60 : 0);
            Eq(s.RenderScale, tier == NativeGraphicsPreset.Low ? .7f : tier == NativeGraphicsPreset.Medium ? .9f : 1f);
            Eq(s.DynamicResolution, tier < NativeGraphicsPreset.High);
            Eq(s.VisualQuality, (NativeVisualQuality)((int)tier - 1));
            Eq(s.VisualAntiAliasing, tier >= NativeGraphicsPreset.High);
            if (tier == NativeGraphicsPreset.Ultra)
            {
                Eq(s.EnhancedGraphics, true); Eq(s.VisualBloom, true); Eq(s.VisualShadows, true);
                Eq(s.VisualAtmosphere, true); Eq(s.VisualMaterials, true); Eq(s.VisualDetail, true); Eq(s.VisualCombat, true);
            }
            else Eq(s.VisualShadows, false);
            Eq(s.Master, .35f); Eq(s.Fullscreen, false);
            s.Save(store);
            var fresh = NativeSettings.Load(store);
            Eq(fresh.GraphicsPreset, tier); Eq(fresh.PresetChoiceMade, true); Eq(fresh.FrameCap, s.FrameCap);
            Eq(fresh.RenderScale, s.RenderScale); Eq(fresh.DynamicResolution, s.DynamicResolution);
            Eq(fresh.VisualQuality, s.VisualQuality); Eq(fresh.VisualAntiAliasing, s.VisualAntiAliasing);
            Eq(fresh.VisualShadows, tier == NativeGraphicsPreset.Ultra); Eq(fresh.Master, .35f); Eq(fresh.Fullscreen, false);
            Eq(store.Data[NativeSettings.VisualPrefix + "graphicsPreset"], tier.ToString().ToLowerInvariant());
            fresh.Adjust(13, tier == NativeGraphicsPreset.Ultra ? -1 : 1); // Independent flight shadows never redefine the preset.
            Eq(fresh.GraphicsPreset, tier); Eq(fresh.PresetChoiceMade, true);
            fresh.Adjust(14, tier == NativeGraphicsPreset.Low ? 1 : -1); // Individual effects adjustment labels it Custom.
            Eq(fresh.GraphicsPreset, NativeGraphicsPreset.Custom);
            fresh.Save(store);
            Eq(NativeSettings.Load(store).GraphicsPreset, NativeGraphicsPreset.Custom);
        }
        Eq(NativeGraphicsPresets.Next(NativeGraphicsPreset.Custom, 1), NativeGraphicsPreset.Low);
        Eq(NativeGraphicsPresets.Next(NativeGraphicsPreset.Custom, -1), NativeGraphicsPreset.Ultra);
        Eq(NativeGraphicsPresets.Next(NativeGraphicsPreset.Low, 1), NativeGraphicsPreset.Medium);
        Eq(NativeGraphicsPresets.Next(NativeGraphicsPreset.Medium, 1), NativeGraphicsPreset.High);
        Eq(NativeGraphicsPresets.Next(NativeGraphicsPreset.High, 1), NativeGraphicsPreset.Ultra);
        Eq(NativeGraphicsPresets.Next(NativeGraphicsPreset.Ultra, 1), NativeGraphicsPreset.Low);
        Eq(NativeGraphicsPresets.Next(NativeGraphicsPreset.Low, -1), NativeGraphicsPreset.Ultra);
        Eq(NativeGraphicsPresets.Next(NativeGraphicsPreset.Ultra, -1), NativeGraphicsPreset.High);
        NativeGraphicsPresets.Apply(s, NativeGraphicsPreset.Low);
        foreach (int row in new[] { 1, 2, 9, 12, 15, 16, 17, 89 })
        {
            NativeGraphicsPresets.Apply(s, NativeGraphicsPreset.Ultra);
            s.Adjust(row, -1);
            Eq(s.GraphicsPreset, NativeGraphicsPreset.Custom);
        }
        store.Data[NativeSettings.VisualPrefix + "graphicsPreset"] = "high";
        store.Data[NativeSettings.VisualPrefix + "msaa"] = "0";
        Eq(NativeSettings.Load(store).GraphicsPreset, NativeGraphicsPreset.Custom);
        NativeGraphicsPresets.Apply(s, NativeGraphicsPreset.Ultra);
        s.Save(store);
        store.Data[NativeSettings.Prefix + "quality"] = "high";
        Eq(NativeSettings.Load(store).GraphicsPreset, NativeGraphicsPreset.Custom);
        NativeGraphicsPresets.Apply(s, NativeGraphicsPreset.Ultra);
        s.Save(store);
        store.Data[NativeSettings.VisualPrefix + "msaa"] = "0";
        Eq(NativeSettings.Load(store).GraphicsPreset, NativeGraphicsPreset.Custom);
        NativeGraphicsPresets.Apply(s, NativeGraphicsPreset.Ultra);
        s.Save(store);
        store.Data[NativeSettings.VisualPrefix + "dynRes"] = "1";
        Eq(NativeSettings.Load(store).GraphicsPreset, NativeGraphicsPreset.Custom);
        store.Data[NativeSettings.VisualPrefix + "graphicsPreset"] = "invalid";
        Eq(NativeSettings.Load(store).GraphicsPreset, NativeGraphicsPreset.Custom);
        // Anti-aliasing row (id 86): a manual toggle is custom, recorded and survives a reload.
        var aa = new NativeSettings();
        var aaStore = new Store();
        aa.Adjust(86, -1);
        Eq(aa.VisualAntiAliasing, false); Eq(aa.GraphicsPreset, NativeGraphicsPreset.Custom); Eq(aa.PresetChoiceMade, true);
        aa.Save(aaStore);
        Eq(NativeSettings.Load(aaStore).VisualAntiAliasing, false);
        aa.Adjust(86, 1);
        aa.Save(aaStore);
        Eq(NativeSettings.Load(aaStore).VisualAntiAliasing, true);
        s.Reset(); Eq(s.GraphicsPreset, NativeGraphicsPreset.Custom); Eq(s.VisualQuality, NativeVisualQuality.Ultra);
        Console.WriteLine("graphics preset model and persistence checks: pass");
    }
}
