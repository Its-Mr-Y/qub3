using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.Proposed.MiningAdapter;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Advisory local tool/target display. Only accepted vx/vr and cg mutate World/profile.
    // A beam is not a hit, a cooldown, an ore yield or a request to mine.
    public sealed class MiningView : MonoBehaviour
    {
        readonly ProposedMiningFrameAdapter frames = new ProposedMiningFrameAdapter();
        Mesh mesh;
        Material material;
        GameObject beam;
        MiningFrameResult result;
        long frame;
        // Held-beam impact sparks (browser: spawnP at beam end, ~30/s, vel*6, life .3, size .3-.6, drag 2).
        struct Spark { public V3 P; public Vector3 V; public float Life, MaxLife, Size; public bool Ore; }
        readonly Spark[] sparks = new Spark[48];
        int sparkCount;
        Mesh sparkMesh; Material oreSpark, rockSpark;
        MaterialPropertyBlock sparkProps;
        double lastDraw;
        // Browser 'lvl' event: own skill level-up centre banner + 'locked' blip.
        Game levelGame; string levelText; double levelUntil; GUIStyle levelStyle;
        NativeNoticeAudio levelAudio;
        void OnLevelEvent(JArray e)
        {
            if (levelGame == null || !MiningLevelBanner.TryParse(e, levelGame.You, out var text)) return;
            levelText = text; levelUntil = Time.realtimeSinceStartupAsDouble + MiningLevelBanner.Seconds;
            try
            {
                if (levelAudio == null) levelAudio = GetComponent<NativeNoticeAudio>() ?? gameObject.AddComponent<NativeNoticeAudio>();
                var scope = new NoticeScope(levelGame.Generation, levelGame.WorldEpoch, levelGame.MatchMid, levelGame.Predictor.Spawn);
                levelAudio.PlaySound(NoticeSound.Locked, scope, scope, Time.realtimeSinceStartupAsDouble, false);
            }
            catch (Exception) { levelAudio = null; }
        }
        void WatchLevels(Game game)
        {
            if (ReferenceEquals(levelGame, game)) return;
            if (levelGame != null) levelGame.RemoteEventAccepted -= OnLevelEvent;
            levelGame = game; levelText = null;
            if (game != null) game.RemoteEventAccepted += OnLevelEvent;
        }
        NativeApp overlayApp;

        void OnGUI()
        {
            if (levelText == null || Event.current.type != EventType.Repaint) return;
            if (Time.realtimeSinceStartupAsDouble > levelUntil) { levelText = null; return; }
            if (overlayApp == null) overlayApp = GetComponent<NativeApp>();
            if (overlayApp != null && overlayApp.IsOverlayOpen) return;
            float scale = NativeHUD.HudScale;
            if (levelStyle == null)
                levelStyle = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 30 },
                    NativeFonts.Face.OxaniumExtraBold);
            levelStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(30f * scale));
            var r = new Rect(0, Screen.height * .2f, Screen.width, 50f * scale);
            float offset = 2f * scale;
            levelStyle.normal.textColor = Color.black;
            GUI.Label(new Rect(r.x + offset, r.y + offset, r.width, r.height), levelText, NativeFonts.ForText(levelStyle, levelText));
            levelStyle.normal.textColor = new Color(0x3c / 255f, 0xf0 / 255f, 1f);
            GUI.Label(r, levelText, NativeFonts.ForText(levelStyle, levelText));
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Renderer state only; neither a GPU-pixel witness nor a server mining outcome.
        public bool BeamRendererEnabledForSmoke => beam && beam.activeInHierarchy
            && result != null && result.TryPresentationSnapshot(out _, out var current)
            && current?.Beam?.Visible == true;
        public bool FerriteCandidateForSmoke => result != null
            && result.TryPresentationSnapshot(out var status, out var current)
            && status == MiningFrameStatus.Known && current?.HitKnown == true
            && current.Hit?.Ore == 0;
