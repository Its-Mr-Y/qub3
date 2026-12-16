using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Squad / Nearby Allies wingman card stack and Healer Target Frame.
    // Self-contained flight HUD overlay: zero per-frame allocations in steady state,
    // respects NativeUiTheme.UiScale, uses NativeMenuSkin styles, and never blocks flight controls.
    [DefaultExecutionOrder(908)]
    public sealed class NativePartyHud : MonoBehaviour
    {
        const int MaxVisibleCards = 5;
        const int MaxScanBuffer = 32;
        const float StackX = 18f;
        const float StackY = 210f;
        const float CardWidth = 256f;
        const float HeaderHeight = 18f;
        const float CardHeight = 46f;
        const float CardGap = 6f;

        // Dedicated theme-independent party member color (bright emerald-mint #47f59e).
        // Shared with NativeHUD.cs for 3D party nameplates so UI theme switches never alter party colors.
        public static readonly Color PartyColor = new Color(0.28f, 0.96f, 0.62f, 1f);

        static readonly Color HullEmerald = PartyColor;
        static readonly Color HullAmber = NativeUiTheme.FromHex(0xffb85c);
        static readonly Color HullRed = NativeUiTheme.FromHex(0xff4567);
        static readonly Color MedbeamReadyInk = new Color(0.56f, 1f, 0.80f, 1f);

        const string BadgeParty = "[PARTY]";
        const string BadgeAlly = "[ALLY]";
        const string HeaderSquad = "SQUAD";
        const string HeaderAllies = "NEARBY ALLIES";
        const string HeaderHint = "[Y] FOCUS";
        const string TagHealTarget = "HEAL TARGET";
        const string TagMedbeamReady = "MEDBEAM READY";

        struct AllyEntry
        {
            public int ShipId;
            public bool IsParty;
            public string RawName;
            public string Hull;
            public double Distance;
            public int DistanceMeters;
            public float HullFill;
            public float ShieldFill;
            public V3 WorldPos;
        }

        struct SlotTextCache
        {
            public string LastRawName;
            public string DisplayName;
            public int LastMeters;
            public string DistanceText;
        }

        public NativeApp App;
        public int FriendlyTargetShipId { get; private set; } = -1;

        readonly AllyEntry[] entries = new AllyEntry[MaxScanBuffer];
        readonly SlotTextCache[] textCaches = new SlotTextCache[MaxVisibleCards];
        int entryCount;
        bool hasAnyPartyMember;
        bool medbeamEquipped;
        bool textInputFocused;
        int lastRefreshFrame = -1;
        int themeRevision = -1;

        GUIStyle headerTitleStyle, headerHintStyle, nameStyle, namePartyStyle, nameFocusedStyle,
            badgePartyStyle, badgeAllyStyle, distStyle, tagStyle, tagShadowStyle, medbeamStyle;
        Texture2D diamondTexture;

        void Awake()
        {
            if (App == null) App = GetComponent<NativeApp>();
            for (int i = 0; i < textCaches.Length; i++) textCaches[i].LastMeters = -1;
        }

        void OnDestroy()
        {
            if (diamondTexture != null)
            {
                Destroy(diamondTexture);
                diamondTexture = null;
            }
        }

        public void CycleFriendlyTarget()
        {
            var host = App;
            if (host != null)
            {
                Game game = host.CurrentGame;
                if (game != null && game.Playing && game.LocalAlive)
                    RefreshAllies(game, host.View);
            }

            int visible = Math.Min(entryCount, MaxVisibleCards);
            if (visible <= 0)
            {
                FriendlyTargetShipId = -1;
                return;
            }

            int currentIndex = -1;
            for (int i = 0; i < visible; i++)
            {
                if (entries[i].ShipId == FriendlyTargetShipId)
                {
                    currentIndex = i;
                    break;
                }
            }

            int nextIndex = currentIndex < 0 ? 0 : (currentIndex + 1) % visible;
            FriendlyTargetShipId = entries[nextIndex].ShipId;
        }

        void Update()
        {
            var host = App;
            if (host == null || host.IsOverlayOpen || !host.FlightControlsReady || host.SmokeMode) return;
            if (textInputFocused) return;

            Game game = host.CurrentGame;
            if (game == null || !game.Playing || !game.LocalAlive) return;

            var kb = Keyboard.current;
            if (kb != null && kb.yKey.wasPressedThisFrame)
                CycleFriendlyTarget();
        }

        void OnGUI()
        {
            var ev = Event.current;
            if (ev == null) return;

            textInputFocused = GUIUtility.keyboardControl != 0;

            bool isRepaint = ev.type == EventType.Repaint;
            bool isMouseDown = ev.type == EventType.MouseDown && ev.button == 0;
            if (!isRepaint && !isMouseDown) return;

            var host = App;
            if (host == null || host.IsOverlayOpen) return;

            Game game = host.CurrentGame;
            if (game == null || !game.Playing || !game.LocalAlive) return;

            var view = host.View;
            if (view == null || !view.FlightCamera) return;

            RefreshAllies(game, view);
            int visible = Math.Min(entryCount, MaxVisibleCards);
            if (visible <= 0) return;

            float scale = NativeHUD.HudScale;
            if (scale <= 0f) return;

            if (isRepaint)
            {
                EnsureStyles();
                EnsureDiamondTexture();
            }

            int oldDepth = GUI.depth;
            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;

            GUI.depth = -60;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f)) * oldMatrix;
            try
            {
                float logicalW = Screen.width / scale;
                float logicalH = Screen.height / scale;

                DrawCardStack(ev, isRepaint, isMouseDown, visible);

                if (isRepaint && FriendlyTargetShipId >= 0)
                    DrawHealTargetMarker(view, logicalW, logicalH, scale, visible);
            }
            finally
            {
                GUI.color = oldColor;
                GUI.matrix = oldMatrix;
                GUI.depth = oldDepth;
            }
        }

        void RefreshAllies(Game game, WorldView view)
        {
            int frame = Time.frameCount;
            if (lastRefreshFrame == frame) return;
            lastRefreshFrame = frame;

            entryCount = 0;
            hasAnyPartyMember = false;
            medbeamEquipped = false;

            if (game == null || view == null || !view.TryHudFrame(game, out double hudNow))
                return;

            if (!game.Ships.TryGetValue(game.You, out var local) || local == null)
                return;

            medbeamEquipped = HasWeaponEquipped(local.Loadout, "medbeam");

            var members = game.Social != null ? game.Social.Members : null;
            bool inParty = members != null && members.Count > 1;
            string localName = local.Name;
            V3 localPos = game.Predictor.State.Position;

            foreach (var pair in game.Ships)
            {
                if (pair.Key == game.You) continue;
                if (!ProjectedHudCues.TryActor(game, pair.Key, hudNow, out var ship, out var pose, out bool enemy))
                    continue;
                if (enemy) continue;
                if (ship.Human != true || !string.IsNullOrEmpty(ship.Npc)) continue;

                bool isParty = inParty && IsPartyMember(members, ship.Name, localName);
                if (isParty) hasAnyPartyMember = true;

                double dx = pose.P.X - localPos.X;
                double dy = pose.P.Y - localPos.Y;
                double dz = pose.P.Z - localPos.Z;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (double.IsNaN(dist) || double.IsInfinity(dist)) dist = 0;

                float hullFill, shieldFill;
                if (TargetHudGeometry.TryBars(ship.HudShield, ship.HudHp, ship.ShieldMax, ship.HpMax,
                        ship.HudLimitsKnown, out double sFill, out double hFill))
                {
                    shieldFill = (float)sFill;
                    hullFill = (float)hFill;
                }
                else
                {
                    hullFill = ship.Hp >= 0 && ship.HpMax > 0
                        ? Mathf.Clamp01((float)(ship.Hp / ship.HpMax))
                        : 1f;
                    shieldFill = ship.HudShield.HasValue && ship.ShieldMax > 0
                        ? Mathf.Clamp01((float)(ship.HudShield.Value / ship.ShieldMax))
                        : 0f;
                }

                var candidate = new AllyEntry
                {
                    ShipId = ship.Id,
                    IsParty = isParty,
                    RawName = ship.Name ?? "Pilot",
                    Hull = ship.Hull,
                    Distance = dist,
                    DistanceMeters = TargetHudGeometry.DistanceLabel(dist),
                    HullFill = hullFill,
                    ShieldFill = shieldFill,
                    WorldPos = pose.P,
                };

                InsertSorted(in candidate);
            }

            if (FriendlyTargetShipId >= 0)
            {
                bool stillValid = false;
                int visible = Math.Min(entryCount, MaxVisibleCards);
                for (int i = 0; i < visible; i++)
                {
                    if (entries[i].ShipId == FriendlyTargetShipId)
                    {
                        stillValid = true;
                        break;
                    }
                }
                if (!stillValid) FriendlyTargetShipId = -1;
            }
        }

        void InsertSorted(in AllyEntry candidate)
        {
            int insertAt = entryCount;
            for (int i = 0; i < entryCount; i++)
            {
                if (ComparePriority(in candidate, in entries[i]) < 0)
                {
                    insertAt = i;
                    break;
                }
            }

            if (insertAt >= MaxScanBuffer) return;

            int limit = Math.Min(entryCount, MaxScanBuffer - 1);
            for (int j = limit; j > insertAt; j--)
                entries[j] = entries[j - 1];

            entries[insertAt] = candidate;
            if (entryCount < MaxScanBuffer) entryCount++;
        }

        static int ComparePriority(in AllyEntry a, in AllyEntry b)
        {
            if (a.IsParty != b.IsParty) return a.IsParty ? -1 : 1;
            int distCmp = a.Distance.CompareTo(b.Distance);
            if (distCmp != 0) return distCmp;
            return a.ShipId.CompareTo(b.ShipId);
        }

        public static bool IsPartyMember(Game game, string shipName)
        {
            var members = game != null && game.Social != null ? game.Social.Members : null;
            if (members == null || members.Count <= 1 || string.IsNullOrEmpty(shipName))
                return false;
            return IsPartyMember(members, shipName, game.Callsign);
        }

        static bool IsPartyMember(IReadOnlyList<NativeSocial.Member> members, string shipName, string localName)
        {
            if (members == null || string.IsNullOrEmpty(shipName)) return false;
            if (!string.IsNullOrEmpty(localName) && string.Equals(shipName, localName, StringComparison.OrdinalIgnoreCase))
                return false;
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                if (m != null && !string.IsNullOrEmpty(m.Name)
                    && string.Equals(m.Name, shipName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static bool HasWeaponEquipped(JObject loadout, string weaponKey)
        {
            if (loadout == null) return false;
            JToken primary = loadout["wep"];
            if (primary != null && primary.Type == JTokenType.String
                && string.Equals((string)primary, weaponKey, StringComparison.Ordinal))
                return true;
            JToken secondary = loadout["wep2"];
            if (secondary != null && secondary.Type == JTokenType.String
                && string.Equals((string)secondary, weaponKey, StringComparison.Ordinal))
                return true;
            return false;
        }

        void DrawCardStack(Event ev, bool isRepaint, bool isMouseDown, int visible)
        {
            if (isRepaint)
            {
                var headerRect = new Rect(StackX, StackY, CardWidth, HeaderHeight);
                Color accentBar = hasAnyPartyMember ? PartyColor : NativeUiTheme.AccentSoft;
                NativeMenuSkin.Fill(new Rect(headerRect.x, headerRect.y + 3f, 3f, HeaderHeight - 6f), accentBar);
                GUI.Label(new Rect(headerRect.x + 8f, headerRect.y, 136f, HeaderHeight),
                    hasAnyPartyMember ? HeaderSquad : HeaderAllies, headerTitleStyle);
                GUI.Label(new Rect(headerRect.x + 136f, headerRect.y, CardWidth - 138f, HeaderHeight),
                    HeaderHint, headerHintStyle);
            }

            float y = StackY + HeaderHeight + 4f;
            for (int i = 0; i < visible; i++)
            {
                var entry = entries[i];
                var cardRect = new Rect(StackX, y, CardWidth, CardHeight);

                if (isMouseDown && Cursor.lockState != CursorLockMode.Locked && cardRect.Contains(ev.mousePosition))
                {
                    FriendlyTargetShipId = FriendlyTargetShipId == entry.ShipId ? -1 : entry.ShipId;
                    ev.Use();
                }
                else if (isRepaint)
                {
                    DrawAllyCard(cardRect, i, in entry);
                }

                y += CardHeight + CardGap;
            }
        }

        void DrawAllyCard(Rect rect, int slotIndex, in AllyEntry entry)
        {
            bool focused = entry.ShipId == FriendlyTargetShipId;

            GUI.Box(rect, GUIContent.none, NativeMenuSkin.RoundedCard);

            if (focused)
            {
                NativeMenuSkin.Fill(new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, rect.height - 2f),
                    NativeUiTheme.WithAlpha(PartyColor, 0.14f));
                DrawBorder(rect, NativeUiTheme.WithAlpha(PartyColor, 0.90f));
            }
            else if (entry.IsParty)
            {
                DrawBorder(rect, NativeUiTheme.WithAlpha(PartyColor, 0.48f));
            }

            Color sideBar = (focused || entry.IsParty) ? PartyColor : NativeUiTheme.BorderStrong;
            NativeMenuSkin.Fill(new Rect(rect.x + 1f, rect.y + 4f, 3f, rect.height - 8f), sideBar);

            UpdateSlotStrings(slotIndex, entry.RawName, entry.DistanceMeters);
            string displayName = textCaches[slotIndex].DisplayName;
            string distText = textCaches[slotIndex].DistanceText;

            float innerX = rect.x + 10f;
            float innerW = rect.width - 18f;

            // Top row: Callsign + [PARTY]/[ALLY] badge + distance
            var nameRect = new Rect(innerX, rect.y + 4f, 114f, 17f);
            var nStyle = focused ? nameFocusedStyle : entry.IsParty ? namePartyStyle : nameStyle;
            GUI.Label(nameRect, displayName, NativeFonts.ForText(nStyle, displayName));

            var badgeRect = new Rect(innerX + 114f, rect.y + 5f, 48f, 15f);
            GUI.Label(badgeRect, entry.IsParty ? BadgeParty : BadgeAlly,
                entry.IsParty ? badgePartyStyle : badgeAllyStyle);

            var distRect = new Rect(innerX + 162f, rect.y + 5f, innerW - 162f, 15f);
            GUI.Label(distRect, distText, distStyle);

            // Hull bar (emerald -> amber -> red)
            float hullY = rect.y + 25f;
            const float hullH = 6f;
            NativeMenuSkin.Fill(new Rect(innerX, hullY, innerW, hullH),
                NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0.88f));
            Color hullColor = entry.HullFill >= 0.55f
                ? HullEmerald
                : entry.HullFill >= 0.25f ? HullAmber : HullRed;
            float hullW = Mathf.Max(0f, (innerW - 2f) * entry.HullFill);
            if (hullW > 0.5f)
                NativeMenuSkin.Fill(new Rect(innerX + 1f, hullY + 1f, hullW, hullH - 2f), hullColor);

            // Shield bar (cyan)
            float shdY = rect.y + 34f;
            const float shdH = 4f;
            NativeMenuSkin.Fill(new Rect(innerX, shdY, innerW, shdH),
                NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0.78f));
            float shdW = Mathf.Max(0f, (innerW - 2f) * entry.ShieldFill);
            if (shdW > 0.5f)
                NativeMenuSkin.Fill(new Rect(innerX + 1f, shdY + 1f, shdW, shdH - 2f), NativeUiTheme.Secondary);
        }

        void DrawHealTargetMarker(WorldView view, float logicalW, float logicalH, float scale, int visible)
        {
            int idx = -1;
            for (int i = 0; i < visible; i++)
            {
                if (entries[i].ShipId == FriendlyTargetShipId)
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0) return;

            var target = entries[idx];
            Camera cam = view.FlightCamera;
            Vector3 world = view.Relative(target.WorldPos);
            Vector3 pt = cam.WorldToScreenPoint(world);
            float sx = pt.x / scale;
            float sy = logicalH - pt.y / scale;
            float pulse = 0.80f + 0.20f * Mathf.Sin(Time.unscaledTime * 5.5f);

            if (pt.z > 1f && sx > 22f && sx < logicalW - 22f && sy > 22f && sy < logicalH - 22f)
            {
                float radius = 24f;
                if (TargetHudGeometry.TryBracket(target.Hull, target.Distance, pt.z, sx, sy,
                        logicalW, logicalH, out double halfSize))
                {
                    radius = Mathf.Clamp((float)halfSize + 10f, 20f, 46f);
                }

                Color prev = GUI.color;
                GUI.color = new Color(HullEmerald.r, HullEmerald.g, HullEmerald.b, pulse);
                GUI.DrawTexture(new Rect(sx - radius, sy - radius, radius * 2f, radius * 2f), diamondTexture);
                GUI.color = prev;

                float tagW = 112f;
                float tagX = Mathf.Clamp(sx - tagW * 0.5f, 8f, logicalW - tagW - 8f);
                float tagY = Mathf.Clamp(sy - radius - 18f, 8f, logicalH - 36f);

                DrawTagWithShadow(new Rect(tagX, tagY, tagW, 15f), TagHealTarget, tagStyle);

                if (medbeamEquipped)
                {
                    float hintW = 124f;
                    float hintX = Mathf.Clamp(sx - hintW * 0.5f, 8f, logicalW - hintW - 8f);
                    float hintY = Mathf.Clamp(sy + radius + 3f, 24f, logicalH - 18f);
                    DrawTagWithShadow(new Rect(hintX, hintY, hintW, 14f), TagMedbeamReady, medbeamStyle);
                }
            }
            else
            {
                Vector3 camLocal = cam.transform.InverseTransformPoint(world);
                if (ProjectedHudCues.TryEdge(camLocal.x, camLocal.y, logicalW, logicalH,
                        out double ex, out double ey, out double angle))
                {
                    float r = 11f;
                    Color prev = GUI.color;
                    GUI.color = new Color(HullEmerald.r, HullEmerald.g, HullEmerald.b, pulse * 0.9f);
                    GUI.DrawTexture(new Rect((float)ex - r, (float)ey - r, r * 2f, r * 2f), diamondTexture);
                    GUI.color = prev;

                    float labelW = 92f;
                    float lx = (float)ProjectedHudCues.ArrowLabelX(ex, angle, labelW, logicalW) - labelW * 0.5f;
                    float ly = (float)ProjectedHudCues.ArrowLabelY(ey, angle, 15f) - 7.5f;
                    DrawTagWithShadow(new Rect(lx, ly, labelW, 15f), TagHealTarget, tagStyle);
                }
            }
        }

        void DrawTagWithShadow(Rect rect, string text, GUIStyle style)
        {
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, tagShadowStyle);
            GUI.Label(rect, text, style);
        }

        void UpdateSlotStrings(int slotIndex, string rawName, int meters)
        {
            ref var cache = ref textCaches[slotIndex];
            if (!string.Equals(cache.LastRawName, rawName, StringComparison.Ordinal))
            {
                cache.LastRawName = rawName;
                if (string.IsNullOrEmpty(rawName))
                    cache.DisplayName = "Pilot";
                else if (rawName.Length > 15)
                    cache.DisplayName = rawName.Substring(0, 14) + "…";
                else
                    cache.DisplayName = rawName;
            }
            if (cache.LastMeters != meters)
            {
                cache.LastMeters = meters;
                cache.DistanceText = meters.ToString() + "m";
            }
        }

        static void DrawBorder(Rect rect, Color color)
        {
            NativeMenuSkin.Fill(new Rect(rect.x, rect.y, rect.width, 1f), color);
            NativeMenuSkin.Fill(new Rect(rect.x, rect.y + rect.height - 1f, rect.width, 1f), color);
            NativeMenuSkin.Fill(new Rect(rect.x, rect.y, 1f, rect.height), color);
            NativeMenuSkin.Fill(new Rect(rect.x + rect.width - 1f, rect.y, 1f, rect.height), color);
        }

        void EnsureStyles()
        {
            if (headerTitleStyle != null && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;

            var baseNote = NativeMenuSkin.Note;

            headerTitleStyle = NativeFonts.Apply(new GUIStyle(baseNote)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            headerTitleStyle.normal.textColor = NativeUiTheme.InkBright;

            headerHintStyle = NativeFonts.Apply(new GUIStyle(headerTitleStyle)
            {
                fontSize = 9,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleRight,
            }, NativeFonts.Face.ChakraMedium);
            headerHintStyle.normal.textColor = NativeUiTheme.InkDim;

            nameStyle = NativeFonts.Apply(new GUIStyle(baseNote)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                richText = false,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            nameStyle.normal.textColor = NativeUiTheme.Ink;

            namePartyStyle = new GUIStyle(nameStyle);
            namePartyStyle.normal.textColor = PartyColor;

            nameFocusedStyle = new GUIStyle(nameStyle)
            {
                fontStyle = FontStyle.Bold,
            };
            nameFocusedStyle.normal.textColor = PartyColor;

            badgePartyStyle = NativeFonts.Apply(new GUIStyle(baseNote)
            {
                fontSize = 9,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraSemiBold);
            badgePartyStyle.normal.textColor = PartyColor;

            badgeAllyStyle = new GUIStyle(badgePartyStyle);
            badgeAllyStyle.normal.textColor = NativeUiTheme.AccentSoft;

            distStyle = NativeFonts.Apply(new GUIStyle(baseNote)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleRight,
                wordWrap = false,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraMedium);
            distStyle.normal.textColor = NativeUiTheme.InkDim;

            tagStyle = NativeFonts.Apply(new GUIStyle(baseNote)
            {
                fontSize = 10,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            tagStyle.normal.textColor = HullEmerald;

            tagShadowStyle = new GUIStyle(tagStyle);
            tagShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f);

            medbeamStyle = new GUIStyle(tagStyle)
            {
                fontSize = 9,
            };
            medbeamStyle.normal.textColor = MedbeamReadyInk;
        }

        void EnsureDiamondTexture()
        {
            if (diamondTexture != null) return;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            float half = (size - 1) * 0.5f;
            float outerR = half - 2.5f;
            float strokeHalf = 1.6f;
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float dy = Mathf.Abs(y - half);
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x - half);
                    // L1 distance defines a crisp 45-degree diamond; scale by 1/sqrt(2) for Euclidean thickness.
                    float distToEdge = Mathf.Abs((dx + dy) - outerR) * 0.70710678f;
                    float alpha = Mathf.Clamp01(strokeHalf - distToEdge);
                    // Subtle inner glow near corners.
                    float cornerBoost = Mathf.Clamp01(1f - Mathf.Min(dx, dy) / 6f) * 0.35f;
                    float finalA = Mathf.Clamp01(alpha + alpha * cornerBoost);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, finalA);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            diamondTexture = tex;
        }
    }
}
