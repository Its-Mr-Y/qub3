// Read-only browser flight-deck career policy. Only an accepted profile revision
// may enter; this never predicts match ratings, credits, wins or equipment.
using System;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    public static class PilotCareerPresentation
    {
        public readonly struct Card
        {
            public readonly int Revision, Rating, Wins, Losses, Draws;
            public readonly long Credits;
            public readonly int SoloRating, SoloWins, SoloLosses, SoloDraws;
            public readonly int TierStart, NextRating;
            public readonly bool TopTier, LoadoutKnown;
            public readonly double ProgressPercent;
            public readonly string Tier, NextTier, Color, BadgeInitial, Hull, Weapon1, Weapon2, Shield;
            public Card(int revision, int rating, int wins, int losses, int draws, long credits,
                int soloRating, int soloWins, int soloLosses, int soloDraws, int tierStart,
                int nextRating, bool topTier, double progressPercent, string tier,
                string nextTier, string color, string hull, string weapon1, string weapon2, string shield)
            {
                Revision = revision; Rating = rating; Wins = wins; Losses = losses;
                Draws = draws; Credits = credits; SoloRating = soloRating; SoloWins = soloWins;
                SoloLosses = soloLosses; SoloDraws = soloDraws; TierStart = tierStart;
                NextRating = nextRating; TopTier = topTier; ProgressPercent = progressPercent;
                Tier = tier; NextTier = nextTier; Color = color; BadgeInitial = tier.Substring(0, 1);
                Hull = hull; Weapon1 = weapon1; Weapon2 = weapon2; Shield = shield;
                LoadoutKnown = hull != null && weapon1 != null && weapon2 != null && shield != null;
            }
            public int NextGap => TopTier ? 0 : NextRating - Rating;
            public string TeamRecord => Rating.ToString(CultureInfo.InvariantCulture) + " rating · "
                + Wins + "W " + Losses + "L" + (Draws != 0 ? " " + Draws + "D" : "")
                + " · " + Credits + " cr";
            public string SoloRecord => SoloRating.ToString(CultureInfo.InvariantCulture)
                + " 1v1 rating · " + SoloWins + "W " + SoloLosses + "L " + SoloDraws
                + "D · separate from team rating";
        }
        static readonly int[] thresholds = { 0, 1100, 1300, 1500, 1700 };
        static readonly string[] names = { "Bronze", "Silver", "Gold", "Diamond", "Qubite" };
        static readonly string[] colors = { "#c08a55", "#b9c4ce", "#e8c45c", "#93b9ff", "#b48cff" };

        static bool Int(JToken token, out int number)
        {
            number = 0;
            return token?.Type == JTokenType.Integer && int.TryParse(token.ToString(),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
        }
        static bool Nonnegative(JToken token, out int number) => Int(token, out number) && number >= 0;
        static bool Credits(JToken token, out long value)
        {
            value = 0;
            return token?.Type == JTokenType.Integer && long.TryParse(token.ToString(),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                && value >= 0 && value <= 9007199254740991L; // source JS safe integer
        }
        static string Named(JObject catalog, string category, JToken key)
        {
            if (key?.Type != JTokenType.String || !(catalog?[category] is JObject entries)) return null;
            var item = entries[(string)key];
            return item?["name"]?.Type == JTokenType.String ? (string)item["name"] : null;
        }
        public static bool TryBuild(JObject acceptedProfile, JObject catalog, int revision, out Card card)
        {
            card = default;
            if (revision < 0 || acceptedProfile == null ||
                !Int(acceptedProfile["rating"], out int rating)
                || !Nonnegative(acceptedProfile["w"], out int wins)
                || !Nonnegative(acceptedProfile["l"], out int losses)
                || !Nonnegative(acceptedProfile["d"], out int draws)
                || !Credits(acceptedProfile["credits"], out long credits)) return false;
            int sr = 1000, sw = 0, sl = 0, sd = 0;
            // Source lobbyStatus substitutes a default only when the ENTIRE solo object is absent.
            JToken solo = acceptedProfile["solo"];
            if (solo != null && solo.Type != JTokenType.Null)
            {
                if (!(solo is JObject record) || !Int(record["rating"], out sr)
                    || !Nonnegative(record["w"], out sw)
                    || !Nonnegative(record["l"], out sl)
                    || !Nonnegative(record["d"], out sd)) return false;
            }
            int current = 0;
            for (int i = 1; i < thresholds.Length; i++) if (rating >= thresholds[i]) current = i;
            bool top = current == thresholds.Length - 1;
            int nextIndex = rating < thresholds[0] ? 0 : current + 1;
            int next = top ? 0 : thresholds[nextIndex];
            double progress = top ? 100 : rating < thresholds[0] ? double.NegativeInfinity
                : (double)(rating - thresholds[current]) / (next - thresholds[current]) * 100;
            var lo = acceptedProfile["lo"] as JObject;
            card = new Card(revision, rating, wins, losses, draws, credits, sr, sw, sl, sd,
                thresholds[current], next, top, progress, names[current], top ? null : names[nextIndex],
                colors[current], Named(catalog, "HULLS", lo?["hull"]),
                Named(catalog, "WEAPONS", lo?["wep"]), Named(catalog, "WEAPONS", lo?["wep2"]),
                Named(catalog, "SHIELDS", lo?["shd"]));
            return true;
        }
    }
}
