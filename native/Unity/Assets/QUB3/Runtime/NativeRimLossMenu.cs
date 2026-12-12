using Newtonsoft.Json.Linq;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // Source menu's receipt only, based on the current accepted, same-pilot Core fact.
    // No dynamic key binding, grants, inventory mutation or client-side reconstruction.
    public sealed class NativeRimLossMenu
    {
        public const string Heading = "Last Black Rim loss";
        public const string DroppedLabel = "Dropped in wreck";
        public const string KeptLabel = "Returned with ship";
        public string Dropped { get; }
        public string Kept { get; }
        NativeRimLossMenu(string dropped, string kept) { Dropped = dropped; Kept = kept; }

        public static NativeRimLossMenu For(Game game, JObject catalog)
        {
            var loss = game?.CurrentRimLoss;
            if (loss == null || catalog == null) return null;
            string PostName(string key)
            {
                var named = catalog["NAMES2"]?[key];
                if (named?.Type == JTokenType.String && (string)named != "") return (string)named;
                var crafted = catalog["CRAFT"]?[key]?["name"];
                return crafted?.Type == JTokenType.String && (string)crafted != ""
                    ? (string)crafted : key;
            }
            return new NativeRimLossMenu(
                RimLossReceipt.List(loss.Dropped, PostName),
                RimLossReceipt.List(loss.Kept, PostName));
        }
    }
}
