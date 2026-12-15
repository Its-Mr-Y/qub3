using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Original _partB.js showResults + _partC.js again/data-go dispatch.
    // Only constructs original wire requests from an already accepted end receipt.
    public static class MatchResultActions
    {
        public static string AgainLabel(CompetitiveMatchState.Result result)
        {
            if (result == null) return null;
            if (result.Mode == "duel") return "RETURN TO HUB";
            if (result.Trial != null) return "TRY AGAIN";
            if (result.Practice && !result.Skirmish) return "PRACTICE AGAIN";
            return "QUEUE AGAIN";
        }

        // Native 1.9–1.12 server allows() deliberately omits trial (1.13 ship-trial admits it). The
        // browser sends it, but the native UI must not promise replay or emit a
        // wire the negotiated server rejects. No server/protocol change here.
        public static bool NativePermitted(IReadOnlyList<JObject> requests, bool trialAdmitted = false)
        {
            if (requests == null) return false;
            foreach (var request in requests)
                if ((string)request["t"] == "trial" && !trialAdmitted) return false;
            return true;
        }

        public static IReadOnlyList<JObject> Requests(CompetitiveMatchState.Result result, bool again, string selectedMode)
        {
            if (result == null) return null;
            var hub = new JObject { ["t"] = "sector", ["s"] = "hub" };
            if (!again) return new[] { hub };
            if (result.Mode == "duel")
                // toMenu()->goHub() then the original explicit sector request.
                return new[] { hub, new JObject { ["t"] = "sector" } };
            if (result.Trial != null)
            {
                // Exact original server trial hulls; an unknown received token is
                // not an excuse to queue a different activity or guess a hull.
                if (result.Trial != "fighter" && result.Trial != "interceptor" && result.Trial != "frigate") return null;
                return new[] { new JObject { ["t"] = "trial", ["hull"] = result.Trial } };
            }
            if (result.Mode == "solo") return new[] { new JObject { ["t"] = "queue", ["mode"] = "solo" } };
            if (result.Practice && !result.Skirmish)
                return new[] { new JObject { ["t"] = "practice", ["mode"] = result.Mode } };
            // Browser uses me.set.mode, not the result's mode, for ranked/skirmish.
            if (selectedMode != "tdm" && selectedMode != "dom" && selectedMode != "any") return null;
            return new[] { new JObject { ["t"] = "queue", ["mode"] = selectedMode }, hub };
        }
    }
}
