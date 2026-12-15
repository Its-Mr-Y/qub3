using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // The browser's renderHangar() computes S.stats(lo, {}), S.dps and S.wrange for
    // nine base ranked bars. Compare a hypothetical CATALOG hull only; every other
    // loadout field remains the accepted station profile, not an unaccepted equip.
    public static class HullComparisonPresentation
    {
        public sealed class Row
        {
            public readonly string Label, Confirmed, Preview, Delta;
            public readonly double ConfirmedValue, PreviewValue;
            internal Row(HangarRankedStatistics.Row confirmed, HangarRankedStatistics.Row preview, string delta)
            {
                Label=confirmed.Label; Confirmed=confirmed.Text; Preview=preview.Text;
                ConfirmedValue=confirmed.Value; PreviewValue=preview.Value; Delta=delta;
            }
        }
        public sealed class Snapshot
        {
            public readonly string ConfirmedHull, PreviewHull, Disclosure;
            public readonly bool? Owned;
            public readonly HangarRankedStatistics.Snapshot Confirmed, Preview;
            public readonly IReadOnlyList<Row> Rows;
            internal Snapshot(HangarRankedStatistics.Snapshot confirmed,
                HangarRankedStatistics.Snapshot preview, string disclosure, bool? owned, Row[] rows)
            {
                Confirmed=confirmed; Preview=preview; ConfirmedHull=confirmed.HullId;
                PreviewHull=preview.HullId; Disclosure=disclosure; Owned=owned;
                Rows=Array.AsReadOnly(rows);
            }
        }
        static long JsRound(double number) => (long)Math.Floor(number+.5);
        static string Signed(long value, string suffix) =>
            (value>0?"+":"")+value.ToString(CultureInfo.InvariantCulture)+suffix;
        static string Delta(int index, double current, double preview)
        {
            if (index==3)
            {
                double difference=Math.Round(preview-current,2,MidpointRounding.AwayFromZero);
                return (difference>0?"+":"")+difference.ToString("F2",CultureInfo.InvariantCulture);
            }
            if(index>=6) return Signed(JsRound(preview*100)-JsRound(current*100)," pp");
            string unit=index==2?" m/s": index==5?" m": index==4?" dps":"";
            return Signed(JsRound(preview)-JsRound(current),unit);
        }
        public static bool TryBuild(JObject catalog, JObject confirmedStationProfile,
            string selectedHullId, out Snapshot result)
        {
            result=null;
            if (!(confirmedStationProfile?["lo"] is JObject confirmedLo)
                || !(catalog?["HULLS"] is JObject hulls)
                || string.IsNullOrEmpty(selectedHullId) || !(hulls[selectedHullId] is JObject)
                || selectedHullId==(string)confirmedLo["hull"]
                || !HangarRankedStatistics.TryBuild(catalog,confirmedLo,out var confirmed)) return false;
            // Ranked base stats are the source's empty-upgrade configuration. Never
            // run cleanLo/ownedLo on the selected hull: those could silently guess
            // missing weapons, shields or unlocked inventory.
            var candidate=(JObject)confirmedLo.DeepClone();
            candidate["hull"]=selectedHullId;
            if (!HangarRankedStatistics.TryBuild(catalog,candidate,out var preview)
                || confirmed.Rows.Count!=preview.Rows.Count) return false;
            bool? owned=null;
            if(confirmedStationProfile["owned"]?["hull"] is JArray hullOwnership)
            {
                owned=false;
                foreach(var id in hullOwnership)
                    if (id.Type==JTokenType.String && (string)id==selectedHullId) owned=true;
            }
            bool starter = owned==false && confirmedStationProfile["picked"]?.Type==JTokenType.Boolean
                && (bool)confirmedStationProfile["picked"]==false
                && catalog["STARTERS"] is JArray;
            if(starter)
            {
                starter=false;
                foreach(var id in (JArray)catalog["STARTERS"])
                    if(id.Type==JTokenType.String && (string)id==selectedHullId) starter=true;
            }
            string disclosure=owned==true?"Owned · catalog preview only; not equipped or trialed"
                : starter?"Starter available · not selected, equipped or trialed"
                : owned==false?"Locked · catalog preview only; not purchased, equipped or trialed"
                : "Ownership unconfirmed · catalog preview only; not equipped or trialed";
            if(owned==false && !starter && catalog["PRICES"]?["hull"]?[selectedHullId]?.Type==JTokenType.Integer)
            {
                long price=(long)catalog["PRICES"]["hull"][selectedHullId];
                if(price>=0) disclosure+=" · catalog price "+price.ToString("N0",CultureInfo.InvariantCulture)+" cr";
            }
            var rows=new Row[confirmed.Rows.Count];
            for(int i=0;i<rows.Length;i++)
            {
                var left=confirmed.Rows[i];var right=preview.Rows[i];
                if(left.Label!=right.Label) return false;
                rows[i]=new Row(left,right,Delta(i,left.Value,right.Value));
            }
            result=new Snapshot(confirmed,preview,disclosure,owned,rows);
            return true;
        }
    }
}
