using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // GW2-style top-right Dynamic World Event HUD, Active Timed Boons strip,
    // and subtle [G] MMO hub hint pill with claimable quest / invite badge.
    public sealed class NativeWorldEventHUD : MonoBehaviour
    {
        public NativeApp App;

        Texture2D whiteTex;
        Texture2D gradientTex;
        int themeRev = -1;

        GUIStyle badgeStyle;
        GUIStyle titleStyle;
        GUIStyle subStyle;
        GUIStyle timerStyle;
        GUIStyle barLabelStyle;
        GUIStyle medalStyle;
        GUIStyle metaStyle;
        GUIStyle boonStyle;
        GUIStyle hintStyle;
        string lastAnnouncedEventKey;
        string bannerTitle;
        string bannerSub;
        bool bannerIsBoss;
        double bannerExpiresAt;

        void EnsureResources()
        {
            if (whiteTex == null)
            {
                whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                whiteTex.SetPixel(0, 0, Color.white);
                whiteTex.Apply(false, true);
            }
            if (gradientTex != null && themeRev == NativeUiTheme.Revision && badgeStyle != null)
                return;

            themeRev = NativeUiTheme.Revision;
            if (gradientTex != null) Destroy(gradientTex);
            gradientTex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            gradientTex.wrapMode = TextureWrapMode.Clamp;
            Color cLeft = NativeUiTheme.Secondary;
            Color cRight = NativeUiTheme.Accent;
            for (int x = 0; x < 64; x++)
                gradientTex.SetPixel(x, 0, Color.Lerp(cLeft, cRight, x / 63f));
            gradientTex.Apply(false, true);

            badgeStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);

            titleStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);

            subStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraMedium);

            timerStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleRight,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);

            barLabelStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraSemiBold);

            medalStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 10,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(4, 4, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);

            metaStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleRight,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);

            boonStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(8, 8, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraSemiBold);

            hintStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 11,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraMedium);
        }

        void OnDestroy()
        {
            if (whiteTex != null) Destroy(whiteTex);
            if (gradientTex != null) Destroy(gradientTex);
            whiteTex = null;
            gradientTex = null;
        }

        void OnGUI()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint)
                return;

            var host = App != null ? App : GetComponent<NativeApp>();
            if (host == null || host.SmokeMode) return;
            var game = host.CurrentGame;
            if (game == null || !game.Welcomed || !game.Playing || game.Fatal) return;
            if (host.IsOverlayOpen) return;
            if (game.Sector == "tut" || CompetitiveMatchState.Arena(game.Sector)) return;

            EnsureResources();

            float marginRight = 18f;
            float cardW = Mathf.Clamp(Screen.width * 0.23f, 276f, 332f);
            float x = Screen.width - cardW - marginRight;
            float y = 66f;
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            // 0. Live 3D Boss Waypoint Beacon (theme-independent gold/crimson marker so bosses are unmistakable)
            DrawBoss3dMarkers(host, game);

            // 0a. Strike / Raid Arena Tactical Card (when inside 3D Strike Arena)
            if (game.Sector == "strike")
            {
                y += DrawStrikeArenaCard(game, x, y, cardW) + 8f;
            }

            // 0b. The Crucible Warfront Tactical Card (when inside 3D Warfront)
            if (game.Sector == "crucible")
            {
                y += DrawCrucibleCard(game, x, y, cardW) + 8f;
            }

            // 0c. Multi-Phase Sector Meta-Event & World Boss Bar (Stages 1-3)
            JObject meta = game.MetaEventState;
            if (meta != null && IsMetaEventActiveInSector(meta, game.Sector))
            {
                y += DrawMetaEventCard(meta, x, y, cardW) + 8f;
            }

            // 1. GW2-style Dynamic World Event Card
            JObject ev = game.ActiveWorldEvent;
            if (ev != null && IsEventVisibleInSector(ev, game.Sector))
            {
                y += DrawWorldEventCard(ev, x, y, cardW, nowMs) + 8f;
            }

            // 1b. Prevalent Top-Center Dynamic Event / World Boss Pop-Up Banner
            DrawDynamicEventPopupBanner(game, meta, ev);

            // 2. Active Timed Boons Strip
            var quests = game.Quests;
            if (quests != null && quests.ActiveBoons != null && quests.ActiveBoons.Count > 0)
            {
                y += DrawActiveBoons(quests, x, y, cardW, nowMs) + 6f;
            }

            // 3. Subtle [G] Guild · Quests · Nova Shop hint pill
            DrawHintPill(game, x, y, cardW);
        }

        void DrawDynamicEventPopupBanner(Game game, JObject meta, JObject ev)
        {
            string key = null, title = null, sub = null;
            bool isBoss = false;
            if (meta != null && IsMetaEventActiveInSector(meta, game.Sector))
            {
                int stage = Int(meta, "stage", 1);
                string name = Str(meta, "name", "Zone Meta-Event");
                string stageName = Str(meta, "stageName", stage == 3 ? "World Boss" : "Stage " + stage);
                key = "meta:" + game.Sector + ":" + name + ":" + stage;
                isBoss = stage >= 3;
                title = (isBoss ? "WORLD BOSS ACTIVE: " : "ZONE EVENT: ") + name.ToUpperInvariant();
                sub = stageName + " — Follow the marker and contribute to earn Bronze / Silver / Gold loot!";
            }
            else if (ev != null && IsEventVisibleInSector(ev, game.Sector))
            {
                string evId = Str(ev, "id", Str(ev, "name", "event"));
                string evName = Str(ev, "name", "Dynamic Event");
                string evDesc = Str(ev, "description", Str(ev, "objective", "Join pilots in the sector to complete this event!"));
                key = "ev:" + game.Sector + ":" + evId;
                title = "DYNAMIC EVENT: " + evName.ToUpperInvariant();
                sub = evDesc;
            }

            if (key != null && key != lastAnnouncedEventKey)
            {
                lastAnnouncedEventKey = key;
                bannerTitle = title;
                bannerSub = sub;
                bannerIsBoss = isBoss;
                bannerExpiresAt = Time.realtimeSinceStartupAsDouble + 7.5;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            if (string.IsNullOrEmpty(bannerTitle) || now > bannerExpiresAt) return;

            float rem = (float)(bannerExpiresAt - now);
            float alpha = Mathf.Clamp01(rem < 1f ? rem : 1f);
            float bw = Mathf.Clamp(Screen.width * 0.44f, 380f, 560f);
            float bh = 62f;
            float bx = (Screen.width - bw) * 0.5f;
            float by = 54f;

            Color accent = bannerIsBoss
                ? new Color(1f, 0.25f, 0.34f, alpha)
                : new Color(1f, 0.78f, 0.26f, alpha);
            Color bg = new Color(0.04f, 0.06f, 0.12f, 0.90f * alpha);

            Color prevCol = GUI.color;
            GUI.color = bg;
            GUI.DrawTexture(new Rect(bx, by, bw, bh), whiteTex);
            GUI.color = accent;
            GUI.DrawTexture(new Rect(bx, by, bw, 3f), whiteTex);
            GUI.DrawTexture(new Rect(bx, by + bh - 2f, bw, 2f), whiteTex);
            GUI.DrawTexture(new Rect(bx, by, 4f, bh), whiteTex);
            GUI.DrawTexture(new Rect(bx + bw - 4f, by, 4f, bh), whiteTex);
            GUI.color = prevCol;

            titleStyle.alignment = TextAnchor.MiddleCenter;
            titleStyle.normal.textColor = accent;
            GUI.Label(new Rect(bx + 12f, by + 6f, bw - 24f, 24f), bannerTitle, titleStyle);
            titleStyle.alignment = TextAnchor.MiddleLeft;

            subStyle.alignment = TextAnchor.MiddleCenter;
            subStyle.normal.textColor = new Color(0.92f, 0.96f, 1f, alpha);
            GUI.Label(new Rect(bx + 14f, by + 30f, bw - 28f, 26f), bannerSub ?? "", subStyle);
            subStyle.alignment = TextAnchor.MiddleLeft;
        }

        static bool IsMetaEventActiveInSector(JObject meta, string currentSector)
        {
            if (meta == null) return false;
            int stage = Int(meta, "stage", 0);
            if (stage < 1 || stage > 3) return false;
            string metaSector = Str(meta, "sectorId", Str(meta, "sector"));
            if (!string.IsNullOrEmpty(metaSector) && !string.IsNullOrEmpty(currentSector)
                && !string.Equals(metaSector, currentSector, StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }

        float DrawMetaEventCard(JObject meta, float x, float y, float w)
        {
            string name = Str(meta, "name", "Sector Meta-Event");
            int stage = Math.Max(1, Math.Min(3, Int(meta, "stage", 1)));
            string stageName = Str(meta, "stageName", stage == 3 ? "World Boss Encounter" : "Stage " + stage);
            int progress = Math.Max(0, Int(meta, "progress", 0));
            int target = Math.Max(1, Int(meta, "target", 100));
            int participants = Math.Max(0, Int(meta, "participantCount", 0));
            JObject boss = meta["boss"] as JObject;

            bool hasBoss = boss != null && (stage >= 3 || Dbl(boss, "maxHp", 0) > 0);
            int bossPhase = hasBoss ? Math.Max(1, Int(boss, "phase", 1)) : 1;
            bool shieldActive = hasBoss && boss["shieldActive"]?.Type == JTokenType.Boolean && (bool)boss["shieldActive"];
            bool enraged = hasBoss && boss["enraged"]?.Type == JTokenType.Boolean && (bool)boss["enraged"];
            string bossName = hasBoss ? Str(boss, "name", stageName) : "";

            string headerBadge = hasBoss
                ? "WORLD BOSS · PHASE " + bossPhase
                : "SECTOR META · STAGE " + stage + "/3";

            string statusTag;
            Color statusTagColor;
            if (enraged && shieldActive)
            {
                statusTag = "SHIELD · ENRAGED";
                statusTagColor = NativeUiTheme.Danger;
            }
            else if (enraged)
            {
                statusTag = "ENRAGED";
                statusTagColor = NativeUiTheme.Danger;
            }
            else if (shieldActive)
            {
                statusTag = "SHIELDED";
                statusTagColor = NativeUiTheme.Secondary;
            }
            else
            {
                statusTag = "STAGE " + stage + "/3";
                statusTagColor = NativeUiTheme.Gold;
            }

            float pad = 11f;
            float h = 148f;
            Rect card = new Rect(x, y, w, h);

            Color glowCol = hasBoss ? NativeUiTheme.Gold : NativeUiTheme.Accent;
            DrawRect(new Rect(card.x - 1f, card.y - 1f, card.width + 2f, card.height + 2f),
                NativeUiTheme.WithAlpha(glowCol, hasBoss ? 0.42f : 0.30f));
            DrawRect(card, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.92f));
            DrawBorder(card, hasBoss ? NativeUiTheme.Gold : NativeUiTheme.WithAlpha(NativeUiTheme.BorderStrong, 0.90f), 1.5f);
            GUI.DrawTexture(new Rect(card.x, card.y, card.width, 3f), gradientTex);

            float cy = card.y + 8f;
            float innerW = card.width - pad * 2f;

            // Row 1: Meta/Boss Stage Badge + Status Tag (SHIELDED / ENRAGED / STAGE X/3)
            badgeStyle.normal.textColor = hasBoss ? NativeUiTheme.Gold : NativeUiTheme.Secondary;
            GUI.Label(new Rect(card.x + pad, cy, innerW - 108f, 15f), headerBadge, NativeFonts.ForText(badgeStyle, headerBadge));

            timerStyle.normal.textColor = statusTagColor;
            GUI.Label(new Rect(card.x + pad + innerW - 108f, cy, 108f, 15f), statusTag, timerStyle);
            cy += 17f;

            // Row 2: Meta-Event Title
            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(card.x + pad, cy, innerW, 20f), name, NativeFonts.ForText(titleStyle, name));
            cy += 21f;

            // Row 3: Stage Name or Boss Name
            string subLine = hasBoss && !string.IsNullOrEmpty(bossName) ? bossName : stageName;
            subStyle.normal.textColor = hasBoss ? NativeUiTheme.Accent : NativeUiTheme.InkDim;
            GUI.Label(new Rect(card.x + pad, cy, innerW, 16f), subLine, NativeFonts.ForText(subStyle, subLine));
            cy += 19f;

            // Row 4: Boss HP Bar OR Stage Progress Bar
            if (hasBoss)
            {
                double hp = Math.Max(0.0, Dbl(boss, "hp", 0.0));
                double maxHp = Math.Max(1.0, Dbl(boss, "maxHp", 100.0));
                float hpRatio = Mathf.Clamp01((float)(hp / maxHp));
                string tagSuffix = enraged ? " · ENRAGED" : (shieldActive ? " · SHIELDED" : "");
                string hpLabel = "BOSS HP " + Math.Round(hp).ToString("N0", CultureInfo.InvariantCulture)
                    + " / " + Math.Round(maxHp).ToString("N0", CultureInfo.InvariantCulture)
                    + " (" + Mathf.RoundToInt(hpRatio * 100f) + "%)" + tagSuffix;
                Color barCol = enraged ? NativeUiTheme.Danger : (shieldActive ? NativeUiTheme.Secondary : NativeUiTheme.Accent);
                DrawGradientBar(new Rect(card.x + pad, cy, innerW, 16f), hpRatio, barCol, hpLabel, !enraged && !shieldActive);
            }
            else
            {
                float ratio = Mathf.Clamp01((float)progress / target);
                string progLabel = progress.ToString("N0", CultureInfo.InvariantCulture)
                    + " / " + target.ToString("N0", CultureInfo.InvariantCulture)
                    + " (" + Mathf.RoundToInt(ratio * 100f) + "%)";
                DrawGradientBar(new Rect(card.x + pad, cy, innerW, 16f), ratio, NativeUiTheme.Secondary, progLabel, true);
            }
            cy += 21f;

            // Row 5: Stage Pill + Participant Count
            string pillText = hasBoss ? "WORLD BOSS" : "STAGE " + stage + "/3";
            Color pillCol = hasBoss ? NativeUiTheme.Gold : NativeUiTheme.Secondary;
            Rect pillRect = new Rect(card.x + pad, cy, 94f, 18f);
            DrawRect(pillRect, NativeUiTheme.WithAlpha(pillCol, 0.22f));
            DrawBorder(pillRect, pillCol, 1f);
            medalStyle.normal.textColor = pillCol;
            GUI.Label(pillRect, pillText, medalStyle);

            string pText = participants + (participants == 1 ? " pilot active" : " pilots active");
            metaStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(pillRect.xMax + 6f, cy, innerW - pillRect.width - 6f, 18f), pText, metaStyle);
            cy += 22f;

            // Row 6: Plain-English Tactical Instruction so players always know how to interact
            string howTo;
            Color howCol;
            if (!hasBoss)
            {
                howTo = "HOW TO HELP: Defeat hostiles, mine ore, or fish here to summon the World Boss.";
                howCol = new Color(0.56f, 0.94f, 1f, 1f);
            }
            else if (enraged)
            {
                howTo = "ENRAGED: Dodge barrages with Boost [Shift] & burn remaining boss HP!";
                howCol = new Color(1f, 0.45f, 0.45f, 1f);
            }
            else if (shieldActive)
            {
                howTo = "SHIELD UP: Destroy escort drones or sustain heavy fire to break the shield!";
                howCol = new Color(0.42f, 0.92f, 1f, 1f);
            }
            else
            {
                howTo = "OBJECTIVE: Shoot the marked World Boss! All contributors earn medal loot.";
                howCol = new Color(1f, 0.84f, 0.42f, 1f);
            }
            subStyle.normal.textColor = howCol;
            GUI.Label(new Rect(card.x + pad, cy, innerW, 28f), howTo, NativeFonts.ForText(subStyle, howTo));

            return h;
        }

        static readonly Color BossMarkerGold = new Color(1f, 0.78f, 0.24f, 1f);
        static readonly Color BossMarkerDanger = new Color(1f, 0.28f, 0.34f, 1f);

        void DrawBoss3dMarkers(NativeApp host, Game game)
        {
            var view = host.View;
            if (view == null || view.FlightCamera == null || !view.TryHudFrame(game, out double hudNow))
                return;
            var cam = view.FlightCamera;
            V3 localPos = game.Predictor.State.Position;

            // Find active boss name from Meta-Event or Strike/Raid instance
            string expectedBossName = null;
            bool enraged = false;
            if (game.Sector == "strike")
            {
                var inst = game.InstancesState?["activeInstance"] as JObject;
                var enc = inst?["currentEncounter"] as JObject;
                expectedBossName = Str(enc, "bossName");
                enraged = enc?["enraged"]?.Type == JTokenType.Boolean && (bool)enc["enraged"];
            }
            else if (game.MetaEventState != null && IsMetaEventActiveInSector(game.MetaEventState, game.Sector))
            {
                var boss = game.MetaEventState["boss"] as JObject;
                expectedBossName = Str(boss, "name");
                enraged = boss?["enraged"]?.Type == JTokenType.Boolean && (bool)boss["enraged"];
            }

            foreach (var pair in game.Ships)
            {
                if (pair.Key == game.You) continue;
                if (!ProjectedHudCues.TryActor(game, pair.Key, hudNow, out var ship, out var pose, out bool enemy))
                    continue;
                if (!enemy || ship.Human == true) continue;
                bool isBoss = (!string.IsNullOrEmpty(expectedBossName)
                        && !string.IsNullOrEmpty(ship.Name)
                        && string.Equals(ship.Name, expectedBossName, StringComparison.OrdinalIgnoreCase))
                    || ship.HpMax >= 4500;
                if (!isBoss) continue;

                double dist = (pose.P - localPos).Length;
                int distM = Math.Max(0, (int)Math.Round(dist));
                Color col = enraged ? BossMarkerDanger : BossMarkerGold;
                string label = "◆ BOSS · " + (string.IsNullOrEmpty(ship.Name) ? "TARGET" : ship.Name) + " · " + distM + "m";

                Vector3 world = view.Relative(pose.P);
                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z > 0.5f && sp.x >= 24f && sp.x <= Screen.width - 24f && sp.y >= 24f && sp.y <= Screen.height - 24f)
                {
                    float px = sp.x;
                    float py = Screen.height - sp.y - 36f;
                    Rect tagRect = new Rect(px - 140f, py - 12f, 280f, 22f);
                    DrawRect(new Rect(px - 110f, py - 11f, 220f, 20f), new Color(0.06f, 0.04f, 0.10f, 0.80f));
                    DrawBorder(new Rect(px - 110f, py - 11f, 220f, 20f), col, 1.5f);
                    barLabelStyle.normal.textColor = col;
                    GUI.Label(tagRect, label, NativeFonts.ForText(barLabelStyle, label));
                }
                else
                {
                    Vector3 camRel = cam.transform.InverseTransformPoint(world);
                    float ang = Mathf.Atan2(camRel.y, camRel.x);
                    float rx = Screen.width * 0.5f - 64f;
                    float ry = Screen.height * 0.5f - 64f;
                    float ex = Screen.width * 0.5f + Mathf.Cos(ang) * rx;
                    float ey = Screen.height * 0.5f - Mathf.Sin(ang) * ry;
                    Rect edgeRect = new Rect(ex - 72f, ey - 11f, 144f, 22f);
                    DrawRect(edgeRect, new Color(0.08f, 0.04f, 0.12f, 0.86f));
                    DrawBorder(edgeRect, col, 1.5f);
                    barLabelStyle.normal.textColor = col;
                    GUI.Label(edgeRect, "▶ BOSS " + distM + "m", barLabelStyle);
                }
            }
        }

        float DrawStrikeArenaCard(Game game, float x, float y, float w)
        {
            var inst = game.InstancesState?["activeInstance"] as JObject;
            var enc = inst?["currentEncounter"] as JObject;
            string instName = Str(inst, "name", "Strike & Raid Arena");
            string bossName = Str(enc, "bossName", Str(enc, "name", "Wing Boss"));
            int wingIdx = Int(inst, "currentWingIndex", 0) + 1;
            int wingTotal = Math.Max(1, Int(inst, "totalWings", 1));
            double hp = Math.Max(0.0, Dbl(enc, "hp", 0.0));
            double maxHp = Math.Max(1.0, Dbl(enc, "maxHp", Dbl(enc, "bossHp", 100.0)));
            bool cleared = inst == null || enc == null || hp <= 0.5 || string.Equals(Str(inst, "status"), "completed", StringComparison.OrdinalIgnoreCase);
            float hpRatio = cleared ? 0f : Mathf.Clamp01((float)(hp / maxHp));
            bool shielded = !cleared && hpRatio <= 0.60f && hpRatio > 0.25f;
            bool enraged = !cleared && hpRatio <= 0.25f;

            float pad = 11f;
            float h = 148f;
            Rect card = new Rect(x, y, w, h);
            Color frameCol = enraged ? BossMarkerDanger : BossMarkerGold;
            DrawRect(new Rect(card.x - 1f, card.y - 1f, card.width + 2f, card.height + 2f), NativeUiTheme.WithAlpha(frameCol, 0.36f));
            DrawRect(card, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.92f));
            DrawBorder(card, frameCol, 1.5f);
            GUI.DrawTexture(new Rect(card.x, card.y, card.width, 3f), gradientTex);

            float cy = card.y + 8f;
            float innerW = card.width - pad * 2f;

            badgeStyle.normal.textColor = frameCol;
            GUI.Label(new Rect(card.x + pad, cy, innerW - 96f, 15f), "3D STRIKE / RAID ARENA", badgeStyle);
            timerStyle.normal.textColor = NativeUiTheme.Secondary;
            GUI.Label(new Rect(card.x + pad + innerW - 96f, cy, 96f, 15f), "WING " + wingIdx + "/" + wingTotal, timerStyle);
            cy += 17f;

            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(card.x + pad, cy, innerW, 20f), instName, NativeFonts.ForText(titleStyle, instName));
            cy += 21f;

            subStyle.normal.textColor = frameCol;
            GUI.Label(new Rect(card.x + pad, cy, innerW, 16f), cleared ? "Wing Boss Defeated!" : bossName, NativeFonts.ForText(subStyle, bossName));
            cy += 19f;

            string barLabel = cleared
                ? "WING CLEARED (100%)"
                : "BOSS HP " + Math.Round(hp).ToString("N0", CultureInfo.InvariantCulture) + " / " + Math.Round(maxHp).ToString("N0", CultureInfo.InvariantCulture) + " (" + Mathf.RoundToInt(hpRatio * 100f) + "%)";
            DrawGradientBar(new Rect(card.x + pad, cy, innerW, 16f), cleared ? 1f : hpRatio, enraged ? BossMarkerDanger : (shielded ? NativeUiTheme.Secondary : BossMarkerGold), barLabel, false);
            cy += 22f;

            string howTo = cleared
                ? "NEXT: Open [G] Endgame -> Strikes for Next Wing, or fly to the Hub Return Gate."
                : enraged
                    ? "FINAL BURN: Boss enraged! Evade with [Shift] & focus fire to finish!"
                    : shielded
                        ? "SHIELD PHASE: Destroy escort drones & hammer the boss! Healers press [Y] + LMB."
                        : "OBJECTIVE: Focus fire on the marked Wing Boss! Healers press [Y] to focus allies.";
            subStyle.normal.textColor = cleared ? new Color(0.37f, 1f, 0.72f, 1f) : new Color(1f, 0.86f, 0.48f, 1f);
            GUI.Label(new Rect(card.x + pad, cy, innerW, 38f), howTo, NativeFonts.ForText(subStyle, howTo));

            return h;
        }

        float DrawCrucibleCard(Game game, float x, float y, float w)
        {
            var wvw = game.WvwState;
            int sol = Int(wvw?["scores"] as JObject, "solaris", 0);
            int obs = Int(wvw?["scores"] as JObject, "obsidian", 0);
            string myTeam = Str(wvw, "faction", Str(wvw, "myFaction", ""));
            float ratio = (sol + obs) > 0 ? Mathf.Clamp01((float)sol / (sol + obs)) : 0.5f;

            float pad = 11f;
            float h = 118f;
            Rect card = new Rect(x, y, w, h);
            DrawRect(card, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.92f));
            DrawBorder(card, NativeUiTheme.Accent, 1.5f);
            GUI.DrawTexture(new Rect(card.x, card.y, card.width, 3f), gradientTex);

            float cy = card.y + 8f;
            float innerW = card.width - pad * 2f;

            badgeStyle.normal.textColor = NativeUiTheme.Gold;
            GUI.Label(new Rect(card.x + pad, cy, innerW - 110f, 15f), "THE CRUCIBLE · WARFRONT", badgeStyle);
            timerStyle.normal.textColor = string.Equals(myTeam, "solaris", StringComparison.OrdinalIgnoreCase) ? NativeUiTheme.Gold : NativeUiTheme.Accent;
            GUI.Label(new Rect(card.x + pad + innerW - 110f, cy, 110f, 15f), string.IsNullOrEmpty(myTeam) ? "2-FACTION" : myTeam.ToUpperInvariant(), timerStyle);
            cy += 18f;

            string scoreTxt = "SOLARIS " + sol.ToString("N0", CultureInfo.InvariantCulture) + "  vs  " + obs.ToString("N0", CultureInfo.InvariantCulture) + " OBSIDIAN";
            DrawGradientBar(new Rect(card.x + pad, cy, innerW, 16f), ratio, NativeUiTheme.Gold, scoreTxt, false);
            cy += 22f;

            string howTo = "HOW TO PLAY: Fly inside any glowing Orbital Keep ring to capture it for your team! Enemy pilots are hostile. Return to Hub via the South Gate.";
            subStyle.normal.textColor = new Color(0.75f, 0.92f, 1f, 1f);
            GUI.Label(new Rect(card.x + pad, cy, innerW, 46f), howTo, NativeFonts.ForText(subStyle, howTo));

            return h;
        }

        static bool IsEventVisibleInSector(JObject ev, string currentSector)
        {
            string status = Str(ev, "status");
            if (string.Equals(status, "expired", StringComparison.OrdinalIgnoreCase))
                return false;
            string evSector = Str(ev, "sector");
            if (!string.IsNullOrEmpty(evSector) && !string.IsNullOrEmpty(currentSector)
                && !string.Equals(evSector, currentSector, StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }

        float DrawWorldEventCard(JObject ev, float x, float y, float w, long nowMs)
        {
            string name = Str(ev, "name", "Sector World Event");
            string archetype = Str(ev, "archetype");
            string status = Str(ev, "status", "active");
            JObject boss = ev["boss"] as JObject;
            JObject raid = ev["raid"] as JObject;
            JObject mods = ev["modifiers"] as JObject;
            JObject contrib = ev["myContribution"] as JObject;

            string archetypeBadge = BuildArchetypeBadge(archetype, boss);
            string phaseLine = BuildPhaseLine(archetype, status, boss, raid, mods);
            int remainingSec = ComputeRemainingSeconds(ev, nowMs);
            string timerText = string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase)
                ? "DONE"
                : FormatMmSs(remainingSec);

            float progressRatio;
            string progressLabel;
            ComputeProgress(ev, boss, raid, out progressRatio, out progressLabel);

            string tier = contrib != null ? Str(contrib, "tier") : "";
            int myScore = contrib != null ? Int(contrib, "score") : 0;
            int participants = Int(ev, "participantCount");

            float pad = 11f;
            float h = 112f;
            if (boss != null) h += 16f; // extra bar for shield + hull

            Rect card = new Rect(x, y, w, h);
            // Outer glow + dark synthwave surface
            DrawRect(new Rect(card.x - 1f, card.y - 1f, card.width + 2f, card.height + 2f),
                NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 0.32f));
            DrawRect(card, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.90f));
            DrawBorder(card, NativeUiTheme.WithAlpha(NativeUiTheme.BorderStrong, 0.85f), 1f);
            // Top cyan-to-magenta gradient accent strip
            GUI.DrawTexture(new Rect(card.x, card.y, card.width, 3f), gradientTex);

            float cy = card.y + 8f;
            float innerW = card.width - pad * 2f;

            // Row 1: Badge + Countdown Timer
            badgeStyle.normal.textColor = NativeUiTheme.Secondary;
            GUI.Label(new Rect(card.x + pad, cy, innerW - 64f, 15f), archetypeBadge, NativeFonts.ForText(badgeStyle, archetypeBadge));

            timerStyle.normal.textColor = remainingSec <= 60 && remainingSec > 0 ? NativeUiTheme.Danger : NativeUiTheme.Gold;
            GUI.Label(new Rect(card.x + pad + innerW - 64f, cy, 64f, 15f), timerText, timerStyle);
            cy += 17f;

            // Row 2: Event Title
            titleStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(new Rect(card.x + pad, cy, innerW, 20f), name, NativeFonts.ForText(titleStyle, name));
            cy += 21f;

            // Row 3: Phase / Modifier subtitle
            subStyle.normal.textColor = NativeUiTheme.InkDim;
            GUI.Label(new Rect(card.x + pad, cy, innerW, 16f), phaseLine, NativeFonts.ForText(subStyle, phaseLine));
            cy += 19f;

            // Row 4: Progress Bar(s)
            if (boss != null)
            {
                float shieldPct = Mathf.Clamp01((float)Dbl(boss, "shieldPct") / 100f);
                float hullPct = Mathf.Clamp01((float)Dbl(boss, "hullPct") / 100f);
                DrawGradientBar(new Rect(card.x + pad, cy, innerW, 11f), shieldPct,
                    NativeUiTheme.Secondary, "SHIELD " + Mathf.RoundToInt(shieldPct * 100f) + "%", false);
                cy += 14f;
                DrawGradientBar(new Rect(card.x + pad, cy, innerW, 13f), hullPct,
                    NativeUiTheme.Accent, "HULL " + Mathf.RoundToInt(hullPct * 100f) + "%", true);
                cy += 17f;
            }
            else
            {
                DrawGradientBar(new Rect(card.x + pad, cy, innerW, 15f), progressRatio,
                    NativeUiTheme.Accent, progressLabel, true);
                cy += 20f;
            }

            // Row 5: Medal Tier Badge + Contribution Score + Pilot Count
            Color medalBg;
            Color medalInk;
            string medalLabel = ResolveMedalBadge(tier, out medalBg, out medalInk);
            Rect medalRect = new Rect(card.x + pad, cy, 88f, 18f);
            DrawRect(medalRect, NativeUiTheme.WithAlpha(medalBg, 0.24f));
            DrawBorder(medalRect, medalBg, 1f);
            medalStyle.normal.textColor = medalInk;
            GUI.Label(medalRect, medalLabel, medalStyle);

            string scoreText = "Score " + myScore.ToString("N0", CultureInfo.InvariantCulture)
                + (participants > 0 ? "  ·  " + participants + (participants == 1 ? " pilot" : " pilots") : "");
            metaStyle.normal.textColor = NativeUiTheme.Ink;
            GUI.Label(new Rect(medalRect.xMax + 6f, cy, innerW - medalRect.width - 6f, 18f), scoreText, metaStyle);

            return h;
        }

        float DrawActiveBoons(NativeQuestState quests, float x, float y, float w, long nowMs)
        {
            float startY = y;
            int drawn = 0;
            for (int i = 0; i < quests.ActiveBoons.Count; i++)
            {
                var boon = quests.ActiveBoons[i];
                int rem = boon.ExpiresAtMs > 0 ? boon.GetRemainingSeconds(nowMs) : boon.RemainingSeconds;
                if (rem <= 0) continue;

                float pillH = 22f;
                Rect pill = new Rect(x, y, w, pillH);
                DrawRect(pill, NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceCard, 0.88f));
                DrawBorder(pill, NativeUiTheme.WithAlpha(NativeUiTheme.Gold, 0.65f), 1f);
                DrawRect(new Rect(pill.x, pill.y, 3f, pill.height), NativeUiTheme.Gold);

                string label = "* " + (string.IsNullOrEmpty(boon.Name) ? boon.Id : boon.Name);
                boonStyle.normal.textColor = NativeUiTheme.InkBright;
                GUI.Label(new Rect(pill.x + 6f, pill.y, pill.width - 62f, pillH), label, NativeFonts.ForText(boonStyle, label));

                timerStyle.normal.textColor = NativeUiTheme.Secondary;
                GUI.Label(new Rect(pill.xMax - 56f, pill.y, 50f, pillH), FormatMmSs(rem), timerStyle);

                y += pillH + 4f;
                drawn++;
                if (drawn >= 4) break;
            }
            return drawn > 0 ? (y - startY) : 0f;
        }

        void DrawHintPill(Game game, float x, float y, float w)
        {
            int claimable = game.Quests != null ? game.Quests.ClaimableQuestCount : 0;
            int invites = game.Guild.Invites.Count;
            int alerts = claimable + invites;

            string text = alerts > 0
                ? "[G] Guild · Quests · Nova Shop   [" + alerts + " NEW]"
                : "[G] Guild · Quests · Nova Shop";

            float pillH = 22f;
            Rect pill = new Rect(x, y, w, pillH);
            DrawRect(pill, NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0.72f));
            DrawBorder(pill, alerts > 0
                ? NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 0.80f)
                : NativeUiTheme.WithAlpha(NativeUiTheme.Border, 0.65f), 1f);
            hintStyle.normal.textColor = alerts > 0 ? NativeUiTheme.Gold : NativeUiTheme.InkDim;
            GUI.Label(pill, text, NativeFonts.ForText(hintStyle, text));
        }

        void DrawGradientBar(Rect rect, float ratio, Color solidColor, string label, bool useGradient)
        {
            ratio = Mathf.Clamp01(ratio);
            DrawRect(rect, NativeUiTheme.CockpitTrack);
            if (ratio > 0.001f)
            {
                Rect fill = new Rect(rect.x, rect.y, rect.width * ratio, rect.height);
                if (useGradient)
                    GUI.DrawTextureWithTexCoords(fill, gradientTex, new Rect(0f, 0f, ratio, 1f));
                else
                    DrawRect(fill, solidColor);
            }
            DrawBorder(rect, NativeUiTheme.WithAlpha(NativeUiTheme.Border, 0.75f), 1f);
            barLabelStyle.normal.textColor = NativeUiTheme.InkBright;
            GUI.Label(rect, label, NativeFonts.ForText(barLabelStyle, label));
        }

        static string BuildArchetypeBadge(string archetype, JObject boss)
        {
            if (boss != null)
            {
                string bossName = Str(boss, "name", "DREADNOUGHT");
                return "WORLD EVENT · " + bossName.ToUpperInvariant();
            }
            switch (archetype)
            {
                case "rich-vein-storm": return "WORLD EVENT · MINING SURGE";
                case "cloud-migration": return "WORLD EVENT · EXOTIC MIGRATION";
                case "derelict-raid": return "WORLD EVENT · CAPITAL RAID";
                default: return "WORLD EVENT · SECTOR ALERT";
            }
        }

        static string BuildPhaseLine(string archetype, string status, JObject boss, JObject raid, JObject mods)
        {
            if (string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase))
                return "Event Complete — Rewards Dispatched";
            if (boss != null)
            {
                int phase = Math.Max(1, Int(boss, "phase", 1));
                bool enraged = boss["enraged"]?.Type == JTokenType.Boolean && (bool)boss["enraged"];
                return enraged ? "Phase " + phase + " · ENRAGED — Destroy Hull!" : "Phase " + phase + " · Co-op Boss Assault";
            }
            if (raid != null)
            {
                int stage = Math.Max(1, Int(raid, "stage", 1));
                string stageName = Str(raid, "stageName", "Breach");
                double mult = Dbl(raid, "salvageBonusMultiplier", 1.0);
                return "Stage " + stage + ": " + stageName + " (" + mult.ToString("0.0#", CultureInfo.InvariantCulture) + "x Salvage)";
            }
            if (archetype == "rich-vein-storm")
            {
                int pct = mods != null ? Int(mods, "bonusYieldPct", 50) : 50;
                return "Sector Bonus: +" + pct + "% Mining Yield";
            }
            if (archetype == "cloud-migration")
            {
                double rare = mods != null ? Dbl(mods, "rareBiteMultiplier", 2.5) : 2.5;
                return "Sector Bonus: " + rare.ToString("0.0", CultureInfo.InvariantCulture) + "x Rare Creature Bites";
            }
            return "Contribute in sector to earn Bronze / Silver / Gold rewards";
        }

        static void ComputeProgress(JObject ev, JObject boss, JObject raid, out float ratio, out string label)
        {
            if (raid != null)
            {
                int prog = Int(raid, "progress");
                int req = Math.Max(1, Int(raid, "required", 300));
                ratio = Mathf.Clamp01((float)prog / req);
                label = prog.ToString("N0", CultureInfo.InvariantCulture) + " / " + req.ToString("N0", CultureInfo.InvariantCulture);
                return;
            }
            int total = Int(ev, "totalProgress");
            int goal = Int(ev, "communityGoal");
            if (goal > 0)
            {
                ratio = Mathf.Clamp01((float)total / goal);
                label = "COMMUNITY " + total.ToString("N0", CultureInfo.InvariantCulture) + " / " + goal.ToString("N0", CultureInfo.InvariantCulture);
                return;
            }
            ratio = boss != null ? Mathf.Clamp01(1f - (float)Dbl(boss, "hullPct") / 100f) : 0f;
            label = Mathf.RoundToInt(ratio * 100f) + "%";
        }

        static int ComputeRemainingSeconds(JObject ev, long nowMs)
        {
            long endsAt = Lng(ev, "endsAt");
            if (endsAt > 0 && nowMs > 0)
            {
                long diff = endsAt - nowMs;
                return diff <= 0 ? 0 : (int)Math.Min(int.MaxValue, (diff + 999L) / 1000L);
            }
            long remMs = Lng(ev, "remainingMs");
            return remMs <= 0 ? 0 : (int)Math.Min(int.MaxValue, (remMs + 999L) / 1000L);
        }

        static string ResolveMedalBadge(string tier, out Color bg, out Color ink)
        {
            switch ((tier ?? "").Trim().ToLowerInvariant())
            {
                case "gold":
                    bg = NativeUiTheme.Gold;
                    ink = NativeUiTheme.Gold;
                    return "GOLD MEDAL";
                case "silver":
                    bg = NativeUiTheme.FromHex(0xcfd9e8);
                    ink = NativeUiTheme.InkBright;
                    return "SILVER MEDAL";
                case "bronze":
                    bg = NativeUiTheme.FromHex(0xd9864e);
                    ink = NativeUiTheme.FromHex(0xf7b98b);
                    return "BRONZE MEDAL";
                case "participant":
                    bg = NativeUiTheme.Secondary;
                    ink = NativeUiTheme.Secondary;
                    return "PARTICIPANT";
                default:
                    bg = NativeUiTheme.Border;
                    ink = NativeUiTheme.InkDim;
                    return "NO MEDAL";
            }
        }

        static string FormatMmSs(int totalSeconds)
        {
            if (totalSeconds < 0) totalSeconds = 0;
            int mins = totalSeconds / 60;
            int secs = totalSeconds % 60;
            return mins.ToString("00", CultureInfo.InvariantCulture) + ":" + secs.ToString("00", CultureInfo.InvariantCulture);
        }

        void DrawRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, whiteTex);
            GUI.color = prev;
        }

        void DrawBorder(Rect r, Color c, float t)
        {
            DrawRect(new Rect(r.x, r.y, r.width, t), c);
            DrawRect(new Rect(r.x, r.yMax - t, r.width, t), c);
            DrawRect(new Rect(r.x, r.y, t, r.height), c);
            DrawRect(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        static string Str(JObject o, string k, string fallback = "")
        {
            var t = o?[k];
            return t != null && t.Type == JTokenType.String ? (string)t : fallback;
        }

        static int Int(JObject o, string k, int fallback = 0)
        {
            var t = o?[k];
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer) return (int)(long)t;
            if (t.Type == JTokenType.Float) return (int)Math.Round((double)t);
            return fallback;
        }

        static long Lng(JObject o, string k, long fallback = 0)
        {
            var t = o?[k];
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer) return (long)t;
            if (t.Type == JTokenType.Float) return (long)Math.Floor((double)t);
            return fallback;
        }

        static double Dbl(JObject o, string k, double fallback = 0.0)
        {
            var t = o?[k];
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return fallback;
            double v = (double)t;
            return double.IsNaN(v) || double.IsInfinity(v) ? fallback : v;
        }
    }
}
