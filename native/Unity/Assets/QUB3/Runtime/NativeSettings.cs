using System;

namespace Qub3.UnityClient
{
    // Client-only preferences. No identity, session, gameplay outcomes or network messages.
    // Store implementations must never accept keys outside this allowlist.
    public interface ISettingsStore
    {
        string Read(string key);
        void Write(string key, string value);
    }

    public sealed class NativeSettings
    {
        public const string Prefix = "qub3.native.settings.";
        public const string AudioPrefix = "qub3.native.soundtrack.";
        public static readonly int[] FrameCaps = { 0, 30, 60, 120, 144, 165, 240 };
        public bool Fullscreen = true,
            Vsync = true,
            Cockpit,
            BackgroundMute = true,
            EnhancedGraphics = true;
        public int FrameCap = 0,
            Fov = 70;
        public float Master = .8f,
            Music = .65f,
            Engine = 1f;

        static bool ReadBool(ISettingsStore store, string key, bool fallback)
        {
            string raw = store.Read(key);
            if (raw == "1")
                return true;
            if (raw == "0")
                return false;
            return fallback;
        }

        static int ReadInt(ISettingsStore store, string key, int fallback)
        {
            return int.TryParse(
                store.Read(key),
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out int value
            )
                ? value
                : fallback;
        }

        static float ReadFloat(ISettingsStore store, string key, float fallback)
        {
            return
                float.TryParse(
                    store.Read(key),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out float value
                )
                && !float.IsNaN(value)
                && !float.IsInfinity(value)
                ? value
                : fallback;
        }

        public static int SafeCap(int cap)
        {
            foreach (int value in FrameCaps)
                if (value == cap)
                    return cap;
            return 0;
        }

        public void Clamp()
        {
            FrameCap = SafeCap(FrameCap);
            Fov = Math.Max(60, Math.Min(100, Fov));
            Master = Finite01(Master, .8f);
            Music = Finite01(Music, .65f);
            Engine = Finite01(Engine, 1f);
        }

        static float Finite01(float value, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value)
                ? fallback
                : Math.Max(0, Math.Min(1, value));

        public static NativeSettings Load(ISettingsStore store)
        {
            var s = new NativeSettings
            {
                Fullscreen = ReadBool(store, Prefix + "fullscreen", true),
                Vsync = ReadBool(store, Prefix + "vsync", true),
                FrameCap = ReadInt(store, Prefix + "frameCap", 0),
                Fov = ReadInt(store, Prefix + "fov", 70),
                Cockpit = ReadBool(store, Prefix + "cockpit", false),
                EnhancedGraphics = ReadBool(store, Prefix + "enhancedGraphics", true),
                Master = ReadFloat(store, AudioPrefix + "master", .8f),
                Music = ReadFloat(store, AudioPrefix + "music", .65f),
                Engine = ReadFloat(store, AudioPrefix + "eng", 1f),
                BackgroundMute = ReadBool(store, AudioPrefix + "bgMute", true),
            };
            s.Clamp();
            return s;
        }

        public void Reset()
        {
            var defaults = new NativeSettings();
            Fullscreen = defaults.Fullscreen;
            Vsync = defaults.Vsync;
            FrameCap = defaults.FrameCap;
            Fov = defaults.Fov;
            Cockpit = defaults.Cockpit;
            EnhancedGraphics = defaults.EnhancedGraphics;
            Master = defaults.Master;
            Music = defaults.Music;
            Engine = defaults.Engine;
            BackgroundMute = defaults.BackgroundMute;
        }

        public void Save(ISettingsStore store)
        {
            Clamp();
            store.Write(Prefix + "fullscreen", Fullscreen ? "1" : "0");
            store.Write(Prefix + "vsync", Vsync ? "1" : "0");
            store.Write(
                Prefix + "frameCap",
                FrameCap.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(
                Prefix + "fov",
                Fov.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(Prefix + "cockpit", Cockpit ? "1" : "0");
            store.Write(Prefix + "enhancedGraphics", EnhancedGraphics ? "1" : "0");
            store.Write(
                AudioPrefix + "master",
                Master.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(
                AudioPrefix + "music",
                Music.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(
                AudioPrefix + "eng",
                Engine.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            );
            store.Write(AudioPrefix + "bgMute", BackgroundMute ? "1" : "0");
        }

        public void Adjust(int row, int direction)
        {
            switch (row)
            {
                case 0:
                    Fullscreen = direction > 0;
                    break;
                case 1:
                    Vsync = direction > 0;
                    break;
                case 2:
                    int i = Array.IndexOf(FrameCaps, FrameCap);
                    FrameCap = FrameCaps[
                        Math.Max(0, Math.Min(FrameCaps.Length - 1, i + direction))
                    ];
                    break;
                case 3:
                    Fov = (int)Math.Max(60L, Math.Min(100L, (long)Fov + direction));
                    break;
                case 4:
                    Cockpit = direction > 0;
                    break;
                case 5:
                    Master += direction * .05f;
                    break;
                case 6:
                    Music += direction * .05f;
                    break;
                case 7:
                    Engine += direction * .05f;
                    break;
                case 8:
                    BackgroundMute = direction > 0;
                    break;
                case 9:
                    EnhancedGraphics = direction > 0;
                    break;
            }
            Clamp();
        }
    }
}
