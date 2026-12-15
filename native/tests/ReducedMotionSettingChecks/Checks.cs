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
            if (!key.StartsWith(NativeSettings.VisualPrefix, StringComparison.Ordinal)
                && !key.StartsWith(NativeSettings.AudioPrefix, StringComparison.Ordinal)
                && !key.StartsWith(NativeSettings.Prefix, StringComparison.Ordinal))
                throw new Exception("unknown preference key");
            Data[key] = value;
        }
    }
    static void Need(bool ok, string message) { if (!ok) throw new Exception(message); }
    static void Main()
    {
        var store = new Store();
        var settings = NativeSettings.Load(store);
        Need(!settings.ReducedCameraMotion, "missing setting defaults off, not inferred from browser");
        settings.Adjust(82, 1);
        Need(settings.ReducedCameraMotion, "normal Video direction enables motion preference");
        settings.Save(store);
        string key = NativeSettings.VisualPrefix + "reducedCameraMotion";
        Need(store.Data[key] == "1" && NativeSettings.Load(store).ReducedCameraMotion,
            "true persisted as one client-only nonsecret preference");
        settings.Adjust(82, -1);
        settings.Save(store);
        Need(store.Data[key] == "0" && !NativeSettings.Load(store).ReducedCameraMotion,
            "false persisted and reloadable");
        store.Data[key] = "invalid";
        Need(!NativeSettings.Load(store).ReducedCameraMotion, "invalid persisted boolean falls back off");
        settings.Adjust(82, 1);
        foreach (var preset in new[] { NativeGraphicsPreset.Low, NativeGraphicsPreset.Medium, NativeGraphicsPreset.High })
        {
            NativeGraphicsPresets.Apply(settings, preset);
            Need(settings.ReducedCameraMotion, "graphics preset never changes motion accessibility choice");
            settings.Save(store);
            Need(NativeSettings.Load(store).ReducedCameraMotion, "preset round-trip retains motion choice");
        }
        var shake = new DamageCameraShake();
        var scope = new DamageCameraShake.Scope(4, 22, 3, 9, 1);
        shake.Frame(scope, true, false, 200, 100, 0, false, false);
        shake.Frame(scope, true, true, 50, 50, 0, false, false);
        Need(shake.Intensity > 0, "accepted own damage produces existing camera pulse");
        var reduced = shake.Frame(scope, true, true, 50, 50, 0, false, settings.ReducedCameraMotion);
        Need(shake.Intensity == 0 && reduced.X == 0 && reduced.Y == 0,
            "current existing model immediately retires accepted pulse under reduced motion");
        var resumed = shake.Frame(scope, true, true, 50, 50, 0, false, false);
        Need(shake.Intensity == 0 && resumed.X == 0 && resumed.Y == 0,
            "resume does not replay accepted damage");
        settings.Reset();
        Need(!settings.ReducedCameraMotion, "reset defaults to original camera feedback");
        settings.Save(store);
        Need(!NativeSettings.Load(store).ReducedCameraMotion, "reset saved value loads default");
        Console.WriteLine("reduced motion preference and accepted-damage model hook: PASS (offline only)");
    }
}
