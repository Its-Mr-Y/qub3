using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // No network operation or countdown clock. Uses only accepted Core presentation state.
    public sealed class NativeDeathOverlay
    {
        GUIStyle heading,
            text,
            small,
            button;

        public void Draw(DeathPresentation death, bool menuOpen, double now, System.Action openMenu, bool sourceCenterDrawn = false)
        {
            if (death == null || !death.HasShip)
                return;
            if (heading == null)
            {
                heading = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 32,
                    alignment = TextAnchor.MiddleCenter,
                    font = NativeFonts.Get(NativeFonts.Face.OxaniumExtraBold),
                };
                heading.normal.textColor = new Color(1, .42f, .31f);
                text = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 18,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = true,
                    font = NativeFonts.Get(NativeFonts.Face.ChakraRegular),
                };
                text.normal.textColor = Color.white;
                small = new GUIStyle(text) { fontSize = 14 };
                small.normal.textColor = new Color(.68f, .77f, .80f);
                button = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 16,
                    fixedHeight = 36,
                    font = NativeFonts.Get(NativeFonts.Face.ChakraSemiBold),
                };
            }
            int depth = GUI.depth;
            GUI.depth = -90;
            // Browser feed contains both own and other kills and ghost departures; capped to five / seven seconds.
            float top = 76;
            if (!menuOpen)
                foreach (var item in death.Feed)
                {
                    GUI.Label(
                        new Rect(24, top, Mathf.Min(570, Screen.width - 48), 28),
                        item.Text,
                        small
                    );
                    top += 28;
                }
            if (death.WasDamaged(now) && !menuOpen)
            {
                Color previous = GUI.color;
                GUI.color = new Color(1f, .25f, .18f, .35f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, 9), Texture2D.whiteTexture);
                GUI.DrawTexture(
                    new Rect(0, Screen.height - 9, Screen.width, 9),
                    Texture2D.whiteTexture
                );
                GUI.color = previous;
            }
            if (death.Show && !menuOpen && !sourceCenterDrawn)
            {
                float width = Mathf.Min(480, Screen.width - 32),
                    x = (Screen.width - width) / 2f;
                float y = Mathf.Max(12, Screen.height * .5f - 98);
                Color saved = GUI.color;
                GUI.color = new Color(.025f, .06f, .085f, .94f);
                GUI.DrawTexture(new Rect(x, y, width, 214), Texture2D.whiteTexture);
                GUI.color = saved;
                GUI.Label(
                    new Rect(x + 12, y + 12, width - 24, 42),
                    death.Cause != null ? "Swallowed" : DeathPresentation.Heading,
                    heading
                );
                GUI.Label(new Rect(x + 12, y + 56, width - 24, 32), death.Detail, text);
                if (death.Cause != null)
                    GUI.Label(new Rect(x + 12, y + 88, width - 24, 25), death.Cause, small);
                GUI.Label(
                    new Rect(x + 12, y + 115, width - 24, 42),
                    DeathPresentation.Unavailable,
                    small
                );
                if (
                    GUI.Button(
                        new Rect(x + 90, y + 163, width - 180, 36),
                        "FLIGHT MENU · ESC / START",
                        button
                    )
                )
                    openMenu();
            }
            GUI.depth = depth;
        }
    }
}
