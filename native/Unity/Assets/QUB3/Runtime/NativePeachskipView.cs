using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Haven Peachskip field visuals (peachTrailStart/peachFieldTick/peachFieldMarkers in _fishart.js):
    // the tagged Peachskip swimming along its server path, a beacon at the sheltered pocket
    // and beacons at shared pocket marks. Presentation only; NativeApp calls Draw once per frame.
    public sealed class NativePeachskipView : MonoBehaviour
    {
        const string SpeciesId = "haven_peachskip";
        NativeApp app;
        GameObject root, creature, pocketBeacon;
        readonly List<GameObject> markBeacons = new List<GameObject>();
        Material pocketMaterial, markMaterial, puffWarmMaterial, puffPaleMaterial;
        Mesh puffMesh;
        V3[] path; double pathLength; int serial = -1; float startTime;
        struct OverhangPuff { public V3 P, V; public float Life, Size; public bool Pale; }
        readonly OverhangPuff[] overhangPuffs = new OverhangPuff[72];
        int overhangPuffCount;
        double lastPuffTime;
        readonly Dictionary<long, double> nextSitePuff = new Dictionary<long, double>();
        readonly System.Random visualRandom = new System.Random();

        void Awake() { app = GetComponent<NativeApp>(); }

        static Material Make(int hex)
        {
            var shader = Shader.Find("QUB3/FishingBasic");
            if (!shader || !shader.isSupported) return null;
            return new Material(shader) { color = new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f) };
        }
        GameObject Beacon(Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var c = go.GetComponent<Collider>(); if (c) Destroy(c);
            go.transform.SetParent(root.transform, false);
            go.transform.localScale = Vector3.one * 2.4f;
            var r = go.GetComponent<Renderer>();
            if (m) r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return go;
        }
        void EnsureRoot()
        {
            if (root) return;
            root = new GameObject("Peachskip field");
            root.transform.SetParent(transform, false);
            pocketMaterial = Make(0xffc18b); markMaterial = Make(0x95e8c2);
            puffWarmMaterial = Make(0xffb082); puffPaleMaterial = Make(0xffe4bc);
            if (puffMesh == null) puffMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }
        public bool TryCreaturePosition(out Vector3 position)
        {
            position = creature ? creature.transform.position : default;
            return creature;
        }
        static bool RockCellMined(Game game, int rock, int support)
        {
            if (game?.World?.Bodies == null) return false;
            foreach (var body in game.World.Bodies)
            {
                var field = body?.Field;
                if (field == null || field.FieldId != rock) continue;
                try { return field.IsRemoved(support); } catch (System.Exception) { return false; }
            }
            return false;
        }
        public void Clear()
        {
            if (creature) { Destroy(creature); creature = null; }
            if (pocketBeacon) pocketBeacon.SetActive(false);
            foreach (var b in markBeacons) if (b) b.SetActive(false);
            path = null; serial = -1;
            overhangPuffCount = 0; lastPuffTime = 0; nextSitePuff.Clear();
        }
        void OnDisable() => Clear();
        void OnDestroy()
        {
            Clear();
            if (root) { Destroy(root); root = null; }
            pocketBeacon = null;
            markBeacons.Clear();
            if (pocketMaterial) { Destroy(pocketMaterial); pocketMaterial = null; }
            if (markMaterial) { Destroy(markMaterial); markMaterial = null; }
            if (puffWarmMaterial) { Destroy(puffWarmMaterial); puffWarmMaterial = null; }
            if (puffPaleMaterial) { Destroy(puffPaleMaterial); puffPaleMaterial = null; }
        }

        // Browser centerMsg(title, detail, 3) for Peachskip state changes (peachTrailStart/peachPocket/peachMark).
        string noticeTitle, noticeDetail; float noticeUntil = -1f;
        GUIStyle noticeTitleStyle, noticeDetailStyle;
        int themeRevision = -1;
        bool announceBaselined; int announcedTrailSerial = -1; int? announcedPocketTag;
        readonly HashSet<int> announcedMarks = new HashSet<int>();

        void Notify(string title, string detail)
        {
            noticeTitle = title; noticeDetail = detail; noticeUntil = Time.realtimeSinceStartup + 3f;
        }
        void ResetAnnouncements()
        {
            announceBaselined = false; announcedTrailSerial = -1; announcedPocketTag = null;
            announcedMarks.Clear(); noticeUntil = -1f;
        }
        void OnGUI()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            if (Time.realtimeSinceStartup >= noticeUntil || (app != null && app.IsOverlayOpen)) return;
            float scale = NativeHUD.HudScale;
            if (scale <= 0) return;
            if (noticeTitleStyle == null || themeRevision != NativeUiTheme.Revision)
            {
                themeRevision = NativeUiTheme.Revision;
                noticeTitleStyle = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 40, fontStyle = FontStyle.Bold },
                    NativeFonts.Face.OxaniumExtraBold);
                noticeTitleStyle.normal.textColor = NativeUiTheme.InkBright;
                noticeDetailStyle = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 16 },
                    NativeFonts.Face.ChakraSemiBold);
                noticeDetailStyle.normal.textColor = NativeUiTheme.InkDim;
            }
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f)) * old;
            try
            {
                float w = Screen.width / scale, h = Screen.height / scale;
                var rect = new Rect(0, h * 0.3f, w, 48);
                if (!string.IsNullOrEmpty(noticeTitle))
                {
                    var ts = NativeFonts.ForText(noticeTitleStyle, noticeTitle);
                    if (ts != noticeTitleStyle)
                    {
                        ts.fontSize = noticeTitleStyle.fontSize;
                        ts.normal.textColor = noticeTitleStyle.normal.textColor;
                        ts.alignment = noticeTitleStyle.alignment;
                    }
                    GUI.Label(rect, noticeTitle, ts);
                }
                if (!string.IsNullOrEmpty(noticeDetail))
                {
                    var ds = NativeFonts.ForText(noticeDetailStyle, noticeDetail);
                    if (ds != noticeDetailStyle)
                    {
                        ds.fontSize = noticeDetailStyle.fontSize;
                        ds.normal.textColor = noticeDetailStyle.normal.textColor;
                        ds.alignment = noticeDetailStyle.alignment;
                    }
                    GUI.Label(new Rect(rect.x, rect.y + 48, rect.width, 28), noticeDetail, ds);
                }
            }
            finally { GUI.matrix = old; }
        }

        public void Draw(Game game, WorldView view)
        {
            var f = game?.Fishing;
            if (f == null || view == null || !game.FishingScopeCurrent() || !game.LocalAlive || game.Sector != "haven")
            { if (root) Clear(); ResetAnnouncements(); return; }
            EnsureRoot();
            root.transform.position = Vector3.zero;

            // Announcements: the first frame on entry only records what is already present (no messages).
            if (!announceBaselined)
            {
                announceBaselined = true; announcedTrailSerial = f.TrailSerial; announcedPocketTag = f.PocketTag;
                foreach (var key in f.Marks.Keys) announcedMarks.Add(key);
            }
            else
            {
                if (f.TrailSerial != announcedTrailSerial && f.Trail != null)
                    Notify("Peachskip tagged", "Follow its tag to a sheltered pocket.");
                announcedTrailSerial = f.TrailSerial;
                if (f.Pocket.HasValue && f.PocketTag != announcedPocketTag)
                    Notify("Sheltered ore pocket found", "Share its marker with pilots in Haven.");
                announcedPocketTag = f.PocketTag;
                foreach (var kv in f.Marks)
                    if (announcedMarks.Add(kv.Key))
                        Notify("Pocket marked", ((string)kv.Value["by"] ?? "") + " shared a sheltered pocket in Haven.");
            }

            // Tagged Peachskip trail.
            if (f.Trail == null || f.Trail.Count == 0 || f.TrailTag == null) { if (creature) { Destroy(creature); creature = null; path = null; serial = -1; } }
            else
            {
                if (serial != f.TrailSerial || !creature)
                {
                    if (creature) Destroy(creature);
                    path = new V3[f.Trail.Count];
                    for (int i = 0; i < path.Length; i++)
                    { var a = (JArray)f.Trail[i]; path[i] = new V3((double)a[0], (double)a[1], (double)a[2]); }
                    pathLength = PeachTrailPath.Length(path);
                    serial = f.TrailSerial; startTime = Time.time;
                    creature = CreatureArt.Spawn(SpeciesId, root.transform);
                    HookedCreatureCatalog.TryGet(SpeciesId, out var sp);
                    if (creature) creature.transform.localScale = Vector3.one * (float)(sp?.Scale ?? 0.27);
                }
                if (creature)
                {
                    double d = System.Math.Min(pathLength, (Time.time - startTime) * f.TrailSpeed);
                    var pos = PeachTrailPath.PointAt(path, d);
                    var next = PeachTrailPath.PointAt(path, System.Math.Min(pathLength, d + 1));
                    creature.transform.position = view.Relative(pos);
                    var dir = WorldView.Position(next - pos);
                    // Model geometry is z-reflected, so its source +z faces local -z (see HookedCreatureUnityPose).
                    if (dir.sqrMagnitude > 0.01f) creature.transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
                }
            }

            // Sheltered pocket + shared marks (pulsing beacons; browser draws labelled markers).
            float pulse = 1f + 0.2f * Mathf.Sin(Time.time * 4f);
            if (f.Pocket.HasValue)
            {
                if (!pocketBeacon) pocketBeacon = Beacon(pocketMaterial);
                pocketBeacon.SetActive(true);
                pocketBeacon.transform.position = view.Relative(f.Pocket.Value);
                pocketBeacon.transform.localScale = Vector3.one * 2.4f * pulse;
            }
            else if (pocketBeacon) pocketBeacon.SetActive(false);

            int n = 0;
            foreach (var mark in f.Marks.Values)
            {
                if (!(mark["p"] is JArray a) || a.Count != 3) continue;
                if (mark["rock"]?.Type == JTokenType.Integer && mark["support"]?.Type == JTokenType.Integer
                    && RockCellMined(game, (int)mark["rock"], (int)mark["support"])) continue;
                if (n >= markBeacons.Count) markBeacons.Add(Beacon(markMaterial));
                var b = markBeacons[n++];
                b.SetActive(true);
                b.transform.position = view.Relative(new V3((double)a[0], (double)a[1], (double)a[2]));
                b.transform.localScale = Vector3.one * 2f * pulse;
            }
            for (; n < markBeacons.Count; n++) markBeacons[n].SetActive(false);

            TickOverhangPuffs(game, f, view);
        }

        static bool SiteMined(Game game, int rock, int support)
        {
            foreach (var body in game.World.Bodies)
            {
                var field = body.Field;
                if (field == null || field.FieldId != rock) continue;
                try { return field.IsRemoved(support); } catch (System.Exception) { return false; }
            }
            return false;
        }

        // Browser _fishart.js peachFieldTick: emit 9 dust grains every 1.35s within 220m of unmined overhang sites.
        void TickOverhangPuffs(Game game, NativeFishingState f, WorldView view)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float dt = lastPuffTime > 0 ? Mathf.Min(.1f, Mathf.Max(0f, (float)(now - lastPuffTime))) : 0f;
            lastPuffTime = now;
            V3 ownPos = game.Predictor.State.Position;
            foreach (var site in f.PeachSites)
            {
                if (SiteMined(game, site.Rock, site.Support)) continue;
                V3 d = ownPos - site.Puff;
                if (d.Dot(d) > 220.0 * 220.0) continue;
                long key = ((long)site.Rock << 32) ^ (uint)site.Support;
                if (nextSitePuff.TryGetValue(key, out double readyAt) && now < readyAt) continue;
                nextSitePuff[key] = now + 1.35;
                V3 hop = site.Aim - site.Puff;
                for (int grain = 0; grain < 9 && overhangPuffCount < overhangPuffs.Length; grain++)
                {
                    double mult = 0.65 + grain * 0.065;
                    V3 vel = hop * mult + new V3(
                        visualRandom.NextDouble() * 3.0 - 1.5,
                        visualRandom.NextDouble() * 3.0 - 1.5,
                        visualRandom.NextDouble() * 3.0 - 1.5);
                    overhangPuffs[overhangPuffCount++] = new OverhangPuff
                    {
                        P = site.Puff,
                        V = vel,
                        Life = 0.85f,
                        Size = (float)(0.65 + visualRandom.NextDouble() * 0.6),
                        Pale = (grain % 3) == 0,
                    };
                }
            }
            if (overhangPuffCount == 0 || puffMesh == null || puffWarmMaterial == null || puffPaleMaterial == null) return;
            for (int i = overhangPuffCount - 1; i >= 0; i--)
            {
                var p = overhangPuffs[i];
                p.Life -= dt;
                if (p.Life <= 0f) { overhangPuffs[i] = overhangPuffs[--overhangPuffCount]; continue; }
                p.P = p.P + p.V * dt;
                overhangPuffs[i] = p;
                float scale = p.Size * Mathf.Min(1f, (p.Life / 0.85f) * 1.6f);
                Graphics.DrawMesh(puffMesh, Matrix4x4.TRS(view.Relative(p.P), Quaternion.identity, Vector3.one * scale),
                    p.Pale ? puffPaleMaterial : puffWarmMaterial, 0);
            }
        }
    }
}
