using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser hud() Hub ring mark plus engineHUD() #landinghint. Advisory presentation only.
    public sealed partial class NativeHUD
    {
        GUIStyle dockStyle, dockBrakeStyle, landingStyle;

        void DrawDockGuidance(Game game, float scale, float w, float h)
        {
            if (!game.LocalAlive || !game.WorldPresentationCurrent || app.View == null
                || !app.View.FlightCamera) return;
            var s = game.Predictor.State;
            CockpitDockGuidance dock = null;
            if (game.Sector == "hub" && !s.Parked && !game.Docked)
            {
                bool cargo = false;
                if (game.Station.Profile?["cargo"] is JObject held && StationUI.Catalog?["VAULT_KEYS"] is JArray keys)
                    foreach (JToken k in keys)
                        if (k.Type == JTokenType.String && held[(string)k] is JToken n
                            && (n.Type == JTokenType.Integer || n.Type == JTokenType.Float) && (double)n > 0)
                        { cargo = true; break; }
                var p = s.Position;
                var v = s.Velocity;
                dock = CockpitDockGuidance.Compute(p.X, p.Y, p.Z, v.X, v.Y, v.Z, s.Rotation.X, s.Rotation.Z,
                    s.GearDown, s.EngineOff, s.Parked, cargo, s.GearDown,
                    app.CockpitKey("gear"), app.CockpitKey("brake"));
            }
            if (dock != null)
            {
                if (dockStyle == null)
                {
                    dockStyle = new GUIStyle(allyText);
                    dockBrakeStyle = new GUIStyle(allyText);
                    dockBrakeStyle.normal.textColor = Hex("#ffb85c");
                }
                bool brake = dock.Phase == "brake";
                Mark(app.View.Relative(new V3(dock.TargetX, dock.TargetY, dock.TargetZ)),
                    "HUB RING · " + dock.Distance + " m · " + dock.Action,
                    brake ? Hex("#ffb85c") : Ally, brake ? dockBrakeStyle : dockStyle,
                    app.View.FlightCamera, scale, w, h);
            }
            // Browser hides #landinghint in the cockpit; its screens carry the same readout.
            if (app.View.Cockpit) return;
            string hint = dock != null ? "HUB RING · " + dock.Speed + " m/s · " + dock.Hint
                : s.EngineOff && !s.Parked ? "Untargetable · " + app.CockpitKey("engine") + " to restart" : null;
            if (hint == null) return;
            if (landingStyle == null)
            {
                landingStyle = new GUIStyle(allyText) { alignment = TextAnchor.MiddleCenter, fontSize = 13 };
                landingStyle.normal.textColor = Hex("#f3ecff");
            }
            float width = Mathf.Min(w * .7f, TextWidth(hint, landingStyle) + 24);
            var box = new Rect((w - width) * .5f, h - 148 - 30, width, 30);
            Fill(box, new Color(16f / 255, 8f / 255, 32f / 255, .88f));
            Edges(box, new Color(255f / 255, 77f / 255, 184f / 255, .45f));
            Label(box, hint, landingStyle);
        }
    }
}
