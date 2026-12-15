using System;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Accepted m.w telemetry only; never advances heat/cooldown or authorizes a shot.
    public sealed class WeaponReadout
    {
        public bool Known { get; private set; }
        public double PrimaryHeat { get; private set; }
        public double SecondaryHeat { get; private set; }
        public bool PrimaryHot { get; private set; }
        public bool SecondaryHot { get; private set; }
        public double PrimaryCooldown { get; private set; }
        public double SecondaryCooldown { get; private set; }
        public int PrimarySide { get; private set; }
        public int SecondarySide { get; private set; }

        static double Number(JToken value)
        {
            if (
                value == null
                || (value.Type != JTokenType.Integer && value.Type != JTokenType.Float)
            )
                throw new FormatException("Nonnumeric authoritative weapon telemetry");
            double n = (double)value;
            if (double.IsNaN(n) || double.IsInfinity(n) || Math.Abs(n) > int.MaxValue)
                throw new FormatException("Nonfinite authoritative weapon telemetry");
            return n;
        }

        static int Integer(JToken value)
        {
            if (value?.Type != JTokenType.Integer)
                throw new FormatException("Noninteger authoritative weapon telemetry");
            return (int)value;
        }

        public void Reset()
        {
            Known = PrimaryHot = SecondaryHot = false;
            PrimaryHeat = SecondaryHeat = PrimaryCooldown = SecondaryCooldown = 0;
            PrimarySide = SecondarySide = 0;
        }

        public void Accept(JToken value)
        {
            if (value == null)
                return; // Original optional m.w retains the last accepted sample.
            if (!(value is JArray a) || a.Count != 7)
                throw new FormatException("Malformed authoritative weapon telemetry");
            double first = Number(a[0]),
                second = Number(a[1]),
                cd1 = Number(a[3]),
                cd2 = Number(a[4]);
            int flags = Integer(a[2]),
                side1 = Integer(a[5]),
                side2 = Integer(a[6]);
            if (
                first < 0
                || second < 0
                || flags < 0
                || flags > 3
                || (side1 != -1 && side1 != 1)
                || (side2 != -1 && side2 != 1)
            )
                throw new FormatException("Invalid authoritative weapon telemetry");
            PrimaryHeat = first;
            SecondaryHeat = second;
            PrimaryHot = (flags & 1) != 0;
            SecondaryHot = (flags & 2) != 0;
            PrimaryCooldown = cd1;
            SecondaryCooldown = cd2;
            PrimarySide = side1;
            SecondarySide = side2;
            Known = true;
        }

        public static string CatalogName(
            JObject loadout,
            string slot,
            JObject catalog,
            string table,
            bool verified
        )
        {
            if (!verified || loadout?[slot]?.Type != JTokenType.String)
                return HudReadout.Unavailable;
            string id = (string)loadout[slot];
            JToken name = catalog?[table]?[id]?["name"];
            return name?.Type == JTokenType.String ? (string)name : id;
        }
    }
}
