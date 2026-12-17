using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Read-only Hub Hangar IMGUI companion; StationUI alone sends existing equipLivery requests.
    // Renderer renders in LateUpdate, never from IMGUI or into gameplay cameras.
    public sealed class NativeLiveryShowroom : MonoBehaviour
    {
        public delegate bool ClickButton(string id, string caption, bool allowed, float width);
        readonly LiveryShowroomState state = new LiveryShowroomState();
        NativeLiveryPreview preview;
        string pilotLook;
        int shownFrame = -1;
        public string SelectedId => state.SelectedId;
        public string EquippedId => state.EquippedId;
        public bool PreviewVisible => preview && preview.PreviewTexture;

        void Awake() { preview = gameObject.AddComponent<NativeLiveryPreview>(); preview.enabled = false; }

        // Bind only accepted current Station facts; never reflect a button click as an equip acknowledgement.
        public void Draw(JObject sourceCatalog, Station station, JObject profile, JObject loadout,
            bool online, bool dockedAtHub, JArray acceptedTesterLiveries, string acceptedEquippedLivery,
            Action<string, bool> label,
            ClickButton click, Action<string> requestEquip, Func<string, string, float, bool> navigation = null)
        {
            if (station == null || label == null || click == null || requestEquip == null) return;
            if (!preview) preview = gameObject.AddComponent<NativeLiveryPreview>();
            pilotLook = station.PilotLook;
            preview.enabled = true;
            shownFrame = Time.frameCount;
            state.Refresh(station.Liveries, profile, acceptedTesterLiveries, acceptedEquippedLivery,
                loadout, online, dockedAtHub, station.PendingRequest || station.PendingTrade);
            label("Fleet liveries", true);
            label(state.HullCaption(sourceCatalog) + " — " + (state.Selected?.Name ?? "Saved hull finish"), false);
            var nav = navigation ?? ((id, caption, width) => click(id, caption, true, width));
            // Keep the 3D livery preview pinned at the top so selecting any tester or skill skin shows immediately.
            var rect = GUILayoutUtility.GetAspectRect(640f / 270f, GUILayout.MaxWidth(640));
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                if (preview.PreviewTexture)
                    GUI.DrawTexture(rect, preview.PreviewTexture, ScaleMode.ScaleToFit);
                else
                {
                    Color prev = GUI.color;
                    GUI.color = NativeUiTheme.PreviewBg;
                    GUI.DrawTexture(rect, Texture2D.whiteTexture);
                    GUI.color = prev;
                }
            }
            if (!string.IsNullOrEmpty(preview.PreviewError)) label(preview.PreviewError, false);
            label(state.Detail, false);
            GUILayout.BeginHorizontal();
            if (nav("livery:rotate", "Rotate preview", 160)) state.Rotate();
            GUILayout.Space(8);
            if (click("livery:apply", state.ApplyCaption, state.CanApply, 220)
                && state.TryApply(out string id)) requestEquip(id);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            int col = 0;
            foreach (var option in state.Options)
            {
                if (col == 0) GUILayout.BeginHorizontal();
                else GUILayout.Space(8);
                string cap = option.Id == state.SelectedId ? "▸ " + option.Caption : option.Caption;
                if (nav("livery:select:" + option.Id, cap, 285)) state.Select(option.Id);
                col++;
                if (col >= 2) { GUILayout.FlexibleSpace(); GUILayout.EndHorizontal(); col = 0; }
            }
            if (col > 0) { GUILayout.FlexibleSpace(); GUILayout.EndHorizontal(); }
        }

        void LateUpdate()
        {
            if (!preview) return;
            // OnGUI executes after LateUpdate in Unity's frame loop, so a draw call
            // in frame N keeps shownFrame == Time.frameCount - 1 at frame N + 1's LateUpdate.
            if (shownFrame < 0) { if (preview.enabled) Hide(); return; }
            if (Time.frameCount - shownFrame > 1) { Hide(); return; }
            preview.Show(state, pilotLook);
        }
        public void Hide()
        {
            state.Clear();
            if (preview) { preview.Hide(); preview.enabled = false; }
            shownFrame = -1;
        }
        void OnDisable() => Hide();
        void OnDestroy() => Hide();
    }
}
