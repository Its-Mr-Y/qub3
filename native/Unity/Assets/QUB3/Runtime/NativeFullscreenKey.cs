using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // F11 flips the Settings > Video "Fullscreen window" row, through the panel's own toggle.
    // Attaches to NativeApp like NativeThreatHud.
    public sealed class NativeFullscreenKey : MonoBehaviour
    {
        NativeApp app;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null && host.GetComponent<NativeFullscreenKey>() == null)
                host.gameObject.AddComponent<NativeFullscreenKey>();
        }

        void Awake() { app = GetComponent<NativeApp>(); }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.f11Key.wasPressedThisFrame) return;
            var settings = app != null ? app.SettingsForSmoke : null;
            if (settings == null) return;

            settings.ToggleFullscreen();
        }
    }
}
