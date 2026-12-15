// Only IMGUI compile shims for the account form's non-rendering unit tests.
// The production Unity source is linked verbatim; these are not shipped.
using System;
using System.Collections.Generic;
namespace UnityEngine
{
    public class RectOffset { public RectOffset(int a, int b, int c, int d) {} }
    public class GUIStyle
    {
        public int fontSize;
        public float fixedHeight;
        public bool wordWrap;
        public RectOffset margin, padding;
        public GUIStyle() {}
        public GUIStyle(GUIStyle other) {}
    }
    public static class GUI
    {
        public static bool enabled;
        public static GUISkin skin = new GUISkin();
    }
    public class GUISkin { public GUIStyle textField = new GUIStyle(), button = new GUIStyle(), label = new GUIStyle(); }
    public static class GUILayout
    {
        public static void BeginHorizontal() {}
        public static void EndHorizontal() {}
        public static string LastButton;
        public static bool Click;
        public static bool Button(string text, GUIStyle style)
        {
            LastButton = text;
            if (!Click) return false;
            Click = false;
            return true;
        }
        public static readonly List<string> Labels = new List<string>();
        public static void Label(string text, GUIStyle style) { Labels.Add(text); }
        public static void Space(float amount) {}
        public static bool Toggle(bool value, string text, GUIStyle style) => value;
        public static string TextField(string text, GUIStyle style) => text;
        public static string PasswordField(string text, char mask, GUIStyle style) => text;
    }
}
namespace Qub3.UnityClient
{
    public static class NativeFonts
    {
        public enum Face { ChakraRegular, ChakraSemiBold }
        public static UnityEngine.GUIStyle Apply(UnityEngine.GUIStyle style, Face face) => style;
        public static UnityEngine.GUIStyle ForText(UnityEngine.GUIStyle style, string text) => style;
    }
}
