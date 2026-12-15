using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // Detached, received-only Journey projection. Commands are inert until the host admits and sends them.
    public sealed class ProjectLicensePresentation
    {
        public sealed class Counter
        {
            public string Key { get; internal set; }
            public string Label { get; internal set; }
            public long Value { get; internal set; }
            public long Required { get; internal set; }
            public string Caption => Label + ": " + Value + "/" + Required;
        }
        public sealed class Card
        {
            public string Key { get; internal set; }
            public string Name { get; internal set; }
            public string Where { get; internal set; }
            public string Risk { get; internal set; }
            public string Text { get; internal set; }
            public IReadOnlyList<Counter> Counters { get; internal set; }
            public bool Selected { get; internal set; }
            public bool Complete { get; internal set; }
            public string Caption => Complete ? "Completed" : Selected ? "Unpin project" : "Pin project";
        }
        public sealed class Choice
        {
            public string Hull { get; internal set; }
            public string Name { get; internal set; }
            public bool Enabled { get; internal set; }
            public string Caption => "Choose " + Name;
        }
        static readonly IReadOnlyDictionary<string, string> labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["fish"] = "Fish brought home", ["crafted"] = "Tool crafted",
            ["fitted"] = "Tool fitted", ["hacks"] = "Drift hacks looted",
            ["salvage"] = "Salvage brought home", ["arena"] = "Active matches finished"
        };
        public bool Available { get; private set; }
        public bool Done { get; private set; }
        public bool HasCompleted { get; private set; }
        public bool RewardsUnavailable { get; private set; }
        public string DoneMessage { get; private set; }
        public IReadOnlyList<Card> Cards { get; private set; } = Array.Empty<Card>();
        public IReadOnlyList<Choice> Choices { get; private set; } = Array.Empty<Choice>();
        string selected;

        static bool Text(JToken token, out string result)
        {
            result = token?.Type == JTokenType.String ? (string)token : null;
            return result != null;
        }
        static bool Nonnegative(JToken value, out long n)
        {
            n = 0;
            if (value == null || value.Type == JTokenType.Null) return true; // original count[k] || 0
            if (value.Type != JTokenType.Integer) return false;
            try { n = (long)value; } catch (Exception e) when (e is OverflowException || e is FormatException) { return false; }
            return n >= 0;
        }
        public ProjectLicensePresentation(JObject catalog, JObject profile)
        {
            if (!(catalog?["PROJECTS"] is JObject definitions) || !(catalog["HULLS"] is JObject hulls)
                || !(profile?["project"] is JObject project) || !(project["count"] is JObject count)
                || !(project["complete"] is JArray complete) || project["done"]?.Type != JTokenType.Boolean)
                return;
            var completeKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var token in complete)
            {
                if (!Text(token, out var key) || definitions[key] == null || !completeKeys.Add(key)) return;
            }
            if (project["selected"]?.Type != JTokenType.Null && project["selected"] != null
                && (!Text(project["selected"], out var selectedKey) || definitions[selectedKey] == null)) return;
            selected = (string)project["selected"];
            Done = (bool)project["done"];
            HasCompleted = completeKeys.Count > 0;
            RewardsUnavailable = profile["projectRewards"]?.Type == JTokenType.Boolean
                && (bool)profile["projectRewards"] == false;
            var cards = new List<Card>();
            foreach (var entry in definitions.Properties())
            {
                if (!(entry.Value is JObject def) || !(def["needs"] is JObject needs)
                    || !Text(def["name"], out var name) || !Text(def["where"], out var where)
                    || !Text(def["risk"], out var risk) || !Text(def["text"], out var description)) return;
                var counters = new List<Counter>();
                foreach (var requirement in needs.Properties())
                {
                    if (!labels.TryGetValue(requirement.Name, out var label)
                        || requirement.Value.Type != JTokenType.Integer
                        || !Nonnegative(requirement.Value, out var required) || required < 1
                        || !Nonnegative(count[requirement.Name], out var observed)) return;
                    counters.Add(new Counter { Key = requirement.Name, Label = label,
                        Value = Math.Min(required, observed), Required = required });
                }
                cards.Add(new Card { Key = entry.Name, Name = name, Where = where, Risk = risk,
                    Text = description, Counters = counters.AsReadOnly(), Selected = selected == entry.Name,
                    Complete = completeKeys.Contains(entry.Name) });
            }
            if (cards.Count == 0) return;
            if (Done)
            {
                if (project["claim"]?.Type == JTokenType.String)
                {
                    var claim = (string)project["claim"];
                    if (claim != "interceptor" && claim != "frigate" || !Text(hulls[claim]?["name"], out var name)) return;
                    DoneMessage = "License earned: " + name + ". Select it in the Hangar.";
                }
                else if (project["claim"] == null || project["claim"].Type == JTokenType.Null)
                    DoneMessage = "You already own both license ships.";
                else return;
            }
            else if (HasCompleted)
            {
                if (!(profile["owned"]?["hull"] is JArray owned)) return;
                var ownedKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var hull in owned)
                {
                    if (!Text(hull, out var ownedKey)) return;
                    ownedKeys.Add(ownedKey);
                }
                var choices = new List<Choice>();
                foreach (var hull in new[] { "interceptor", "frigate" })
                    if (!ownedKeys.Contains(hull))
                    {
                        if (!Text(hulls[hull]?["name"], out var name)) return;
                        choices.Add(new Choice { Hull = hull, Name = name, Enabled = !RewardsUnavailable });
                    }
                Choices = choices.AsReadOnly();
            }
            Cards = cards.AsReadOnly();
            Available = true;
        }

        // The browser toggles only against its last authoritative selected key. No optimistic pin changes.
        public bool TryProjectIntent(string key, out JObject request)
        {
            request = null;
            if (!Available || Done) return false;
            foreach (var card in Cards)
                if (card.Key == key)
                {
                    request = new JObject { ["t"] = "project", ["key"] = selected == key ? JValue.CreateNull() : new JValue(key) };
                    return true;
                }
            return false;
        }
        public bool TryLicenseIntent(string hull, out JObject request)
        {
            request = null;
            if (!Available || Done || !HasCompleted || RewardsUnavailable) return false;
            foreach (var choice in Choices)
                if (choice.Hull == hull && choice.Enabled)
                {
                    request = new JObject { ["t"] = "license", ["hull"] = hull };
                    return true;
                }
            return false;
        }
    }
}
