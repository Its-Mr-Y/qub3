using UnityEngine;
namespace Qub3.UnityClient {
    // Compilation-only host font seam; actual NativeFonts remains read-only and Unity-owned.
    static class NativeFonts {
        internal enum Face { ChakraRegular, ChakraSemiBold, OxaniumExtraBold }
        internal static GUIStyle Apply(GUIStyle s, Face f) => s;
    }
}
