using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.FishingPolicy;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Opt-in receive-only IMGUI surface. No local fish phase/outcome is ever synthesized.
    public sealed class NativeFishingHUD : MonoBehaviour
    {
        NativeApp app;
        Game previous;
        World world;
        int generation, mid, spawn;
        long epoch;
        JObject card;
        double cardUntil;
        GUIStyle label, catchStyle, button;
        public void Attach(NativeApp host) { app = host; }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public bool CatchCardVisibleForSmoke => card != null && Time.realtimeSinceStartupAsDouble < cardUntil;
#endif
        bool Current(Game g) => g != null && g.FishingScopeCurrent() && g.Generation == generation
            && g.WorldEpoch == epoch && g.MatchMid == mid && g.Predictor.Spawn == spawn
            && ReferenceEquals(g.World, world);
        void Update()
        {
            var g = app?.CurrentGame;
            if (g == null || !g.FishingScopeCurrent()) { previous = null; card = null; return; }
            if (!ReferenceEquals(previous, g) || !ReferenceEquals(world, g.World)
                || generation != g.Generation || epoch != g.WorldEpoch
                || mid != g.MatchMid || spawn != g.Predictor.Spawn)
            {
                previous = g; world = g.World; generation = g.Generation;
                epoch = g.WorldEpoch; mid = g.MatchMid; spawn = g.Predictor.Spawn;
                card = null;
            }
            if (g.Fishing.CatchCardPending && g.Fishing.LastCatch != null)
            {
                card = (JObject)g.Fishing.LastCatch.DeepClone(); cardUntil = Time.realtimeSinceStartupAsDouble + 6.5;
                g.Fishing.AcknowledgeCard();
            }
            if (card != null && Time.realtimeSinceStartupAsDouble > cardUntil) card = null;
        }
        void Styles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
            NativeFonts.Apply(label, NativeFonts.Face.ChakraRegular);
            label.normal.textColor = Color.white;
            catchStyle = new GUIStyle(label) { fontSize = 18, wordWrap = true };
            NativeFonts.Apply(catchStyle, NativeFonts.Face.OxaniumExtraBold);
            button = new GUIStyle(GUI.skin.button) { fontSize = 14 };
            NativeFonts.Apply(button, NativeFonts.Face.ChakraSemiBold);
        }
        static Color Paint(string color)
        {
            if (color == "@gradient0") return new Color(.2f, .4f, .35f, .55f);
            if (ColorUtility.TryParseHtmlString(color, out var parsed)) return parsed;
            if (color != null && color.StartsWith("rgba(", StringComparison.Ordinal))
            {
                var values = color.Substring(5, color.Length - 6).Split(',');
                if (values.Length == 4 && float.TryParse(values[0], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float r)
                    && float.TryParse(values[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float g)
                    && float.TryParse(values[2], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float b)
                    && float.TryParse(values[3], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float a))
                    return new Color(r / 255f, g / 255f, b / 255f, a);
            }
            return Color.white;
        }
        static void Fill(Rect rect, Color color)
        {
            Color old = GUI.color; GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }
        void OnGUI()
        {
            var g = app?.CurrentGame;
            if (!Current(g) || app.IsOverlayOpen) return;
            Styles();
            // One policy draw for each source-equivalent visible HUD draw, NOT Update or fixed steps.
            if (Event.current.type == EventType.Repaint)
            {
                var facts = FishingProfileFacts.Read(g.Station.Profile);
                var tool = g.Fitted.Get("tool");
                JToken whalePhase = g.Whale?["phase"];
                var context = new FishingHudContext
                {
                    HasPlayer = true, PlayerAlive = g.LocalAlive, State = "match", Sector = g.Sector,
                    Tool = app.FishingToolMode, FitKnown = tool != null,
                    FitToolId = tool?.Id, ViewWidth = Screen.width,
                    ReticleX = Screen.width * .5, ReticleY = Screen.height * .5,
                    AnimationSeconds = Time.realtimeSinceStartupAsDouble,
                    WhalePhaseKnown = whalePhase?.Type == JTokenType.String,
                    WhalePhase = whalePhase?.Type == JTokenType.String ? (string)whalePhase : null,
                    BaitKnown = facts.BaitKnown,
                    BaitItem = facts.BaitItem, BaitCount = facts.BaitCount,
                    FishingXp = facts.FishingXp,
                };
                // Unknown sites/bait/fit suppress only unavailable hints, never invent proximity.
                if (g.Fishing.Phase.TryDraw(context, Time.realtimeSinceStartupAsDouble * 1000,
                    out var frame, out _) && frame.Admitted)
                {
                    foreach (var datum in frame.Data)
                    {
                        if (datum.Kind == "rect") Fill(new Rect((float)datum.Values[0], (float)datum.Values[1],
                            (float)datum.Values[2], (float)datum.Values[3]), Paint(datum.Color));
                        else if (datum.Kind == "text" && !string.IsNullOrEmpty(datum.Text))
                        {
                            label.normal.textColor = Paint(datum.Color);
                            float width = datum.Values.Count >= 3 ? (float)datum.Values[2] : 530;
                            float x = (float)datum.Values[0], y = (float)datum.Values[1];
                            GUI.Label(new Rect(x - width * .5f, y - 12, width, 28), datum.Text, label);
                        }
                    }
                }
            }
            if (card != null && Time.realtimeSinceStartupAsDouble < cardUntil)
            {
                string id = (string)card["id"];
                if (id != null && FishingCatalog.FishById.TryGetValue(id, out var fish))
                {
                    var area = new Rect(Screen.width * .5f - 225, Screen.height - 182, 450, 100);
                    Fill(area, new Color(.02f, .07f, .10f, .88f));
                    string message = fish.Name + ((bool?)card["first"] == true ? " · New" : "")
                        + "\n" + fish.Rarity + " · +" + card["xp"] + " Fishing XP"
                        + ((bool?)card["kept"] == true ? " · in your hold"
                            : (bool?)card["junk"] == true ? " · not worth keeping"
                            : card["tag"] != null ? " · ready to tag" : " · hold full");
                    GUI.Label(area, message, catchStyle);
                }
            }
            if (g.Fishing.OfferedTag.HasValue && g.Sector == "haven")
            {
                int tag = g.Fishing.OfferedTag.Value;
                var a = new Rect(Screen.width * .5f - 165, Screen.height - 74, 155, 34);
                var b = new Rect(Screen.width * .5f + 10, Screen.height - 74, 155, 34);
                if (GUI.Button(a, "TAG PEACHSKIP", button)) g.FishingRequest("fishTag", tag);
                if (GUI.Button(b, (bool?)g.Fishing.LastCatch?["kept"] == true ? "KEEP IN HOLD" : "LET IT GO", button))
                    g.FishingRequest("fishKeep", tag);
            }
            else if (g.Fishing.PocketTag.HasValue && g.Sector == "haven")
            {
                int tag = g.Fishing.PocketTag.Value;
                if (GUI.Button(new Rect(Screen.width * .5f - 94, Screen.height - 74, 188, 34), "MARK PEACHSKIP", button))
                    g.FishingRequest("fishMark", tag);
            }
        }
    }
}
