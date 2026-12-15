using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Client-side received state model for the Guilds system (never predicts server outcomes).
    // Parses guild snapshots, roster, vault (credits, items, ledger), invites, and guild chat.
    public sealed class NativeGuildState
    {
        public const int MaxVaultLedgerEntries = 50;
        public const int MaxChatMessages = 40;

        public sealed class GuildMember
        {
            public string PilotId { get; set; } = "";
            public string Callsign { get; set; } = "";
            public string Rank { get; set; } = "member";
            public long JoinedAt { get; set; }
            public bool Online { get; set; }
        }

        public sealed class VaultItem
        {
            public string ItemId { get; set; } = "";
            public string Name { get; set; } = "";
            public string Kind { get; set; } = "cargo";
            public int Qty { get; set; }
        }

        public sealed class VaultLedgerEntry
        {
            public string Id { get; set; } = "";
            public long Ts { get; set; }
            public string PilotId { get; set; } = "";
            public string Callsign { get; set; } = "";
            public string Action { get; set; } = "";
            public int Amount { get; set; }
            public string ItemId { get; set; } = "";
            public string ItemName { get; set; } = "";
            public int Qty { get; set; }
            public int BalanceAfter { get; set; }
        }

        public sealed class GuildVault
        {
            public int Credits { get; set; }
            public readonly List<VaultItem> Items = new List<VaultItem>();
            public readonly List<VaultLedgerEntry> Ledger = new List<VaultLedgerEntry>();

            public void Clear()
            {
                Credits = 0;
                Items.Clear();
                Ledger.Clear();
            }
        }

        public sealed class GuildInvite
        {
            public string GuildId { get; set; } = "";
            public string GuildName { get; set; } = "";
            public string GuildTag { get; set; } = "";
            public string CrestColor { get; set; } = "#38bdf8";
            public string InvitedBy { get; set; } = "";
            public string InvitedByCallsign { get; set; } = "";
            public long InvitedAt { get; set; }
            public long ExpiresAt { get; set; }
        }

        public sealed class GuildChatMessage
        {
            public string Id { get; set; } = "";
            public long Ts { get; set; }
            public string PilotId { get; set; } = "";
            public string Callsign { get; set; } = "";
            public string Rank { get; set; } = "member";
            public string Text { get; set; } = "";
        }

        public event Action StateChanged;
        public event Action VaultChanged;
        public event Action<GuildChatMessage> ChatReceived;

        public int Revision { get; private set; }
        public bool HasGuild => !string.IsNullOrEmpty(GuildId);
        public string GuildId { get; private set; } = "";
        public string Name { get; private set; } = "";
        public string Tag { get; private set; } = "";
        public string CrestColor { get; private set; } = "#38bdf8";
        public string Motd { get; private set; } = "";
        public string LeaderId { get; private set; } = "";
        public long CreatedAt { get; private set; }
        public string SelfRank { get; private set; } = "";

        public bool IsLeader => string.Equals(SelfRank, "leader", StringComparison.OrdinalIgnoreCase);
        public bool IsOfficer => string.Equals(SelfRank, "officer", StringComparison.OrdinalIgnoreCase);
        public bool CanInvite => IsLeader || IsOfficer;
        public bool CanManageVault => IsLeader || IsOfficer;
        public bool CanEditMotd => IsLeader || IsOfficer;
        public string TagPrefix => string.IsNullOrEmpty(Tag) ? "" : "[" + Tag + "]";

        public readonly List<GuildMember> Roster = new List<GuildMember>();
        public readonly GuildVault Vault = new GuildVault();
        public readonly List<GuildInvite> Invites = new List<GuildInvite>();
        public readonly List<GuildChatMessage> Chat = new List<GuildChatMessage>();

        public string FormatCallsign(string callsign)
        {
            string clean = callsign ?? "";
            if (string.IsNullOrEmpty(Tag)) return clean;
            return string.IsNullOrEmpty(clean) ? TagPrefix : TagPrefix + " " + clean;
        }

        public void Clear()
        {
            ClearGuildFields();
            Invites.Clear();
            Revision++;
            RaiseSafe(StateChanged);
        }

        void ClearGuildFields()
        {
            GuildId = "";
            Name = "";
            Tag = "";
            CrestColor = "#38bdf8";
            Motd = "";
            LeaderId = "";
            CreatedAt = 0;
            SelfRank = "";
            Roster.Clear();
            Vault.Clear();
            Chat.Clear();
        }

        public void ApplySnapshot(JObject payload)
        {
            if (payload == null)
            {
                Clear();
                return;
            }

            if (payload["invites"] is JArray invitesArray)
            {
                ParseInvites(invitesArray);
            }

            JToken guildToken = payload["guild"];
            if (guildToken == null && payload["id"] != null && payload["tag"] != null)
            {
                // Allow passing a guild object directly.
                guildToken = payload;
            }

            if (guildToken == null || guildToken.Type == JTokenType.Null || !(guildToken is JObject guildObj))
            {
                ClearGuildFields();
                Revision++;
                RaiseSafe(StateChanged);
                return;
            }

            GuildId = Str(guildObj, "id");
            Name = Str(guildObj, "name");
            Tag = Str(guildObj, "tag");
            CrestColor = Str(guildObj, "crestColor", "#38bdf8");
            Motd = Str(guildObj, "motd");
            LeaderId = Str(guildObj, "leaderId");
            CreatedAt = Lng(guildObj, "createdAt");
            SelfRank = Str(payload, "selfRank", SelfRank);

            ParseRoster(guildObj["roster"], guildObj["members"]);

            if (guildObj["vault"] is JObject vaultObj)
            {
                ParseVault(vaultObj);
            }
            else
            {
                Vault.Clear();
            }

            Chat.Clear();
            if (guildObj["chat"] is JArray chatArray)
            {
                foreach (JToken token in chatArray)
                {
                    if (token is JObject msgObj)
                    {
                        Chat.Add(ParseChatMessage(msgObj));
                    }
                }
                TrimList(Chat, MaxChatMessages);
            }

            Revision++;
            RaiseSafe(StateChanged);
            RaiseSafe(VaultChanged);
        }

        public void ApplyVaultUpdate(JObject vaultObj)
        {
            if (vaultObj == null) return;
            ParseVault(vaultObj);
            Revision++;
            RaiseSafe(VaultChanged);
            RaiseSafe(StateChanged);
        }

        public void ApplyInvites(JArray invitesArray)
        {
            ParseInvites(invitesArray);
            Revision++;
            RaiseSafe(StateChanged);
        }

        public void ApplyChatMessage(JObject msgObj)
        {
            if (msgObj == null) return;
            GuildChatMessage msg = ParseChatMessage(msgObj);
            if (!string.IsNullOrEmpty(msg.Id))
            {
                for (int i = 0; i < Chat.Count; i++)
                {
                    if (string.Equals(Chat[i].Id, msg.Id, StringComparison.Ordinal))
                    {
                        return;
                    }
                }
            }

            Chat.Add(msg);
            TrimList(Chat, MaxChatMessages);
            Revision++;
            RaiseSafe(ChatReceived, msg);
            RaiseSafe(StateChanged);
        }

        void ParseRoster(JToken rosterToken, JToken membersToken)
        {
            Roster.Clear();
            if (rosterToken is JArray rosterArray)
            {
                foreach (JToken token in rosterArray)
                {
                    if (token is JObject m)
                    {
                        Roster.Add(ParseMember(m));
                    }
                }
            }
            else if (membersToken is JObject membersObj)
            {
                foreach (JProperty prop in membersObj.Properties())
                {
                    if (prop.Value is JObject m)
                    {
                        GuildMember member = ParseMember(m);
                        if (string.IsNullOrEmpty(member.PilotId)) member.PilotId = prop.Name;
                        Roster.Add(member);
                    }
                }
            }
        }

        static GuildMember ParseMember(JObject m)
        {
            return new GuildMember
            {
                PilotId = Str(m, "pilotId"),
                Callsign = Str(m, "callsign"),
                Rank = Str(m, "rank", "member"),
                JoinedAt = Lng(m, "joinedAt"),
                Online = Bool(m, "online")
            };
        }

        void ParseVault(JObject vaultObj)
        {
            Vault.Clear();
            Vault.Credits = Int(vaultObj, "credits");

            if (vaultObj["items"] is JArray itemsArray)
            {
                foreach (JToken token in itemsArray)
                {
                    if (token is JObject it)
                    {
                        Vault.Items.Add(new VaultItem
                        {
                            ItemId = Str(it, "itemId"),
                            Name = Str(it, "name"),
                            Kind = Str(it, "kind", "cargo"),
                            Qty = Int(it, "qty")
                        });
                    }
                }
            }

            if (vaultObj["ledger"] is JArray ledgerArray)
            {
                foreach (JToken token in ledgerArray)
                {
                    if (token is JObject entry)
                    {
                        Vault.Ledger.Add(new VaultLedgerEntry
                        {
                            Id = Str(entry, "id"),
                            Ts = Lng(entry, "ts"),
                            PilotId = Str(entry, "pilotId"),
                            Callsign = Str(entry, "callsign"),
                            Action = Str(entry, "action"),
                            Amount = Int(entry, "amount"),
                            ItemId = Str(entry, "itemId"),
                            ItemName = Str(entry, "itemName"),
                            Qty = Int(entry, "qty"),
                            BalanceAfter = Int(entry, "balanceAfter")
                        });
                    }
                }
                TrimList(Vault.Ledger, MaxVaultLedgerEntries);
            }
        }

        void ParseInvites(JArray invitesArray)
        {
            Invites.Clear();
            if (invitesArray == null) return;
            foreach (JToken token in invitesArray)
            {
                if (token is JObject inv)
                {
                    Invites.Add(new GuildInvite
                    {
                        GuildId = Str(inv, "guildId"),
                        GuildName = Str(inv, "guildName"),
                        GuildTag = Str(inv, "guildTag"),
                        CrestColor = Str(inv, "crestColor", "#38bdf8"),
                        InvitedBy = Str(inv, "invitedBy"),
                        InvitedByCallsign = Str(inv, "invitedByCallsign"),
                        InvitedAt = Lng(inv, "invitedAt"),
                        ExpiresAt = Lng(inv, "expiresAt")
                    });
                }
            }
        }

        static GuildChatMessage ParseChatMessage(JObject msgObj)
        {
            return new GuildChatMessage
            {
                Id = Str(msgObj, "id"),
                Ts = Lng(msgObj, "ts"),
                PilotId = Str(msgObj, "pilotId"),
                Callsign = Str(msgObj, "callsign"),
                Rank = Str(msgObj, "rank", "member"),
                Text = Str(msgObj, "text")
            };
        }

        static void TrimList<T>(List<T> list, int maxCount)
        {
            if (list.Count > maxCount)
            {
                list.RemoveRange(0, list.Count - maxCount);
            }
        }

        static string Str(JObject obj, string key, string fallback = "")
        {
            JToken t = obj[key];
            if (t == null || t.Type == JTokenType.Null) return fallback;
            return t.ToString();
        }

        static int Int(JObject obj, string key, int fallback = 0)
        {
            JToken t = obj[key];
            if (t == null || t.Type == JTokenType.Null) return fallback;
            return int.TryParse(t.ToString(), out int v) ? v : fallback;
        }

        static long Lng(JObject obj, string key, long fallback = 0)
        {
            JToken t = obj[key];
            if (t == null || t.Type == JTokenType.Null) return fallback;
            return long.TryParse(t.ToString(), out long v) ? v : fallback;
        }

        static bool Bool(JObject obj, string key, bool fallback = false)
        {
            JToken t = obj[key];
            if (t == null || t.Type == JTokenType.Null) return fallback;
            return bool.TryParse(t.ToString(), out bool v) ? v : fallback;
        }

        static void RaiseSafe(Action listener)
        {
            if (listener == null) return;
            foreach (Action cb in listener.GetInvocationList())
            {
                try { cb(); }
                catch (Exception e) when (!(e is OutOfMemoryException)) { /* presentation listener */ }
            }
        }

        static void RaiseSafe<T>(Action<T> listener, T arg)
        {
            if (listener == null) return;
            foreach (Action<T> cb in listener.GetInvocationList())
            {
                try { cb(arg); }
                catch (Exception e) when (!(e is OutOfMemoryException)) { /* presentation listener */ }
            }
        }
    }
}
