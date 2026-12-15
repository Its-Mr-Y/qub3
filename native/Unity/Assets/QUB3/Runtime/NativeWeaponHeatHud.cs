using Qub3.Native;
using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Self-attaching overlay: browser reticle heat rings, OVERHEATED label, "Weapons overheated" warning
    // and the overheat 'oh' beep (square 300->120 Hz, 0.3 s). Reads accepted m.w telemetry only.
    [DefaultExecutionOrder(915)]
    public sealed class NativeWeaponHeatHud : MonoBehaviour
    {
        NativeApp app;
        GUIStyle big, warn;
        int themeRevision = -1;
        GameObject voiceChild;
        AudioSource voice;
        AudioClip clipOh;
        bool hot1, hot2;
        Texture2D trackPrimary, trackSecondary, fillPrimary, fillSecondary;
        float cachedHeat1 = -1f, cachedHeat2 = -1f;
        const int ArcTexSize = 256;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null && host.GetComponent<NativeWeaponHeatHud>() == null)
                host.gameObject.AddComponent<NativeWeaponHeatHud>();
        }

        void Awake() { app = GetComponent<NativeApp>(); }

        void EnsureVoice()
        {
            if (voice != null) return;
            voiceChild = new GameObject("QUB3 weapon overheat voice");
            voiceChild.transform.SetParent(transform, false);
            voice = voiceChild.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0;
            NativeAudioReverb.Add(voiceChild);
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000 || rate > 384000) rate = 48000;
            float[] pcm = CombatSfxDsp.RenderDry(CombatSound.Overheat, rate);
            clipOh = AudioClip.Create("weapon overheat", pcm.Length, 1, rate, false);
            clipOh.SetData(pcm, 0);
        }

        void Update()
        {
            bool muted = (app != null && app.EngineBusMuted) || NativeAudioBus.BackgroundMuted;
            if (voice != null && muted) voice.volume = 0f;
            var game = app != null ? app.CurrentGame : null;
            if (game == null || !game.LocalAlive || !game.Weapons.Known) { hot1 = hot2 = false; return; }
            var w = game.Weapons;
            // Browser shared.js:1163 + _partB.js:3015,3021: gunFire returns null once oh is set, so 'oh' fires once on the rising edge.
            bool edge = (w.PrimaryHot && !hot1) || (w.SecondaryHot && !hot2);
            if (edge)
            {
                EnsureVoice();
                if (!muted)
                {
                    float m = Mathf.Clamp01(PlayerPrefs.GetFloat("qub3.native.soundtrack.master", .8f));
                    float fx = Mathf.Clamp01(PlayerPrefs.GetFloat("qub3.native.soundtrack.sfx", 1f));
                    voice.Stop();
                    voice.clip = clipOh;
                    voice.volume = m * fx;
                    voice.Play();
                }
            }
            hot1 = w.PrimaryHot; hot2 = w.SecondaryHot;
        }

        void OnDisable() { if (voice != null) voice.Stop(); }

        void OnDestroy()
        {
            if (voiceChild != null) { Destroy(voiceChild); voiceChild = null; voice = null; }
            if (clipOh != null) { Destroy(clipOh); clipOh = null; }
            if (trackPrimary) { Destroy(trackPrimary); trackPrimary = null; }
            if (trackSecondary) { Destroy(trackSecondary); trackSecondary = null; }
            if (fillPrimary) { Destroy(fillPrimary); fillPrimary = null; }
            if (fillSecondary) { Destroy(fillSecondary); fillSecondary = null; }
        }

        static Color BandColor(int band) => band == 0 ? NativeUiTheme.Secondary
            : band == 1 ? NativeUiTheme.Gold : NativeUiTheme.Danger;

        static Texture2D BakeArcTexture(Texture2D existing, double a0, double sweep)
        {
            if (!existing)
            {
                existing = new Texture2D(ArcTexSize, ArcTexSize, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.DontSave,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
            }
            var pixels = new Color32[ArcTexSize * ArcTexSize];
            if (sweep <= 0.0005)
            {
                existing.SetPixels32(pixels);
                existing.Apply(false, false);
                return existing;
            }
            const float half = ArcTexSize * 0.5f;
            // Ring radius = 34 out of 40 world half-extent (leaves 6px margin for 3.6px stroke + AA).
            const float rPx = half * (34f / 40f);
            const float halfThick = half * (1.8f / 40f);
            const float aa = 1.25f;
            double twoPi = System.Math.PI * 2.0;
            double start = ((a0 % twoPi) + twoPi) % twoPi;
            double end = start + sweep;
            float sx0 = (float)System.Math.Cos(start) * rPx, sy0 = (float)System.Math.Sin(start) * rPx;
            float sx1 = (float)System.Math.Cos(end) * rPx, sy1 = (float)System.Math.Sin(end) * rPx;

            for (int y = 0; y < ArcTexSize; y++)
            {
                // Texture y=0 is bottom of GUI rect, y=size-1 is top -> invert dy to match IMGUI screen +Y down.
                float dy = half - (y + 0.5f);
                int row = y * ArcTexSize;
                for (int x = 0; x < ArcTexSize; x++)
                {
                    float dx = (x + 0.5f) - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (Mathf.Abs(r - rPx) > halfThick + aa + 2f) continue;

                    double ang = System.Math.Atan2(dy, dx);
                    double rel = ((ang - start) % twoPi + twoPi) % twoPi;
                    float dist;
                    if (rel <= sweep)
                    {
                        dist = Mathf.Abs(r - rPx) - halfThick;
                    }
                    else
                    {
                        // Smooth rounded end-caps at start and end of the arc.
                        float d0 = Mathf.Sqrt((dx - sx0) * (dx - sx0) + (dy - sy0) * (dy - sy0));
                        float d1 = Mathf.Sqrt((dx - sx1) * (dx - sx1) + (dy - sy1) * (dy - sy1));
                        dist = Mathf.Min(d0, d1) - halfThick;
                    }
                    float t = Mathf.Clamp01((aa * 0.5f - dist) / aa);
                    float a = t * t * (3f - 2f * t);
                    if (a > 0.001f)
                        pixels[row + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            existing.SetPixels32(pixels);
            existing.Apply(false, false);
            return existing;
        }

        void Arc(Vector2 c, double a0, double heat, bool hot, float scale, double t,
            ref Texture2D trackTex, ref Texture2D fillTex, ref float cachedHeat)
        {
            double h = WeaponHeatPresentation.Clamp(heat);
            float alpha = (float)WeaponHeatPresentation.Alpha(hot, t);
            if (!trackTex)
                trackTex = BakeArcTexture(null, a0, WeaponHeatPresentation.SweepRad);
            float boxHalf = 40f * scale;
            var rect = new Rect(c.x - boxHalf, c.y - boxHalf, boxHalf * 2f, boxHalf * 2f);
            var prevC = GUI.color;

            // Background track arc
            var trackCol = NativeUiTheme.WithAlpha(NativeUiTheme.AccentSoft, .24f * alpha);
            GUI.color = trackCol;
            GUI.DrawTexture(rect, trackTex);

            // Dynamic filled heat arc (rebaked only when heat changes by >= 0.4%)
            if (h > 0.002)
            {
                float hf = (float)h;
                if (!fillTex || Mathf.Abs(hf - cachedHeat) >= 0.004f)
                {
                    fillTex = BakeArcTexture(fillTex, a0, h * WeaponHeatPresentation.SweepRad);
                    cachedHeat = hf;
                }
                var col = BandColor(WeaponHeatPresentation.Band(h, hot));
                col.a *= alpha;
                GUI.color = col;
                GUI.DrawTexture(rect, fillTex);
            }
            GUI.color = prevC;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || app == null || app.IsOverlayOpen) return;
            var game = app.CurrentGame;
            if (game == null || !game.LocalAlive || !game.WorldPresentationCurrent || !game.Weapons.Known) return;
            var w = game.Weapons;
            float scale = NativeHUD.HudScale;
            if (scale <= 0) return;
            if (themeRevision != NativeUiTheme.Revision)
            {
                themeRevision = NativeUiTheme.Revision;
                big = null;
                warn = null;
            }
            double t = Time.realtimeSinceStartupAsDouble;
            var c = NativeHUD.ReticleScreen(app, game);
            Arc(c, WeaponHeatPresentation.PrimaryStartRad, w.PrimaryHeat, w.PrimaryHot, scale, t,
                ref trackPrimary, ref fillPrimary, ref cachedHeat1);
            Arc(c, WeaponHeatPresentation.SecondaryStartRad, w.SecondaryHeat, w.SecondaryHot, scale, t,
                ref trackSecondary, ref fillSecondary, ref cachedHeat2);
            if (WeaponHeatPresentation.ShowLabel(w.PrimaryHot, w.SecondaryHot))
            {
                if (big == null)
                    big = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold }, NativeFonts.Face.OxaniumExtraBold);
                big.fontSize = Mathf.RoundToInt(30 * scale);
                big.normal.textColor = NativeUiTheme.Danger;
                GUI.Label(new Rect(0, c.y + 66 * scale, Screen.width, 44 * scale), WeaponHeatPresentation.OverheatedLabel, big);
            }
            string wt = WeaponHeatPresentation.Warning(w.PrimaryHot, w.SecondaryHot);
            if (wt.Length > 0)
            {
                if (warn == null)
                    warn = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold }, NativeFonts.Face.OxaniumExtraBold);
                warn.fontSize = Mathf.RoundToInt(18 * scale);
                warn.normal.textColor = NativeUiTheme.Danger;
                GUI.Label(new Rect(0, Screen.height * .62f, Screen.width, 27 * scale), wt, warn);
            }
        }
    }
}
