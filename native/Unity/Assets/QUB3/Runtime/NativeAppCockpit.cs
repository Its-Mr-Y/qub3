using Qub3.Native;

namespace Qub3.UnityClient
{
    // Cockpit hooks kept out of NativeApp.cs: a partial class lets the cockpit read the live
    // binding table and tool-mode flags without touching the main file. Read-only accessors.
    public sealed partial class NativeApp
    {
        public bool CockpitMotionPaused => appPaused || !focused || IsOverlayOpen;

        // Browser cockpitReadouts key(): PAD.active ? padName(BP[a]) : keyName(BK[a]).
        public string CockpitKey(string action)
        {
            if (settings == null)
                return "—";
            var options = settings.Input;
            int index = options.Index(action);
            if (index < 0)
                return "—";
            return flightInput.PadActive
                ? SourceControlLabels.Pad(options.Pad(index))
                : SourceControlLabels.Key(options.Key(index));
        }

        // Browser G.tool: 0 weapons, 1 mining laser, 2 fishing rig, 3 fuel scoop.
        public int CockpitToolMode()
        {
            if (game == null)
                return 0;
            if (game.FishingRigFitted)
                return FishingToolMode ? 2 : 0;
            if (game.FuelScoopFitted)
                return nativeMiningRequested && toolMode ? 3 : 0;
            return nativeMiningRequested && toolMode ? 1 : 0;
        }
    }
}
