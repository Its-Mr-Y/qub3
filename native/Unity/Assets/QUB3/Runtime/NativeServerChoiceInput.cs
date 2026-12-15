using System;
using Qub3.Native;

namespace Qub3.UnityClient
{
    /// <summary>Engine-free edge/consume/focus logic for the first-run server chooser.</summary>
    public sealed class NativeServerChoiceInput
    {
        public const string FieldName = "qub3-server-field";
        public const string ConfirmName = "qub3-server-confirm";

        int lastConfirmFrame = int.MinValue;
        int consumedFrame = int.MinValue;
        public int Focus; // 0 = address field, 1 = confirm button
        public bool FocusDirty;

        public string FocusName => Focus == 0 ? FieldName : ConfirmName;

        /// <summary>Same validation as the mouse button. Never accepts empty/insecure/invalid.</summary>
        public static bool TryResolve(string draft, out string endpoint)
        {
            endpoint = null;
            if (string.IsNullOrWhiteSpace(draft)) return false;
            if (!Uri.TryCreate(draft.Trim(), UriKind.Absolute, out var root)) return false;
            if (!ServerEndpoint.Allowed(root)) return false;
            endpoint = root.AbsoluteUri;
            return true;
        }

        /// <summary>True once per frame at most, on an Enter / gamepad South edge while the chooser is shown.</summary>
        public bool PollConfirm(int frame, bool chooserShown, bool busy, bool settingsOpen, bool enterEdge, bool southEdge)
        {
            if (!chooserShown || busy || settingsOpen || !(enterEdge || southEdge)) return false;
            if (lastConfirmFrame == frame) return false; // repeated OnGUI/focus change in same frame
            lastConfirmFrame = frame;
            consumedFrame = frame;
            return true;
        }

        /// <summary>Sign-in must ignore the edge on a frame where the chooser consumed it.</summary>
        public bool Consumed(int frame) => consumedFrame == frame;

        /// <summary>Gamepad dpad / stick navigation between field and confirm.</summary>
        public void Navigate(bool up, bool down)
        {
            int next = down ? 1 : up ? 0 : Focus;
            if (next != Focus) { Focus = next; FocusDirty = true; }
        }

        public bool TakeFocusRequest()
        {
            var d = FocusDirty; FocusDirty = false; return d;
        }
    }
}
