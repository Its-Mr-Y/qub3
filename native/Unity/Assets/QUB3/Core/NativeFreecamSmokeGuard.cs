using System;

namespace Qub3.Native
{
    // Development observer admission only; never used to authorize game commands.
    public static class NativeFreecamSmokeGuard
    {
        public static bool Admit(string[] args, string endpoint, bool sectors, bool hostStarted, bool priorAuth)
        {
            if (args == null || !sectors || !hostStarted || priorAuth) return false;
            int server = 0, sector = 0, observer = 0;
            string requested = null;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg == null) return false;
                if (arg == "--native-server")
                {
                    server++;
                    if (++i >= args.Length) return false;
                    requested = args[i];
                }
                else if (arg == "--native-sectors") sector++;
                else if (arg == "--native-freecam-smoke") observer++;
                else if (arg.StartsWith("--native-", StringComparison.Ordinal))
                    return false; // no other capability, passive observer, or smoke may own the host
            }
            if (server != 1 || sector != 1 || observer != 1) return false;
            // The host stores Uri.AbsoluteUri, which adds the root slash the argument may omit.
            requested = WithoutRootSlash(requested);
            if (requested != WithoutRootSlash(endpoint)) return false;
            const string prefix = "http://127.0.0.1:";
            if (requested == null || !requested.StartsWith(prefix, StringComparison.Ordinal)) return false;
            var port = requested.Substring(prefix.Length);
            if (port.Length < 4 || port.Length > 5) return false;
            foreach (char c in port) if (c < '0' || c > '9') return false;
            return int.TryParse(port, out int number) && number >= 1024 && number <= 65535
                && number != 18080;
        }

        static string WithoutRootSlash(string url) =>
            url != null && url.EndsWith("/", StringComparison.Ordinal) ? url.Substring(0, url.Length - 1) : url;

        public static bool Scope(int gen, int sessionGen, int mid, int editsMid, long epoch,
            long editsEpoch, int spawn, int ownGen, int ownMid, long ownEpoch, int ownSpawn,
            bool worldReady, bool editsReady, bool hidden, long seq, long ack)
            => gen == sessionGen && gen > 0 && mid >= 0 && spawn >= 0
                && worldReady && editsReady && mid == editsMid && epoch == editsEpoch
                && ownGen == gen && ownMid == mid && ownEpoch == epoch && ownSpawn == spawn
                && !hidden && seq > 0 && ack > 0 && ack <= seq;

        public static bool Neutral(Command c, bool engineOff, bool gearDown) =>
            c.Brake && c.EngineOff == engineOff && c.GearDown == gearDown
            && !c.Stop && !c.Boost && !c.FirePrimary && !c.FireSecondary
            && !c.FishingTool && !c.MiningTool && c.SkillMask == 0
            && c.Yaw == 0 && c.Pitch == 0 && c.Roll == 0 && c.Strafe == 0
            && c.Lift == 0 && c.Throttle == 0 && c.FireTimeMs == 0;

        // Both observations must belong to the current rendered frame AFTER the host's
        // Update (Pump, command assignment, fixed steps, and Draw). Never call Step here.
        public static bool DispatchedAfterStep(int hostFrame, int drawnFrame, int observedFrame,
            long beforeSeq, long afterSeq) => hostFrame == drawnFrame && drawnFrame == observedFrame
                && afterSeq > beforeSeq;
    }
}