#endif
        string cachedText, cachedColor;
        int cachedUnityFrame = -1;
        // Both individual legacy getters and HUD's paired read use the same
        // completed-frame snapshot. Layout/Repaint cannot trigger another ray,
        // full-world occupancy walk, or extend a prior frame's lifetime.
        public string Readout => TryReadout(out var text, out _) ? text : null;
        public string ReadoutColor => TryReadout(out _, out var color) ? color : null;
        public bool TryReadout(out string text, out string color)
        {
            text = color = null;
            if (cachedUnityFrame != Time.frameCount || result == null
                || !result.CompletedReadoutCurrent) return false;
            text = cachedText; color = cachedColor;
            return true;
        }

        void Awake()
        {
            Shader shader = Resources.Load<Shader>("CombatAdditive");
            if (!shader) throw new InvalidOperationException("Missing native additive beam shader");
            material = new Material(shader) { name = "QUB3 mining additive beam" };
            var vertices = new Vector3[12];
            var triangles = new int[36];
            for (int i = 0; i < 6; i++)
            {
                float a = 2 * Mathf.PI * i / 6;
                vertices[i * 2] = new Vector3(Mathf.Cos(a) * .22f, -.5f, Mathf.Sin(a) * .22f);
                vertices[i * 2 + 1] = new Vector3(vertices[i * 2].x, .5f, vertices[i * 2].z);
                int j = (i + 1) % 6, t = i * 6;
                triangles[t] = i * 2; triangles[t + 1] = i * 2 + 1; triangles[t + 2] = j * 2;
                triangles[t + 3] = j * 2; triangles[t + 4] = i * 2 + 1; triangles[t + 5] = j * 2 + 1;
            }
            mesh = new Mesh { name = "QUB3 open six-sided mining cylinder", vertices = vertices, triangles = triangles };
            mesh.RecalculateBounds();
            beam = new GameObject("QUB3 local mining beam");
            beam.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = beam.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            var block = new MaterialPropertyBlock();
            block.SetColor("_Tint", Color.white);
            renderer.SetPropertyBlock(block);
            beam.SetActive(false);
        }

        void SparkTick(V3 end, int? color, bool emit, WorldView view)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = Mathf.Min(.1f, Mathf.Max(0, (float)(now - lastDraw)));
            lastDraw = now;
            bool ultra = Shader.GetGlobalFloat("_Qub3UltraFx") > 0.75f;
            if (emit && color.HasValue)
            {
                bool ore = color.Value == 0x5ff7e6;
                float maxLife = ultra ? .34f : .3f;
                if (UnityEngine.Random.value < dt * (ultra ? 45f : 30f) && sparkCount < sparks.Length)
                    sparks[sparkCount++] = new Spark {
                        // Live _client.js mining beam: _d.set(rnd(-1,1), rnd(-1,1), rnd(-1,1)).multiplyScalar(6) (cube, not sphere).
                        P = end,
                        V = new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f)) * (ultra ? 7.5f : 6f),
                        Life = maxLife,
                        MaxLife = maxLife,
                        Size = UnityEngine.Random.Range(ultra ? .35f : .3f, ultra ? .72f : .6f), Ore = ore };
                if (ultra && UnityEngine.Random.value < dt * 24f && sparkCount < sparks.Length)
                    sparks[sparkCount++] = new Spark {
                        P = end,
                        V = new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f)) * 7.5f,
                        Life = maxLife,
                        MaxLife = maxLife,
                        Size = UnityEngine.Random.Range(.35f, .72f), Ore = ore };
            }
            if (sparkCount == 0 || view == null) return;
            if (sparkMesh == null) sparkMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (oreSpark == null)
            {
                var shader = Resources.Load<Shader>("CombatAdditive");
                if (!shader) { sparkCount = 0; return; }
                oreSpark = new Material(shader) { name = "QUB3 mining spark ore", color = new Color(95f / 255, 247f / 255, 230f / 255, 1) };
                rockSpark = new Material(shader) { name = "QUB3 mining spark rock", color = new Color(1, 217f / 255, 160f / 255, 1) };
            }
            if (sparkProps == null)
                sparkProps = new MaterialPropertyBlock();
            sparkProps.SetColor("_Tint", ultra ? new Color(1.35f, 1.35f, 1.35f, 1f) : Color.white);
            for (int i = sparkCount - 1; i >= 0; i--)
            {
                var s = sparks[i];
                s.Life -= dt;
                if (s.Life <= 0) { sparks[i] = sparks[--sparkCount]; continue; }
                s.V *= Mathf.Exp(-2f * dt);
                s.P = s.P + new V3(s.V.x * dt, s.V.y * dt, s.V.z * dt);
                sparks[i] = s;
                // Browser draws a 1-unit box at p.s * min(1, life/max * 1.6) (public/_partB.js updFx); no 0.35 factor, no .2 floor.
                float maxLife = s.MaxLife > 0f ? s.MaxLife : .3f;
                float k = Mathf.Clamp01(s.Life / maxLife);
                Graphics.DrawMesh(sparkMesh, Matrix4x4.TRS(view.Relative(s.P), Quaternion.identity,
                    Vector3.one * s.Size * Mathf.Min(1f, k * 1.6f)), s.Ore ? oreSpark : rockSpark, 0, null, 0, sparkProps);
            }
        }

        void RetireFrame()
        {
            frames.Retire();
            result = null;
            cachedUnityFrame = -1; cachedText = cachedColor = null;
            if (beam) beam.SetActive(false);
        }

        public void Retire()
        {
            RetireFrame();
            sparkCount = 0;
            Array.Clear(sparks, 0, sparks.Length);
            lastDraw = Time.realtimeSinceStartupAsDouble;
            if (sparkProps != null) sparkProps.SetColor("_Tint", Color.white);
        }

        // Host invokes AFTER Pump, tether capture, all admitted fixed steps and WorldView.Draw.
        // Renderer identity and readiness are explicitly host-attested, never inferred from a ray.
        public void Draw(Game game, WorldView view, V3 visual, bool admitted, bool tool,
            bool fire1, bool fire2, bool fishActiveKnown, bool fishActive)
        {
            RetireFrame();
            WatchLevels(game);
            if (!admitted || !view || !view.VisualReady || game == null || game.Sector == "hub")
            {
                sparkCount = 0;
                Array.Clear(sparks, 0, sparks.Length);
                lastDraw = Time.realtimeSinceStartupAsDouble;
                return;
            }
            var attestation = new MiningFrameAdmission {
                AfterPump = true, PresentationAdmitted = admitted, VisualWorldReady = view.VisualReady
            };
            if (!frames.TryCaptureForFrame(game, ++frame, attestation, out var capture, out _)) return;
            double? xp = game.TryMiningXP(out var acceptedXP) ? acceptedXP : (double?)null;
            result = capture.Evaluate(new MiningFrameKnownInput {
                Tool = tool, Released = !(fire1 || fire2), Fire1 = fire1, Fire2 = fire2,
                FishActive = fishActiveKnown ? (bool?)fishActive : null,
                HudAdmitted = admitted, MiningXP = xp, VisualPosition = visual,
                AimKnown = true, AimDirection = null, // current native shot aim is nose (no target/lead claim)
                OpacityRandom = UnityEngine.Random.value // visual opacity only, never source outcomes
            });
            if (!result.TryFrameSnapshot(out var status, out var presentation)
                || status == MiningFrameStatus.Invalidated || status == MiningFrameStatus.Unknown) return;
            if (status == MiningFrameStatus.Known)
            {
                // Read/format once at the completed Update frame boundary, never
                // in OnGUI. Scope/admission is checked again on every cheap read.
                cachedText = presentation?.Readout;
                cachedColor = presentation?.ReadoutColor;
                cachedUnityFrame = Time.frameCount;
            }
            var b = presentation?.Beam;
            if (b == null || !b.Visible) { SparkTick(default, null, false, view); return; }
            SparkTick(b.End, presentation.HeldHitParticleColor, true, view);
            beam.transform.position = view.Relative(b.Midpoint);
            beam.transform.rotation = WorldView.Rotation(b.RotationFromUp);
            beam.transform.localScale = new Vector3(1, (float)b.Length, 1);
            // Additive shader uses Blend One One, so opacity scales RGB rather than only alpha.
            material.color = new Color((float)b.Opacity * 95f / 255,
                (float)b.Opacity * 247f / 255, (float)b.Opacity * 230f / 255, 1);
            beam.SetActive(true);
        }

        void OnDestroy()
        {
            WatchLevels(null);
            Retire();
            if (beam) Destroy(beam);
            if (mesh) Destroy(mesh);
            if (material) Destroy(material);
            if (oreSpark) Destroy(oreSpark);
            if (rockSpark) Destroy(rockSpark);
        }
    }
}
