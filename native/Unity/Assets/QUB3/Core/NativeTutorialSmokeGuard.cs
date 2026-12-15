#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Globalization;

namespace Qub3.Native
{
    // Disposable-local fixture admission and current own spawn identity only.
    // No authority, tutorial progress or production behavior is changed here.
    public static class NativeTutorialSmokeGuard
    {
        // Pure, testable pre-auth gate: exact opt-ins, one non-default literal loopback
        // endpoint, explicit disposable fixture account, and no competing smoke mode.
        public static bool Admit(string[] args, string endpoint, bool hostTutorial, bool hostRace,
            bool hostSalvage, bool hostMatches, bool hostSocial, bool hostMining, bool hostFishing,
            bool alreadyAuthenticated)
        {
            if (args == null || alreadyAuthenticated || !hostTutorial || !hostRace || !hostSalvage
                || !hostMatches || !hostSocial || !hostMining || !hostFishing) return false;
            int tutorial = 0, smoke = 0, server = 0, account = 0, xCount = 0, yCount = 0, fxCount = 0, fyCount = 0;
            string explicitServer = null;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg == null) return false;
                if (arg == "--native-server")
                {
                    server++;
                    if (++i >= args.Length) return false;
                    explicitServer = args[i];
                }
                else if (arg == "--native-tutorial") tutorial++;
                else if (arg == "--native-tutorial-smoke") smoke++;
                else if (arg == "--native-tutorial-smoke-account")
                {
                    account++;
                    if (++i >= args.Length || args[i] != "nativefixture") return false;
                }
                else if (arg == "--native-tutorial-smoke-start-x" || arg == "--native-tutorial-smoke-start-y"
                    || arg == "--native-tutorial-smoke-finish-x" || arg == "--native-tutorial-smoke-finish-y")
                {
                    if (arg == "--native-tutorial-smoke-start-x") xCount++;
                    else if (arg == "--native-tutorial-smoke-start-y") yCount++;
                    else if (arg == "--native-tutorial-smoke-finish-x") fxCount++; else fyCount++;
                    if (++i >= args.Length || !float.TryParse(args[i], NumberStyles.Float,
                        CultureInfo.InvariantCulture, out float v) || float.IsNaN(v) || v <= 0 || v >= 1) return false;
                }
                else if (arg.StartsWith("--native-", StringComparison.Ordinal)) return false;
            }
            if (tutorial != 1 || smoke != 1 || server != 1 || account != 1
                || xCount > 1 || yCount > 1 || xCount != yCount
                || fxCount > 1 || fyCount > 1 || fxCount != fyCount) return false;
            // The host stores Uri.AbsoluteUri, which adds the root slash the argument may omit.
            explicitServer = WithoutRootSlash(explicitServer);
            if (explicitServer != WithoutRootSlash(endpoint)) return false;
            const string prefix = "http://127.0.0.1:";
            if (explicitServer == null || !explicitServer.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string digits = explicitServer.Substring(prefix.Length);
            if (digits.Length < 4 || digits.Length > 5) return false;
            foreach (char c in digits) if (c < '0' || c > '9') return false;
            return int.TryParse(digits, out int port) && port >= 1024 && port <= 65535 && port != 18080;
        }

        static string WithoutRootSlash(string url) =>
            url != null && url.EndsWith("/", StringComparison.Ordinal) ? url.Substring(0, url.Length - 1) : url;

        public static bool ExactScope(int generation, int sessionGeneration, int mid, int editsMid,
            long epoch, long editsEpoch, int spawn, int selfGeneration, int selfMid,
            long selfEpoch, int selfSpawn, bool editsReady, bool selfHidden)
            => generation == sessionGeneration && mid >= 0 && spawn >= 0 && editsReady
                && editsMid == mid && editsEpoch == epoch && selfGeneration == generation
                && selfMid == mid && selfEpoch == epoch && selfSpawn == spawn && !selfHidden;

    }
}
#endif
