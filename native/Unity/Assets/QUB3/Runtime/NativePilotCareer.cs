// GUI-only flight-deck card. The host supplies a validated accepted-profile
// snapshot; this class never reads session state or sends a command.
using System;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    public static class NativePilotCareer
    {
        public static void Draw(PilotCareerPresentation.Card card, Action<string, bool> label)
        {
            if (label == null) return;
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            Color original = GUI.color;
            try
            {
                GUI.color = new Color(60f / 255f, 240f / 255f, 1f); // #3cf0ff
                label(card.BadgeInitial + " · " + card.Tier, true);
                GUI.color = original;
                label(card.TeamRecord, false);
                Rect bar = GUILayoutUtility.GetRect(220, 7, GUILayout.ExpandWidth(true));
                if (Event.current.type == EventType.Repaint)
                {
                    GUI.color = new Color(38f / 255f, 22f / 255f, 66f / 255f); // #261642
                    GUI.DrawTexture(bar, Texture2D.whiteTexture);
                    var fill = bar;
                    fill.width = Mathf.Clamp01((float)card.ProgressPercent / 100) * bar.width;
                    GUI.color = new Color(1f, 77f / 255f, 184f / 255f); // #ff4db8
                    GUI.DrawTexture(fill, Texture2D.whiteTexture);
                }
                GUI.color = original;
                label(card.TopTier ? "Top tier" : card.NextGap + " to " + card.NextTier, false);
                label(card.SoloRecord, false);
                if (card.LoadoutKnown)
                {
                    label(card.Hull, true);
                    label(card.Weapon1 + " + " + card.Weapon2 + " · " + card.Shield, false);
                }
                else label("Current loadout unavailable until an accepted full profile is present", false);
            }
            finally
            {
                GUI.color = original;
                GUILayout.EndVertical();
            }
        }
    }
}
