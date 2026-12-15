using System;
using System.IO;
using UnityEngine;

namespace Qub3.Native
{
    // Owns NativeSteam for the app: init (fail soft), per-frame callbacks, presence, status label.
    // Command line: --steam turns it on, --steam-app <id> replaces the default App ID, --no-steam wins over both.
    public sealed class NativeSteamHost : MonoBehaviour
    {
        public const string AppId = "480"; // Valve Spacewar test app until QUB3 has its own
        public Func<string> PresenceSource;
        NativeSteam steam;
        string shownStatus;
        float statusUntil;

        void Awake()
        {
            try
            {
                // Opt-in for the preview: a Steam ticket links the Steam ID to the pilot on the chosen server.
                var args = Environment.GetCommandLineArgs();
                if (Array.IndexOf(args, "--steam") < 0 || Array.IndexOf(args, "--no-steam") >= 0) return;
                if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) return;
                string dir = Path.GetDirectoryName(Application.dataPath.TrimEnd('/', '\\'));
                string appid = Path.Combine(dir, "steam_appid.txt");
                int i = Array.IndexOf(args, "--steam-app");
                bool custom = i >= 0 && i + 1 < args.Length && uint.TryParse(args[i + 1], out uint n) && n != 0;
                string app = custom ? args[i + 1] : AppId;
                // steam_api64 looks for steam_appid.txt in the working directory, which a shortcut may set elsewhere,
                // so also set the variable Steam itself sets for games it launches (never overriding Steam's own).
                if (custom || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamAppId")))
                    Environment.SetEnvironmentVariable("SteamAppId", app);
                try { if (custom || !File.Exists(appid)) File.WriteAllText(appid, app); } catch (Exception) { }
                var s = new NativeSteam();
                if (!s.TryInit()) { SteamHello.ClientUnavailable = true; Debug.Log("[steam] not available: " + s.Error); return; }
                steam = s;
                SteamHello.Provider = steam.TakeIdentity;
                SteamHello.Pending = () => s.TicketPending;
                Debug.Log("[steam] signed in as " + s.PersonaName);
            }
            catch (Exception e) { Debug.Log("[steam] disabled: " + e.Message); steam = null; }
        }

        void Update()
        {
            UpdateStatus();
            if (steam == null) return;
            steam.Pump();
            if (!steam.Available) { SteamHello.Provider = null; SteamHello.Pending = null; SetOverlay(false); return; }
            SetOverlay(steam.OverlayActive);
            steam.SetPresence(PresenceSource?.Invoke()); // ignores null and unchanged text
        }

        void UpdateStatus()
        {
            var line = SteamHello.LastStatus;
            if (line != shownStatus) { shownStatus = line; statusUntil = Time.unscaledTime + 8f; }
        }

        // Overlay-safe pause: online play continues, but sound mutes and the cursor is handed back to the overlay.
        bool overlayOn; CursorLockMode savedLock; bool savedVisible;
        void SetOverlay(bool on)
        {
            if (on == overlayOn) return;
            overlayOn = on;
            AudioListener.pause = on;
            if (on) { savedLock = Cursor.lockState; savedVisible = Cursor.visible; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            else { Cursor.lockState = savedLock; Cursor.visible = savedVisible; }
        }

        void OnGUI()
        {
            if (shownStatus == null || Time.unscaledTime > statusUntil) return;
            GUI.Label(new Rect(12, 8, 600, 24), shownStatus);
        }

        void OnDestroy()
        {
            if (overlayOn) SetOverlay(false);
            if (steam != null) { SteamHello.Provider = null; SteamHello.Pending = null; }
            SteamHello.ClientUnavailable = false;
            steam?.Shutdown();
            steam = null;
        }
    }
}
