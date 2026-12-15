using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // Browser renderCosmetics projection. A preview choice is never an ownership or equip acknowledgement.
    public sealed class LiveryShowroomState
    {
        public sealed class Option
        {
            public string Id { get; internal set; }
            public string Name { get; internal set; }
            public bool Owned { get; internal set; }
            public bool Equipped { get; internal set; }
            public string Requirement { get; internal set; }
            public string Caption => Name + " · " + (Equipped ? "Equipped" : Owned ? "Owned" : "Locked");
        }

        readonly List<Option> options = new List<Option>();
        JObject loadout;
        string selected = "", equipped = "";
        bool connected, docked, pending, selectionExplicit;
        int turn;
        public IReadOnlyList<Option> Options => options.AsReadOnly();
        public Option Selected => options.Find(item => item.Id == selected);
        public string SelectedId => selected;
        public string EquippedId => equipped;
        public int Turn => turn;
        public JObject PreviewLoadout => loadout == null ? null : (JObject)loadout.DeepClone();
        public string HullId => (string)loadout?["hull"];
        public string HullCaption(JObject sourceCatalog) =>
            ((string)sourceCatalog?["HULLS"]?[HullId]?["name"] ?? "Unknown hull") + " · Preview";
        public string PreviewLabel(JObject sourceCatalog) =>
            (Selected?.Name ?? "Saved hull finish") + " on " +
            ((string)sourceCatalog?["HULLS"]?[HullId]?["name"] ?? "Unknown hull");
        public string Detail => Selected?.Requirement ?? "Use each hull’s saved paint and trim.";
        public bool CanApply => connected && docked && !pending && Selected != null &&
            Selected.Owned && selected != equipped && loadout != null;
        public string ApplyCaption => pending ? "Saving…" : selected == equipped ? "Equipped" :
            Selected == null || !Selected.Owned ? "Locked" :
            selected.Length != 0 ? "Equip across fleet" : "Restore saved finish";
        public string PreviewKey => loadout == null ? null : loadout.ToString(Newtonsoft.Json.Formatting.None) +
            "/" + selected + "/" + turn;

        // Data must come from accepted welcome/acct/profile facts, never a locally inferred purchase.
        public void Refresh(JArray catalog, JObject profile, JArray testerLiveries, string equippedId,
            JObject acceptedLoadout, bool online, bool atHub, bool requestPending)
        {
            connected = online;
            docked = atHub;
            pending = requestPending;
            loadout = acceptedLoadout == null ? null : (JObject)acceptedLoadout.DeepClone();
            equipped = equippedId ?? "";
            var skills = profile?["skillLiveries"] as JArray;
            options.Clear();
            options.Add(new Option { Id = "", Name = "Saved hull finish", Owned = true, Equipped = equipped == "",
                Requirement = "Use each hull’s saved paint and trim." });
            if (catalog != null)
                foreach (var item in catalog)
                {
                    if (!(item is JObject row) || row["id"]?.Type != JTokenType.String) continue;
                    string id = (string)row["id"];
                    if (string.IsNullOrEmpty(id) || options.Exists(x => x.Id == id)) continue;
                    var skill = (string)row["skill"];
                    bool owned = Contains(skills, id) || TesterOwns(testerLiveries, id);
                    string requirement = !string.IsNullOrEmpty(skill)
                        ? "Reach " + char.ToUpperInvariant(skill[0]) + skill.Substring(1) + " level 60."
                        : ((string)row["rarity"] is string rarity ? rarity + " · " : "") +
                          "Playtest reward · " + row["hours"] + " hours and " + row["receipts"] +
                          " feedback " + ((int?)row["receipts"] == 1 ? "submission" : "submissions");
                    options.Add(new Option { Id = id, Name = (string)row["name"] ?? id,
                        Owned = owned, Equipped = equipped == id, Requirement = requirement });
                }
            // A stale selection from a retired catalog must not render/equip an arbitrary ID.
            if (!selectionExplicit || !options.Exists(x => x.Id == selected))
            {
                selected = options.Exists(x => x.Id == equipped) ? equipped : "";
                selectionExplicit = false;
            }
        }

        static bool Contains(JArray list, string id)
        {
            if (list == null) return false;
            foreach (var token in list) if (token.Type == JTokenType.String && (string)token == id) return true;
            return false;
        }
        static bool TesterOwns(JArray list, string id)
        {
            if (list == null) return false;
            foreach (var row in list) if (row is JObject owned && (string)owned["id"] == id) return true;
            return false;
        }
        public bool Select(string id)
        {
            if (id == null || !options.Exists(x => x.Id == id)) return false;
            selected = id;
            selectionExplicit = true;
            return true;
        }
        public void Rotate() { turn = (turn + 1) % 8; }
        public bool TryApply(out string id)
        {
            id = CanApply ? selected : null; // empty is a valid server request to restore saved finish.
            return CanApply;
        }
        public void Clear()
        {
            options.Clear();
            selected = equipped = "";
            turn = 0;
            loadout = null;
            connected = docked = pending = selectionExplicit = false;
        }
    }
}
