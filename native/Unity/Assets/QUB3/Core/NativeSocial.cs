using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Receive-only social facts. No client-side party creation, membership or chat echo.
    public sealed class NativeSocial
    {
        public sealed class Line
        {
            public string From, Text;
            public bool Bot, System;
            public double Until;
        }
        public sealed class Member
        {
            public string Pid, Name, Hull, Busy;
            public int Rating;
            public bool Leader;
        }
        public sealed class Pilot
        {
            public int Id;
            public string Name;
            public bool Available;
        }
        public bool Supported { get; private set; }
        public bool ChatDisabled { get; private set; }
        public string Code { get; private set; }
        public bool Leader { get; private set; }
        public string InvitationCode { get; private set; }
        public string InvitationFrom { get; private set; }
        public double InvitationUntil { get; private set; }
        public IReadOnlyList<Line> Lines => lines;
        public IReadOnlyList<Member> Members => members;
        public IReadOnlyList<Pilot> HubPilots => pilots;
        // Display name of the bound accept key, refreshed by NativeSocialPanel (live: keyName(BK.accept)).
        public string AcceptKey { get; set; } = "U";
        // Presentation-only exact accepted frame. Never consulted by Command or membership
        // validation. Callers receive a clone so a GUI cannot change accepted facts.
        JObject partyVisualFrame;
        public JObject AcceptedPartyVisualFrame => partyVisualFrame == null ? null : (JObject)partyVisualFrame.DeepClone();
        public long PartyVisualRevision { get; private set; }
        string ownPid;
        readonly List<Line> lines = new List<Line>();
        readonly List<Member> members = new List<Member>();
        readonly List<Pilot> pilots = new List<Pilot>();

        public void Reset()
        {
            Supported = ChatDisabled = Leader = false; ownPid = null;
            Code = InvitationCode = InvitationFrom = null;
            InvitationUntil = 0;
            lines.Clear(); members.Clear(); pilots.Clear();
            partyVisualFrame = null; PartyVisualRevision++;
        }

        public void Negotiate(bool supported, JToken disabled, string pilotId)
        {
            Reset();
            if (!supported) return;
            if (disabled?.Type != JTokenType.Boolean) throw new FormatException("Missing chat moderation flag");
            if (string.IsNullOrEmpty(pilotId)) throw new FormatException("Missing social pilot identity");
            ChatDisabled = (bool)disabled;
            ownPid = pilotId; Supported = true;
        }

        public void ChangeSector()
        {
            lines.Clear(); pilots.Clear();
            InvitationCode = InvitationFrom = null;
            InvitationUntil = 0;
            // Membership persists across sectors; optional visual facts belong to the
            // previous world presentation until a new current-generation party frame.
            partyVisualFrame = null; PartyVisualRevision++;
        }

        static string Str(JToken value, int max, bool empty = false)
        {
            if (value?.Type != JTokenType.String) throw new FormatException("Malformed social text");
            string text = (string)value;
            if (text.Length > max || (!empty && text.Length == 0)) throw new FormatException("Social text exceeds bounds");
            return text;
        }
        static bool Bool(JToken value)
        {
            if (value?.Type != JTokenType.Boolean) throw new FormatException("Malformed social flag");
            return (bool)value;
        }
        static int Int(JToken value, int min, int max)
        {
            if (value?.Type != JTokenType.Integer || !int.TryParse(value.ToString(), out int n) || n < min || n > max)
                throw new FormatException("Malformed social integer");
            return n;
        }
        static string CodeText(JToken value)
        {
            string code = Str(value, 5);
            if (code.Length != 5) throw new FormatException("Malformed party code");
            foreach (char c in code)
                if ("ABCDEFGHJKLMNPQRSTUVWXYZ23456789".IndexOf(c) < 0)
                    throw new FormatException("Malformed party code");
            return code;
        }

        public void Accept(JObject frame, double now)
        {
            if (!Supported) return;
            switch ((string)frame["t"])
            {
                case "chat":
                    if (ChatDisabled) return; // Server may change moderation mid-flight; never display on a disabled account.
                    string from = Str(frame["from"], 64, true), text = Str(frame["msg"], 140);
                    bool bot = frame["bot"] != null && (frame["bot"].Type == JTokenType.Integer
                        ? Int(frame["bot"], 1, 1) == 1 : Bool(frame["bot"]));
                    Int(frame["id"], 0, int.MaxValue);
                    lines.Add(new Line { From = from, Text = text, Bot = bot, Until = now + 15 });
                    if (lines.Count > 8) lines.RemoveAt(0);
                    break;
                case "pinv":
                    InvitationFrom = Str(frame["from"], 64);
                    InvitationCode = CodeText(frame["code"]);
                    InvitationUntil = now + 20;
                    AddSystem(InvitationFrom + " invited you to their party. Press " + AcceptKey + " within 20 s to join.", now);
                    break;
                case "party":
                    if (frame["code"]?.Type == JTokenType.Null)
                    {
                        Code = null; Leader = false; members.Clear();
                        partyVisualFrame = null; PartyVisualRevision++; return;
                    }
                    string code = CodeText(frame["code"]);
                    int max = Int(frame["max"], 1, 10);
                    bool lead = Bool(frame["lead"]);
                    if (!(frame["members"] is JArray rows) || rows.Count < 1 || rows.Count > max)
                        throw new FormatException("Malformed party members");
                    var next = new List<Member>();
                    var seen = new HashSet<string>();
                    int leaders = 0, ownMembers = 0;
                    bool ownLead = false;
                    foreach (var row in rows)
                    {
                        if (!(row is JObject m)) throw new FormatException("Malformed party member");
                        var member = new Member {
                            Pid = Str(m["pid"], 128), Name = Str(m["name"], 64),
                            Hull = Str(m["hull"], 64), Rating = Int(m["rating"], 0, int.MaxValue),
                            Busy = Str(m["busy"], 128, true), Leader = Bool(m["leader"])
                        };
                        if (!seen.Add(member.Pid)) throw new FormatException("Duplicate party member");
                        if (member.Leader) leaders++;
                        if (member.Pid == ownPid) { ownMembers++; ownLead = member.Leader; }
                        next.Add(member);
                    }
                    if (leaders != 1 || ownMembers != 1 || ownLead != lead)
                        throw new FormatException("Malformed party leader/own membership");
                    members.Clear(); members.AddRange(next); Code = code; Leader = lead;
                    // Copy only after *all* of this frame's exact Social.Accept checks.
                    // Optional lo/livery is not membership, authority, or an ACK; the
                    // preview model independently validates all visual values/catalog.
                    partyVisualFrame = (JObject)frame.DeepClone();
                    PartyVisualRevision++;
                    break;
                case "hubpilots":
                    if (!(frame["pilots"] is JArray list) || list.Count > 256)
                        throw new FormatException("Malformed Hub pilots");
                    var nextPilots = new List<Pilot>();
                    var ids = new HashSet<int>();
                    foreach (var row in list)
                    {
                        if (!(row is JObject p)) throw new FormatException("Malformed Hub pilot");
                        int id = Int(p["id"], 1, int.MaxValue);
                        if (!ids.Add(id)) throw new FormatException("Duplicate Hub pilot");
                        nextPilots.Add(new Pilot { Id = id, Name = Str(p["name"], 64), Available = Bool(p["available"]) });
                    }
                    pilots.Clear(); pilots.AddRange(nextPilots);
                    break;
            }
        }

        // Local-only informational lines (browser chatAdd('', ...)); never sent, never membership facts.
        public void AddSystem(string text, double now)
        {
            if (string.IsNullOrEmpty(text)) return;
            lines.Add(new Line { From = "", Text = text, System = true, Until = now + 15 });
            if (lines.Count > 8) lines.RemoveAt(0);
        }
        public double InvitationSecondsLeft(double now) => InvitationCode == null ? 0 : Math.Max(0, InvitationUntil - now);
        // Browser shows the hull display name; the id is a slug, so title-case it.
        public static string HullLabel(string hull)
        {
            if (string.IsNullOrEmpty(hull)) return "";
            var parts = hull.Replace('_', ' ').Replace('-', ' ').Split(' ');
            for (int i = 0; i < parts.Length; i++)
                if (parts[i].Length > 0) parts[i] = char.ToUpperInvariant(parts[i][0]) + parts[i].Substring(1);
            return string.Join(" ", parts);
        }

        public void Expire(double now)
        {
            lines.RemoveAll(line => now >= line.Until);
            if (now >= InvitationUntil) InvitationCode = InvitationFrom = null;
        }

        public bool Command(string operation, string text, int pilotId, bool playing, string sector, out JObject wire)
        {
            wire = null;
            if (!Supported) return false;
            switch (operation)
            {
                case "chat":
                    if (!playing || ChatDisabled || (sector != "hub" && sector != "gravlab" && sector != "quarry" && sector != "haven" && sector != "abyss"
                        && sector != "drift" && sector != "foundry" && sector != "reach" && sector != "rim")
                        || string.IsNullOrWhiteSpace(text)) return false;
                    wire = new JObject { ["t"] = "chat", ["msg"] = text.Trim().Substring(0, Math.Min(140, text.Trim().Length)) };
                    break;
                case "pcreate": case "pleave":
                    wire = new JObject { ["t"] = operation }; break;
                case "pjoin":
                    if (text == null || text.Length != 5) return false;
                    foreach (char ch in text.ToUpperInvariant())
                        if ("ABCDEFGHJKLMNPQRSTUVWXYZ23456789".IndexOf(ch) < 0) return false;
                    wire = new JObject { ["t"] = "pjoin", ["code"] = text.ToUpperInvariant() }; break;
                case "pinvite":
                    // Presence is ONLY a fresh server Hub list; never select an invented pilot.
                    if (!playing || sector != "hub" || pilotId <= 0 || !pilots.Exists(p => p.Id == pilotId && p.Available)) return false;
                    wire = new JObject { ["t"] = "pinvite", ["id"] = pilotId }; break;
                default: return false; // queue/rank/ready and client moderation are NOT admitted.
            }
            return true;
        }
    }
}
