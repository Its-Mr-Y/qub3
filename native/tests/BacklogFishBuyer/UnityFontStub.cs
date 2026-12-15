using UnityEngine;
namespace Qub3.UnityClient {
    // Compilation-only seam; the installed NativeFonts and Unity assets remain read-only.
    static class NativeFonts {
        internal enum Face { ChakraRegular, ChakraSemiBold, OxaniumExtraBold }
        internal static GUIStyle Apply(GUIStyle style, Face face) => style;
    }
}
