using System;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Reads the sector snapshot score tail the live client reads in onSnap:
    // row[16] kills, row[17] assists, row[18] deaths, row[20] caps (server.js sendSnap row builder).
    // Short rows, missing, non-numeric, negative or non-finite values read as zero. Display only.
    public static class SectorScoreTally
    {
        public readonly struct Tally
        {
            public readonly int Kills, Assists, Deaths, Captures;
            public Tally(int kills, int assists, int deaths, int captures)
            {
                Kills = kills; Assists = assists; Deaths = deaths; Captures = captures;
            }
        }

        public static Tally Read(JArray row)
        {
            return new Tally(Index(row, 16), Index(row, 17), Index(row, 18), Index(row, 20));
        }

        static int Index(JArray row, int index)
        {
            if (row == null || row.Count <= index) return 0;
            JToken token = row[index];
            if (token == null || (token.Type != JTokenType.Integer && token.Type != JTokenType.Float)) return 0;
            double value = (double)token;
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0) return 0;
            return value >= int.MaxValue ? int.MaxValue : (int)value;
        }
    }
}
