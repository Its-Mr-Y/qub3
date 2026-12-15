using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // Journey presentation adapter: StationUI owns visible rows and input navigation.
    // This class does not call any API, send a command or infer XP from local play.
    public sealed class NativeSkillDetails
    {
        string selected = "mining";
        public string SelectedKey => selected;
        static string Number(double value) => Math.Floor(value).ToString("N0",CultureInfo.InvariantCulture);
        static string Remaining(double value) => Math.Ceiling(value).ToString("N0",CultureInfo.InvariantCulture);

        static bool Thresholds(JObject catalog, out long[] xpAt)
        {
            xpAt = null;
            if (!(catalog?["XP_AT"] is JArray a) || (int?)catalog["SKILL_MAX"] != SkillProgressDetails.SkillMax
                || a.Count != SkillProgressDetails.SkillMax+1) return false;
            var values = new long[a.Count];
            try
            {
                for (int i = 0; i < a.Count; i++)
                {
                    if (a[i].Type != JTokenType.Integer) return false;
                    values[i] = (long)a[i];
                }
            }
            catch (Exception ex) when (ex is InvalidCastException || ex is OverflowException || ex is FormatException)
            { return false; }
            xpAt = values;
            return true;
        }
        static IReadOnlyDictionary<string,double?> AcceptedSkills(JObject profile)
        {
            var values = new Dictionary<string,double?>(StringComparer.Ordinal);
            if (!(profile?["skills"] is JObject skills)) return values;
            foreach (var definition in SkillProgressDetails.All)
            {
                var v = skills[definition.Key];
                if (v == null || (v.Type != JTokenType.Integer && v.Type != JTokenType.Float)) continue;
                try { values[definition.Key] = (double)v; }
                catch (Exception ex) when (ex is InvalidCastException || ex is OverflowException || ex is FormatException)
                { /* malformed received value remains unknown, never awarded locally */ }
            }
            return values;
        }
        public void Draw(JObject profile, JObject catalog, Action<string,bool> label,
            Func<string,string,bool> navigation)
        {
            if (label == null) throw new ArgumentNullException(nameof(label));
            if (navigation == null) throw new ArgumentNullException(nameof(navigation));
            if (!Thresholds(catalog,out var xpAt)) { label("Skill catalog unavailable",true); return; }
            SkillProgressDetails.View view;
            var xp = AcceptedSkills(profile);
            try { view = SkillProgressDetails.Build(xp,xpAt,selected); }
            catch (ArgumentException) { label("Skill catalog unavailable",true); return; }
            label("Skills",true);
            foreach (var entry in view.Entries)
            {
                string caption = entry.Skill.Name + " · "
                    + (entry.Known
                        ? "Level " + entry.Level.Value + " / " + SkillProgressDetails.SkillMax
                            + " · " + Number(entry.Xp.Value) + " XP"
                        : "XP unavailable")
                    + (entry.Skill.Key == selected ? " · Selected" : "");
                if (navigation("journey:skill:"+entry.Skill.Key,caption)) selected = entry.Skill.Key;
            }
            // Only complete server-profile facts can produce a total, as opposed to
            // silently replacing absent skills by locally fabricated level-one XP.
            label(view.TotalLevel.HasValue
                ? "Total level " + view.TotalLevel.Value + " / " + view.MaxTotalLevel
                    + " · " + Number(view.TotalXp.Value) + " total XP"
                : "Loading…",false);
            if (selected != view.SelectedKey) view = SkillProgressDetails.Build(xp,xpAt,selected);
            var detail = view.Selected;
            label(detail.Skill.Name + " · "
                + (detail.Known ? "Level "+detail.Level.Value : "XP unavailable"),true);
            if (detail.Known)
            {
                if (detail.Maxed) label(Number(detail.Xp.Value) + " total XP · Max level",false);
                else label(Number(detail.Xp.Value) + " total XP · "
                    + Remaining(detail.NextXp.Value) + " XP to level " + (detail.Level.Value+1)
                    + " · " + Math.Floor(detail.Percent.Value).ToString(CultureInfo.InvariantCulture)
                    + "% to next",false);
            }
            else label("Loading…",false);
            label(detail.Skill.How,false);
            foreach (var row in detail.Details())
                label((row.Perk.Level > 0 ? (row.Reached ? "Unlocked · " : "")
                    + "Level " + row.Perk.Level + ": " : "") + row.Perk.Text,false);
        }
    }
}
