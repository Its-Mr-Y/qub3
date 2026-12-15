using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser hudDOM lock/missile warning (#lockw, #lockframe, beeps), own hit marker + hit/weak
    // sounds and the hurt thump. Read-only overlay; attaches to NativeApp like NativeDamageNumbers.
    [DefaultExecutionOrder(910)]
    public sealed class NativeThreatHud : MonoBehaviour
    {
        NativeApp app;
        GUIStyle warnStyle, glowStyle;
        Texture2D frameV, frameH; // 1x56 / 56x1 edge gradients, built once
        int themeRevision = -1;
        NativeNoticeAudio noticeAudio;
        int lastTutStep = -1;
        int lastOwnLock = -1;
        string[] lastSkillState = new string[3];
        double nextBeep;
        long lastHitSerial, lastEpoch = -1;
        int lastGeneration = -1, lastMid = -1, lastSpawn = -1, lastDamageSerial;
        Game lastGame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null && host.GetComponent<NativeThreatHud>() == null)
                host.gameObject.AddComponent<NativeThreatHud>();
        }

        void Awake() { app = GetComponent<NativeApp>(); }

        void EnsureAudio()
        {
            if (noticeAudio != null) return;
            // Dedicated child avoids NativeApp's fishingNoticeAudio.Retire() in non-fishing sectors.
            var child = new GameObject("QUB3 threat notice audio");
            child.transform.SetParent(transform, false);
            noticeAudio = child.AddComponent<NativeNoticeAudio>();
        }

        // Browser: P.lk newly set -> 'locked'; ability card cd->rdy -> 'ready'; tutorial step -> 'step'.
        void NoticeEdges(Game game, double now)
        {
            int own = game.Threat.OwnLock;
            if (lastOwnLock >= 0 && own > 0 && own != lastOwnLock) Play(NoticeSound.Locked, game, now);
            lastOwnLock = own;
            int ts = game.Sector == "tut" && game.Tutorial.Active ? game.Tutorial.Step : -1;
            if (ts > 0 && ts > lastTutStep && lastTutStep >= 0) Play(NoticeSound.Step, game, now); // browser nextTut sfx('step')
            lastTutStep = ts;
            for (int i = 0; i < 3; i++)
            {
                string st = game.Skills.Get(i)?.State;
                if (lastSkillState[i] == "COOLDOWN" && st == "READY") Play(NoticeSound.Ready, game, now);
                lastSkillState[i] = st;
            }
        }

        bool Muted => (app != null && app.EngineBusMuted) || NativeAudioBus.BackgroundMuted;

        void Play(NoticeSound sound, Game game, double now)
        {
            if (noticeAudio == null || Muted) return;
            var scope = new NoticeScope(game.Generation, game.WorldEpoch, game.MatchMid, game.Predictor.Spawn);
            noticeAudio.PlaySound(sound, scope, scope, now, Muted);
        }

        void ResetScopeState(Game game)
        {
            lastGame = game;
            lastGeneration = game != null ? game.Generation : -1;
            lastEpoch = game != null ? game.WorldEpoch : -1;
            lastMid = game != null ? game.MatchMid : -1;
            lastSpawn = game != null ? game.Predictor.Spawn : -1;
            lastHitSerial = game != null ? game.Threat.HitSerial : 0;
            lastDamageSerial = game != null ? game.Death.DamageSerial : 0;
            nextBeep = 0;
            lastOwnLock = -1;
            lastTutStep = -1;
            lastSkillState = new string[3];
            noticeAudio?.Retire();
        }

        void Update()
        {
            var game = app != null ? app.CurrentGame : null;
            if (game == null) { ResetScopeState(null); return; }
            double now = Time.realtimeSinceStartupAsDouble;
            if (!ReferenceEquals(game, lastGame) || game.Generation != lastGeneration
                || game.WorldEpoch != lastEpoch || game.MatchMid != lastMid
                || game.Predictor.Spawn != lastSpawn)
                ResetScopeState(game);
            noticeAudio?.SetBus(Muted);
            bool live = game.WorldPresentationCurrent && game.LocalAlive;
            bool flare = game.Ships.TryGetValue(game.You, out var own) && own.SnapshotFlags.HasValue
                && (own.SnapshotFlags.Value & 8) != 0;
            game.Threat.Frame(game.Combat, game.Predictor.State.Position, live, flare, game.You);
            if (!live) { lastDamageSerial = game.Death.DamageSerial; lastHitSerial = game.Threat.HitSerial; return; }
            EnsureAudio();
            noticeAudio.SetBus(Muted);
            NoticeEdges(game, now);
            var t = game.Threat;
            if (t.HitSerial != lastHitSerial)
            {
                lastHitSerial = t.HitSerial;
                Play(t.HitWeak ? NoticeSound.Weak : NoticeSound.Hit, game, now);
            }
            if (game.Death.DamageSerial != lastDamageSerial)
            {
                lastDamageSerial = game.Death.DamageSerial;
                Play(NoticeSound.Hurt, game, now);
            }
            bool tutorial = game.Sector == "tut";
            if (t.Warning(true, tutorial).Length > 0 && now >= nextBeep)
            {
                nextBeep = now + t.BeepInterval;
                Play(t.Missile ? NoticeSound.Missile : NoticeSound.LockWarning, game, now);
            }
        }

        void OnDisable() => noticeAudio?.Retire();

        void OnDestroy()
        {
            if (noticeAudio != null)
            {
                Destroy(noticeAudio.gameObject);
                noticeAudio = null;
            }
            if (frameV != null) { Destroy(frameV); frameV = null; }
            if (frameH != null) { Destroy(frameH); frameH = null; }
        }

        // Live #lockframe: inset 38px blur, 12px spread. Alpha by distance d (unscaled px) from the edge.
        static float EdgeAlpha(float d)
        {
            if (d >= 56) return 0;
            if (d < 12) return Mathf.Lerp(.73f, .50f, d / 12f);
            if (d < 31) return Mathf.Lerp(.50f, .16f, (d - 12) / 19f);
            return Mathf.Lerp(.16f, 0f, (d - 31) / 25f);
        }

        static Texture2D BuildEdge(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Vertical band: row 0 is the visual top (distance 0 at the top edge).
                    float d = (w == 1 ? (h - 1 - y) : x) + .5f;
                    tex.SetPixel(x, y, new Color(1, 1, 1, EdgeAlpha(d)));
                }
            tex.Apply();
            return tex;
        }

        static GUIStyle MakeWarnStyle(Color c)
        {
            var s = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 20, alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold,
            }, NativeFonts.Face.OxaniumExtraBold);
            s.normal.textColor = c;
            return s;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || app == null || app.IsOverlayOpen) return;
            var game = app.CurrentGame;
            if (game == null || !game.LocalAlive || !game.WorldPresentationCurrent) return;
            double now = Time.realtimeSinceStartupAsDouble;
            var t = game.Threat;
            bool tutorial = game.Sector == "tut";
            float scale = NativeHUD.HudScale;
            if (scale <= 0) return;
            if (themeRevision != NativeUiTheme.Revision)
            {
                themeRevision = NativeUiTheme.Revision;
                warnStyle = null;
                glowStyle = null;
            }
            string text = t.Warning(true, tutorial);
            if (t.ShowFrame(true, tutorial))
            {
                // #lockframe: inset Danger glow, 56 px band, breathing over .65 s (opacity 1 -> .35).
                if (frameV == null) { frameV = BuildEdge(1, 56); frameH = BuildEdge(56, 1); }
                float breathe = .675f + .325f * Mathf.Cos((float)now * 6.2831853f / .65f);
                float W = Screen.width, H = Screen.height, e = 56 * scale;
                var prev = GUI.color;
                GUI.color = NativeUiTheme.WithAlpha(NativeUiTheme.Danger, breathe);
                GUI.DrawTexture(new Rect(0, 0, W, e), frameV);
                GUI.DrawTextureWithTexCoords(new Rect(0, H - e, W, e), frameV, new Rect(0, 1, 1, -1));
                GUI.DrawTexture(new Rect(0, e, e, H - 2 * e), frameH);
                GUI.DrawTextureWithTexCoords(new Rect(W - e, e, e, H - 2 * e), frameH, new Rect(1, 0, -1, 1));
                GUI.color = prev;
            }
            if (text.Length > 0)
            {
                // #lockw: Danger text with a 4-copy glow at alpha .25, offset 2 px. Styles are cached.
                if (warnStyle == null)
                {
                    warnStyle = MakeWarnStyle(NativeUiTheme.Danger);
                    glowStyle = MakeWarnStyle(NativeUiTheme.WithAlpha(NativeUiTheme.Danger, .25f));
                }
                int size = Mathf.RoundToInt(20 * scale);
                warnStyle.fontSize = size; glowStyle.fontSize = size;
                // steps(2) blink: visible on the first half of each period.
                double period = t.BeepInterval;
                if ((now % period) < period * .5)
                {
                    float y = (SectorNotices.HudTag(game.Sector) != null ? 124 : 75) * scale;
                    var r = new Rect(0, y, Screen.width, 40 * scale);
                    float o = 2 * scale;
                    GUIStyle glowActual = NativeFonts.ForText(glowStyle, text);
                    GUIStyle warnActual = NativeFonts.ForText(warnStyle, text);
                    GUI.Label(new Rect(r.x - o, r.y, r.width, r.height), text, glowActual);
                    GUI.Label(new Rect(r.x + o, r.y, r.width, r.height), text, glowActual);
                    GUI.Label(new Rect(r.x, r.y - o, r.width, r.height), text, glowActual);
                    GUI.Label(new Rect(r.x, r.y + o, r.width, r.height), text, glowActual);
                    GUI.Label(r, text, warnActual);
                }
            }
            if (now < t.HitUntil)
            {
                // Four diagonal ticks 7..13 px from the reticle (browser G.hitT), InkDim / Ink.
                float k = (float)((t.HitUntil - now) / ThreatHud.HitSeconds);
                var col = NativeUiTheme.WithAlpha(t.HitWeak ? NativeUiTheme.InkDim : NativeUiTheme.Ink, k);
                var prev = GUI.color; var m = GUI.matrix;
                GUI.color = col;
                var c = NativeHUD.ReticleScreen(app, game);
                for (int i = 0; i < 4; i++)
                {
                    GUI.matrix = m;
                    GUIUtility.RotateAroundPivot(45 + 90 * i, c);
                    GUI.DrawTexture(new Rect(c.x + 9.9f * scale, c.y - scale, 8.5f * scale, 2 * scale), Texture2D.whiteTexture);
                }
                GUI.matrix = m; GUI.color = prev;
            }
        }
    }
}
