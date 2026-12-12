using System;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    // Actual imported font checks, not a source-only or stub-based rendering assertion.
    public static class FontChecks
    {
        public static void Run()
        {
            foreach (NativeFonts.Face face in Enum.GetValues(typeof(NativeFonts.Face)))
            {
                Font font = NativeFonts.Get(face);
                if (!font || font == NativeFonts.Legacy)
                    throw new Exception("Missing imported original font " + face);
                string family = face.ToString().StartsWith("Chakra") ? "Chakra Petch" : "Oxanium";
                if (Array.IndexOf(font.fontNames, family) < 0)
                    throw new Exception(
                        "Wrong font family for " + face + ": " + string.Join(",", font.fontNames)
                    );
                const string sample = "HUB / THROTTLE 1.23";
                if (
                    NativeFonts.ForText(font, sample) != font
                    || NativeFonts.ForText(font, "Hub\nFlight\r\nDeck\t42") != font
                )
                    throw new Exception("Unexpected ASCII/multiline fallback " + face);
                font.RequestCharactersInTexture(sample, 100);
                if (!font.GetCharacterInfo('H', out var glyph, 100) || glyph.advance <= 0)
                    throw new Exception("No imported dynamic glyph " + face);
                if (NativeFonts.ForText(font, "\ud83d\ude80") != NativeFonts.Legacy)
                    throw new Exception("UTF16 fallback not selected " + face);
                var style = NativeFonts.Apply(
                    new GUIStyle(EditorGUIUtility.GetBuiltinSkin(EditorSkin.Inspector).label),
                    face
                );
                var alternate = NativeFonts.ForText(style, "\ud83d\ude80");
                if (
                    alternate == style
                    || alternate.font != NativeFonts.Legacy
                    || NativeFonts.ForText(style, "\ud83d\ude80") != alternate
                    || style.font != font
                )
                    throw new Exception(
                        "Fallback style cache mutated source or did not reuse clone"
                    );
                Debug.Log(
                    "Native imported font PASS "
                        + face
                        + " family="
                        + family
                        + " glyphAdvance100="
                        + glyph.advance
                );
            }
            VerifyLicense(
                "ChakraPetch-OFL.txt",
                "13831d02389d917d22fcfa6c79f98f8acbf61d230add0e73a4d4dc5f3bfb9e56"
            );
            VerifyLicense(
                "Oxanium-OFL.txt",
                "fe17c0f2581d71b4e1ea7e636e7f4877c29223e11bb1dd1a871e8c3f2a86336b"
            );
            Debug.Log("Native imported fonts and distribution licenses PASS");
        }

        static void VerifyLicense(string name, string expected)
        {
            string path = Path.Combine(Application.streamingAssetsPath, "FontLicenses", name);
            using (var sha = SHA256.Create())
                if (
                    BitConverter
                        .ToString(sha.ComputeHash(File.ReadAllBytes(path)))
                        .Replace("-", "")
                        .ToLowerInvariant() != expected
                )
                    throw new Exception("Missing/modified bundled font license " + name);
        }
    }
}
