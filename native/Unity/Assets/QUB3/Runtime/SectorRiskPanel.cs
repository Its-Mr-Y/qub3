using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Pure presentation/decision state. The only effectful seam is an explicit, current-warning callback.
    // No inventory/profile is read or changed here; cargo and value are the Node rimwarn payload.
    public sealed class SectorRiskDecision
    {
        public const string AcceptId = "rim.accept", DeclineId = "rim.decline";
        public const string Heading = "BLACK RIM · OPEN PVP · ANY PILOT CAN SHOOT YOU";
        public const string Safety = "You return to the Hub with your fitted modules. Your vault is safe.";
        public const string SourceHint = "Press Enter to start the jump · fly out of the gate to cancel";
        public const double GateRadius = 42, DisplayRadius = GateRadius + 25;
        public bool Open { get; private set; }
        public bool CanAccept { get; private set; }
        public string FocusedId { get; private set; } = DeclineId;
        public string Destination => "Black Rim";
        public string CargoLine { get; private set; } = "Cargo: empty";
        public string LossLine { get; private set; } = "";
        object lifetime;
        World world;
        int generation = -1, mid = -1, spawn = -1, gate = -1, dismissedGate = -1;
        JObject current, snapshot, retired;
        Func<JObject, bool> confirm;

        public void Reset()
        {
            if (current != null)
                retired = current;
            Open = CanAccept = false;
            current = snapshot = null;
            confirm = null;
            gate = dismissedGate = -1;
            FocusedId = DeclineId;
        }

        static bool Number(JToken t, out double n)
        {
            n = 0;
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float))
                return false;
            n = (double)t;
            return !double.IsNaN(n) && !double.IsInfinity(n) && n >= 0;
        }

        static bool ValidWarning(JObject warning)
        {
            if (warning?["to"]?.Type != JTokenType.String || (string)warning["to"] != "rim" || !(warning["cargo"] is JObject cargo)
                || !Number(warning["v"], out double value) || value != Math.Floor(value))
                return false;
            foreach (var item in cargo.Properties())
                if (!Number(item.Value, out double quantity) || quantity != Math.Floor(quantity))
                    return false;
            return true;
        }

        // Call after pumping authoritative Core state, including on disconnect/loading frames.
        public void Sync(object identity, int socketGeneration, World readyWorld, int shipSpawn,
            bool eligible, V3 position, JObject warning, Func<JObject, bool> confirmCurrent,
            Func<string, string> itemName = null)
        {
            if (!ReferenceEquals(identity, lifetime) || generation != socketGeneration
                || !ReferenceEquals(world, readyWorld) || mid != (readyWorld?.Mid ?? -1)
                || spawn != shipSpawn)
            {
                Reset();
                lifetime = identity;
                generation = socketGeneration;
                world = readyWorld;
                mid = readyWorld?.Mid ?? -1;
                spawn = shipSpawn;
            }
            if (!eligible || readyWorld?.Ready != true)
            {
                Reset();
                return;
            }
            int visibleGate = -1, activeGate = -1;
            double best = DisplayRadius;
            for (int i = 0; i < readyWorld.Gates.Count; i++)
            {
                var entry = readyWorld.Gates[i];
                if (!(entry?["p"] is JArray p) || p.Count != 3)
                    continue;
                double distance = (position - FlightState.Vector(p)).Length;
                // Match sectorStep's first gate in trigger range, not the visual ring radius.
                if (distance <= GateRadius && activeGate < 0)
                    activeGate = i;
                if ((string)entry["to"] == "rim" && distance <= best)
                {
                    visibleGate = i;
                    best = distance;
                }
            }
            if (dismissedGate >= 0 && activeGate != dismissedGate)
            {
                retired = current;
                dismissedGate = -1;
                Open = CanAccept = false;
                current = snapshot = null;
            }
            if (visibleGate < 0 || (activeGate >= 0 && activeGate != visibleGate))
            {
                if (current != null)
                    retired = current;
                Open = CanAccept = false;
                current = snapshot = null;
                gate = -1;
                return;
            }
            if (!ValidWarning(warning) || ReferenceEquals(warning, retired))
            {
                if (current != null)
                    retired = current;
                current = snapshot = null;
                Open = CanAccept = false;
                FocusedId = DeclineId;
                return;
            }
            if (gate != visibleGate)
                FocusedId = DeclineId;
            gate = visibleGate;
            if (!ReferenceEquals(current, warning) || !JToken.DeepEquals(snapshot, warning))
            {
                snapshot = (JObject)warning.DeepClone();
                var entries = new List<string>();
                foreach (var item in ((JObject)snapshot["cargo"]).Properties())
                    entries.Add(item.Value.ToString() + " " + (itemName?.Invoke(item.Name) ?? item.Name));
                CargoLine = entries.Count > 0 ? "Cargo: " + string.Join(", ", entries) : "Cargo: empty";
                LossLine = "If destroyed, you drop the entire hold (about "
                    + ((double)snapshot["v"]).ToString("0", CultureInfo.InvariantCulture) + " cr).";
            }
            current = warning;
            confirm = confirmCurrent;
            Open = dismissedGate != gate;
            CanAccept = Open && activeGate == gate && confirm != null;
        }

        public void FocusDecline() => FocusedId = DeclineId;

        public void MoveFocus()
        {
            if (Open)
                FocusedId = FocusedId == DeclineId ? AcceptId : DeclineId;
        }

        // Shared by mouse, native input, and the opt-in development smoke seam.
        public bool Activate(string id)
        {
            if (!Open)
                return false;
            if (id == DeclineId)
            {
                dismissedGate = gate;
                retired = current;
                Open = CanAccept = false;
                return true; // Deliberately no request, leave, cargo edit, or gate grant.
            }
            if (id != AcceptId || !CanAccept || !JToken.DeepEquals(current, snapshot))
                return false;
            if (!confirm(current))
                return false;
            dismissedGate = gate;
            retired = current;
            Open = CanAccept = false;
            return true;
        }
    }

    // NativeApp owns ordering: Sync after Pump, HandleInput before flight/menu reads. No Update race.
    public sealed class SectorRiskPanel : MonoBehaviour
    {
        readonly SectorRiskDecision decision = new SectorRiskDecision();
        Game game;
        bool supported, smokeMode;
        JObject warning;
        Func<JObject, bool> confirm;
        Func<string, string> itemName;
        int handledFrame = -1, openedFrame = -1, themeRevision = -1;
        Vector2 scroll;
        GUIStyle heading, text, button;
        public bool Open => decision.Open;
        // Closing A/B/Escape must not leak into flight/menu during the same frame.
        public bool OwnsInput => decision.Open || handledFrame == Time.frameCount;
        public string FocusedId => decision.FocusedId;
        public string CargoLine => decision.CargoLine;
        public string LossLine => decision.LossLine;

        public void Sync(Game currentGame, JObject currentWarning, bool sectorTravelSupported,
            Func<JObject, bool> confirmCurrentWarning, Func<string, string> cargoItemName = null)
        {
            game = currentGame;
            warning = currentWarning;
            supported = sectorTravelSupported;
            confirm = confirmCurrentWarning;
            itemName = cargoItemName;
            Refresh();
        }

        void Refresh()
        {
            bool wasOpen = decision.Open;
            decision.Sync(game, game?.Generation ?? -1, game?.World, game?.Predictor.Spawn ?? -1,
                supported && game != null && game.Playing && !game.Fatal && game.Session.Connected
                    && game.Generation == game.Session.Generation && game.Hp > 0,
                game?.Predictor.State.Position ?? new V3(), warning, confirm, itemName);
            if (!wasOpen && decision.Open)
            {
                openedFrame = Time.frameCount;
                scroll = Vector2.zero;
            }
        }

        public void Reset()
        {
            decision.Reset();
            game = null;
            warning = null;
            confirm = null;
            handledFrame = Time.frameCount;
        }

        bool Activate(string id)
        {
            Refresh(); // Recheck generation/world/gate/liveness even if OnGUI runs after Update.
            if (!decision.Open || (!Application.isFocused && !smokeMode))
                return false;
            bool result = decision.Activate(id);
            if (result)
                handledFrame = Time.frameCount;
            return result;
        }

        public void HandleInput(bool developmentSmoke = false)
        {
            smokeMode = developmentSmoke;
            if (!Open || (!Application.isFocused && !smokeMode))
                return;
            // Do not turn a held/just-pressed flight action into acceptance on the warning's arrival.
            if (openedFrame == Time.frameCount)
                return;
            var k = Keyboard.current;
            var pad = Gamepad.current;
            if ((k?.escapeKey.wasPressedThisFrame ?? false) || (pad?.buttonEast.wasPressedThisFrame ?? false))
            {
                Activate(SectorRiskDecision.DeclineId);
                return;
            }
            if ((k?.tabKey.wasPressedThisFrame ?? false)
                || (k?.leftArrowKey.wasPressedThisFrame ?? false) || (k?.rightArrowKey.wasPressedThisFrame ?? false)
                || (k?.upArrowKey.wasPressedThisFrame ?? false) || (k?.downArrowKey.wasPressedThisFrame ?? false)
                || (pad?.dpad.left.wasPressedThisFrame ?? false) || (pad?.dpad.right.wasPressedThisFrame ?? false)
                || (pad?.dpad.up.wasPressedThisFrame ?? false) || (pad?.dpad.down.wasPressedThisFrame ?? false))
                decision.MoveFocus();
            if ((k?.enterKey.wasPressedThisFrame ?? false) || (k?.numpadEnterKey.wasPressedThisFrame ?? false))
                Activate(SectorRiskDecision.AcceptId); // Original rimok Enter binding.
            else if ((k?.spaceKey.wasPressedThisFrame ?? false) || (pad?.buttonSouth.wasPressedThisFrame ?? false))
                Activate(decision.FocusedId);
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public bool ActivateForSmoke(string id) => Activate(id);
#endif
        void OnDisable() => Reset();
        void OnApplicationFocus(bool focus)
        {
            if (!focus)
                decision.FocusDecline(); // No acceptance or network operation on focus loss.
        }

        static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        static void Outline(Rect rect, Color color, float thickness)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, thickness), color);
            Fill(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            Fill(new Rect(rect.x, rect.y, thickness, rect.height), color);
            Fill(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

        static GUIStyle SyncStyle(GUIStyle baseStyle, string value, Color? textColor = null, float? fixedHeight = null)
        {
            GUIStyle resolved = NativeFonts.ForText(baseStyle, value);
            if (resolved != baseStyle)
            {
                resolved.fontSize = baseStyle.fontSize;
                if (fixedHeight.HasValue)
                    resolved.fixedHeight = fixedHeight.Value;
            }
            if (textColor.HasValue)
                resolved.normal.textColor = textColor.Value;
            return resolved;
        }

        // Same scale rule as NativeHUD.HudScale on dev/claude-h-fishhud-20261213 (not on this branch yet).
        void OnGUI()
        {
            Refresh();
            if (!Open)
                return;
            GUISkin previousSkin = GUI.skin;
            int oldDepth = GUI.depth;
            GUI.skin = NativeMenuSkin.Skin;
            try
            {
                float s = NativeHUD.HudScale;
                bool themeDirty = themeRevision != NativeUiTheme.Revision;
                if (heading == null || themeDirty)
                {
                    heading = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false, alignment = TextAnchor.MiddleCenter, font = NativeFonts.Get(NativeFonts.Face.ChakraSemiBold) };
                    heading.normal.textColor = NativeUiTheme.Danger;
                    text = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false, alignment = TextAnchor.MiddleCenter, font = NativeFonts.Get(NativeFonts.Face.ChakraRegular) };
                    text.normal.textColor = NativeUiTheme.Ink;
                }
                if (button == null || button.normal.background == null || themeDirty)
                {
                    button = new GUIStyle(NativeMenuSkin.Button(false))
                    {
                        wordWrap = false,
                        richText = false,
                        alignment = TextAnchor.MiddleCenter
                    };
                }
                themeRevision = NativeUiTheme.Revision;
                heading.fontSize = Mathf.RoundToInt(18 * s);
                text.fontSize = Mathf.RoundToInt(13 * s);
                button.fontSize = Mathf.RoundToInt(14 * s);
                button.fixedHeight = Mathf.RoundToInt(36 * s);

                Color bodyColor = NativeUiTheme.Ink;
                GUIStyle headingStyle = SyncStyle(heading, SectorRiskDecision.Heading);
                string destinationLine = "Destination: " + decision.Destination;
                GUIStyle destinationStyle = SyncStyle(text, destinationLine, bodyColor);
                GUIStyle cargoStyle = SyncStyle(text, decision.CargoLine, bodyColor);
                const string controlsHint = "Tab / arrows / D-pad: focus · Space / A: choose · Esc / B: decline";

                GUI.depth = -100;
                // Original browser Black Rim warning: width 600, top = 20% of height - 34.
                float width = Mathf.Min(600 * s, Screen.width - 32 * s);
                float top = Screen.height * 0.2f - 34 * s;
                float padX = 16 * s;
                float padY = 14 * s;
                float innerW = Mathf.Max(120 * s, width - padX * 2f);
                float headingH = Mathf.Max(24 * s, headingStyle.CalcHeight(new GUIContent(SectorRiskDecision.Heading), innerW));
                float cargoH = Mathf.Max(20 * s, cargoStyle.CalcHeight(new GUIContent(decision.CargoLine), innerW));
                float extraH = Mathf.Max(0f, headingH - 24 * s) + Mathf.Max(0f, cargoH - 22 * s);
                float baseHeight = 244 * s;
                float maxHeight = Mathf.Max(160 * s, Mathf.Min(340 * s, Screen.height - top - 16 * s));
                float height = Mathf.Clamp(baseHeight + extraH, Mathf.Min(baseHeight, maxHeight), maxHeight);
                var area = new Rect((Screen.width - width) / 2, top, width, height);
                var inner = new Rect(area.x + padX, area.y + padY, Mathf.Max(1f, area.width - padX * 2f), Mathf.Max(1f, area.height - padY * 2f));
                Fill(area, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0xf2 / 255f));
                Color edge = NativeUiTheme.Danger;
                Outline(area, edge, 1.5f * s);
                GUILayout.BeginArea(inner);
                GUILayout.Label(SectorRiskDecision.Heading, headingStyle, GUILayout.MinHeight(24 * s));
                GUILayout.Label(destinationLine, destinationStyle, GUILayout.MinHeight(20 * s));
                scroll = GUILayout.BeginScrollView(scroll);
                GUILayout.Label(decision.CargoLine, SyncStyle(text, decision.CargoLine, bodyColor), GUILayout.MinHeight(20 * s));
                GUILayout.Label(decision.LossLine, SyncStyle(text, decision.LossLine, bodyColor), GUILayout.MinHeight(20 * s));
                GUILayout.Label(SectorRiskDecision.Safety, SyncStyle(text, SectorRiskDecision.Safety, bodyColor), GUILayout.MinHeight(20 * s));
                GUILayout.Label(SectorRiskDecision.SourceHint, SyncStyle(text, SectorRiskDecision.SourceHint, bodyColor), GUILayout.MinHeight(20 * s));
                GUILayout.EndScrollView();
                // Hint line is white in the browser warning.
                GUIStyle hintStyle = SyncStyle(text, controlsHint, NativeUiTheme.Ink);
                GUILayout.Label(controlsHint, hintStyle, GUILayout.MinHeight(20 * s));
                GUILayout.BeginHorizontal();
                bool previous = GUI.enabled;
                GUI.enabled = previous && (Application.isFocused || smokeMode) && openedFrame != Time.frameCount;
                string declineLabel = (FocusedId == SectorRiskDecision.DeclineId ? "▶ " : "") + "Decline · stay here";
                GUIStyle declineStyle = SyncStyle(button, declineLabel, null, button.fixedHeight);
                if (GUILayout.Button(declineLabel, declineStyle))
                    Activate(SectorRiskDecision.DeclineId);
                Rect declineRect = GUILayoutUtility.GetLastRect();
                GUILayout.Space(10 * s);
                GUI.enabled = GUI.enabled && decision.CanAccept;
                string acceptLabel = (FocusedId == SectorRiskDecision.AcceptId ? "▶ " : "") + "Accept · start the jump";
                GUIStyle acceptStyle = SyncStyle(button, acceptLabel, null, button.fixedHeight);
                if (GUILayout.Button(acceptLabel, acceptStyle))
                    Activate(SectorRiskDecision.AcceptId);
                Rect acceptRect = GUILayoutUtility.GetLastRect();
                GUI.enabled = previous;
                GUILayout.EndHorizontal();
                if (Event.current.type == EventType.Repaint)
                {
                    bool acceptFocused = FocusedId == SectorRiskDecision.AcceptId;
                    Rect focusRect = acceptFocused ? acceptRect : declineRect;
                    Color focusColor = acceptFocused ? edge : NativeUiTheme.Accent;
                    Outline(focusRect, focusColor, Mathf.Max(1.5f, 1.5f * s));
                }
                GUILayout.EndArea();
            }
            finally
            {
                GUI.depth = oldDepth;
                GUI.skin = previousSkin;
            }
        }
    }
}
