using System;
using System.Collections.Generic;
using System.Globalization;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Original-browser floating credited damage only: a read-only native overlay.
    // Boot attaches independently; no NativeApp, WorldView or NativeHUD ownership changes.
    [DefaultExecutionOrder(900)]
    public sealed class NativeDamageNumbers : MonoBehaviour
    {
        NativeApp app;
        Game previous;
        World previousWorld;
        int previousGeneration, previousMid, previousOwnSpawn;
        readonly Dictionary<long, Vector2> jitter = new Dictionary<long, Vector2>();
        readonly HashSet<long> live = new HashSet<long>();
        // Visual-only random offsets from original rnd(-3,3); never touch Node,
        // predictor, UnityEngine.Random global state or gameplay RNG.
        readonly System.Random visualRandom = new System.Random();
        GUIStyle numberStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null && host.GetComponent<NativeDamageNumbers>() == null)
                host.gameObject.AddComponent<NativeDamageNumbers>();
        }
        void Awake() { app = GetComponent<NativeApp>(); }
        static Color ColorOf(int rgb, float alpha) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f,
                (rgb & 255) / 255f, alpha);
        Vector2 Offset(long serial)
        {
            if (!jitter.TryGetValue(serial, out var value))
            {
                double bound = DamageNumberPresentation.JitterMeters;
                value = new Vector2((float)(visualRandom.NextDouble() * bound * 2 - bound),
                    (float)(visualRandom.NextDouble() * bound * 2 - bound));
                jitter.Add(serial, value);
            }
            return value;
        }
        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || app == null) return;
            var game = app.CurrentGame;
            if (game == null) { jitter.Clear(); previous = null; return; }
            double now = Time.realtimeSinceStartupAsDouble;
            game.DamageNumbers.Prune(game, now);
            if (!ReferenceEquals(previous, game) || !ReferenceEquals(previousWorld, game.World)
                || previousGeneration != game.Generation || previousMid != game.MatchMid
                || previousOwnSpawn != game.Predictor.Spawn)
            {
                jitter.Clear(); previous = game; previousWorld = game.World;
                previousGeneration = game.Generation; previousMid = game.MatchMid;
                previousOwnSpawn = game.Predictor.Spawn;
            }
            if (game.DamageNumbers.Count == 0 || app.IsOverlayOpen || app.View == null
                || !app.View.FlightCamera || !app.View.TryHudFrame(game, out _)) return;
            float scale = NativeHUD.HudScale;
            if (scale <= 0 || !game.LocalAlive || !game.Playing) return;
            if (numberStyle == null)
            {
                numberStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    alignment = TextAnchor.MiddleCenter,
                    clipping = TextClipping.Clip,
                }, NativeFonts.Face.OxaniumExtraBold);
            }
            live.Clear();
            var camera = app.View.FlightCamera;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * old;
            for (int i = 0; i < game.DamageNumbers.Count; i++)
            {
                var n = game.DamageNumbers.Get(i);
                live.Add(n.Serial);
                Vector2 dxz = n.RandomOffset ? Offset(n.Serial) : Vector2.zero;
                if (!n.RandomOffset) jitter.Remove(n.Serial);
                V3 p = n.Position + (n.RandomOffset
                    ? new V3(dxz.x, n.Radius + 2, dxz.y) : new V3());
                Vector3 screen = camera.WorldToScreenPoint(app.View.Relative(p));
                // Original _c.z > -1 is behind; Unity's forward camera is +Z.
                if (screen.z <= 1) continue;
                double age = now - n.Born;
                float alpha = (float)DamageNumberPresentation.Alpha(age);
                if (alpha <= 0) continue;
                numberStyle.normal.textColor = ColorOf(n.Color, alpha);
                float x = screen.x / scale;
                float y = (Screen.height - screen.y) / scale
                    - (float)(age * DamageNumberPresentation.FloatPixelsPerSecond);
                GUI.Label(new Rect(x - 60, y - 15, 120, 20),
                    n.Amount.ToString(CultureInfo.InvariantCulture), numberStyle);
            }
            GUI.matrix = old;
            if (jitter.Count > DamageNumberPresentation.MaxNumbers)
            {
                var expired = new List<long>();
                foreach (var serial in jitter.Keys) if (!live.Contains(serial)) expired.Add(serial);
                foreach (long serial in expired) jitter.Remove(serial);
            }
        }
        void OnDestroy() { jitter.Clear(); previous = null; }
    }
}
