using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Qub3.Native
{
    // Engine-free ports of the browser flight-deck strings: renderTodo (dev notes, plain text only),
    // lobbyStatus #qline, startMatch #leavenote/#forfeit labels, and the Rim free-for-all board title.
    public static class MenuParity
    {
        public sealed class DevNotes
        {
            public string Title = "To-do", Sub = "";
            public readonly List<KeyValuePair<string, bool>> Items = new List<KeyValuePair<string, bool>>();
            public bool Visible => Items.Count > 0;
        }

        // Server-authored text is shown verbatim as plain text (IMGUI richText off) after stripping
        // control/format characters and capping sizes, so notes can never lay out or inject markup.
        public static string Plain(string s, int max)
        {
            if (s == null) return "";
            var b = new StringBuilder(Math.Min(s.Length, max));
            foreach (char c in s)
            {
                if (b.Length >= max) break;
                var cat = char.GetUnicodeCategory(c);
                if (c == '\n' || c == '\r' || c == '\t') b.Append(' ');
                else if (cat == UnicodeCategory.Control || cat == UnicodeCategory.Format
                    || cat == UnicodeCategory.OtherNotAssigned || cat == UnicodeCategory.PrivateUse
                    || cat == UnicodeCategory.Surrogate) continue;
                else b.Append(c);
            }
            return b.ToString().Trim();
        }

        // Source renderTodo: hidden when there are no items; title falls back to 'To-do'.
        public static DevNotes BuildDevNotes(string title, string sub, IEnumerable<KeyValuePair<string, bool>> items)
        {
            var n = new DevNotes();
            if (items == null) return n;
            foreach (var it in items)
            {
                if (n.Items.Count >= 30) break;
                string t = Plain(it.Key, 160);
                if (t.Length > 0) n.Items.Add(new KeyValuePair<string, bool>(t, it.Value));
            }
            string tt = Plain(title, 60);
            n.Title = tt.Length > 0 ? tt : "To-do";
            n.Sub = Plain(sub, 120);
            return n;
        }

        // Source lobbyStatus: wait text + #qline suffix, shown only while queued inside a sector.
        public static string QueueWait(string queueMode, int count, int? seconds) =>
            queueMode == "solo" ? "Waiting for a human opponent · no bots or countdown"
                : count + " pilots · launching in " + (seconds?.ToString(CultureInfo.InvariantCulture) ?? "…") + " s";
        public static string QueueLine(bool queued, string queueMode, int count, int? seconds, bool inSector) =>
            queued && inSector ? QueueWait(queueMode, count, seconds) + " · cancel from the Esc menu" : "";

        // Source #forfeit text. sector!=null/"" means a persistent sector; otherwise an arena/tutorial match.
        public static string LeaveLabel(string sector, string mode, bool trial, bool practice)
        {
            if (!string.IsNullOrEmpty(sector) && sector != "tut" && !CompetitiveArena(sector))
                return SectorNotices.LeaveLabel(sector);
            if (mode == "tut" || sector == "tut") return "Leave tutorial";
            if (trial) return "End ship trial";
            if (mode == "duel") return "Concede duel";
            if (practice) return "Leave practice";
            return "Leave match";
        }

        // Source #leavenote (empty for sectors).
        public static string LeaveNote(string sector, string mode, bool trial, bool practice)
        {
            if (!string.IsNullOrEmpty(sector) && sector != "tut" && !CompetitiveArena(sector)) return "";
            if (mode == "tut" || sector == "tut") return "You can replay the lesson any time.";
            if (trial) return "Return to the Hub when you finish your trial.";
            if (mode == "duel") return "Leaving concedes the duel.";
            if (practice) return "Practice does not affect your rating.";
            return "Leaving now counts as a loss.";
        }

        static bool CompetitiveArena(string s) => s == "tdm" || s == "dom" || s == "solo" || s == "duel";

        // Source: click-again-within-4s arming applies to Leave match / Log off / Concede labels.
        public static bool NeedsConfirm(string label) =>
            label != null && (label.StartsWith("Leave match", StringComparison.Ordinal)
                || label.StartsWith("Log off", StringComparison.Ordinal)
                || label.StartsWith("Concede", StringComparison.Ordinal));
        public const string ConfirmLabel = "Click again to confirm";
        public const double ConfirmSeconds = 4.0;

        public static string BoardTitle(string sector) => SectorNotices.ScoreboardTitle(sector);

        // Latest update dispatch panel shown in Flight Deck & Docked Station Deck.
        public const string ChangelogDate = "DECEMBER 16, 2026";
        public static readonly string[][] Changelog =
        {
            new[] { "v33.0 · Megastructures & New Worlds", "Ten monumental voxel megastructures, bespoke sector skies, orbital botany, crafting, pilot studio, armored salvage canisters, 3D floating weapon drops with light beams ([X] to collect), and higher fish sell prices." },
            new[] { "v32.5 · Gravity Test Range", "Fly through the violet gate below Haven in the Hub. Fight two practice drones, coast past 40 asteroids or fly through the derelict Meridian. Training gives no cargo or XP. Black Rim is PvE and your cargo stays safe." },
            new[] { "v32.5 · Discord sign-in", "Choose Sign in with Discord to approve access in your browser. The first time, confirm your Discord handle and sign in to your QUB3 account in the game. Sharing your sector remains optional." },
            new[] { "v32.3 · Haven Gas Clouds & Fishing, Weapon Convergence & L/R Mounts", "Added all 16 visible gas clouds to Haven (quarry) and fixed Haven fishing catches so both fishing and gas scooping work together in every sector's clouds. Added wing-mount aim convergence and fair projectile proximity (including Plasma Mortar splash detonation) so every weapon hits reliably on target/lead pip, and bound Left Click to the left wing mount and Right Click to the right wing mount." },
            new[] { "v32.2 · Tiered Fuel Scoops (Mk I–V) & Engineering Craft Rarity", "Introduced craftable Fuel Scoops (Mk I–V) for nebula skimming with faster cooldowns, bonus canisters, and higher rare seed drops, plus Engineering-scaled craft rarity odds." },
            new[] { "v32.1 · Minecraft-Style Vault Grid, Full Item Art & Hover Tooltips", "Rebuilt the Station Vault into a hybrid inventory: equipped loadout bar + Minecraft-style square rarity-bordered item grid for weapons & modules (with double-click to equip, Salvage, and rich floating hover tooltips), while keeping components, ores, Bio items & fish in compact storage. Added crisp transparent sci-fi artwork for every weapon, ore, refined ingot, enemy drop, Bio seed/crop/gas/ration/cell, Exchange row, and Refinery." },
            new[] { "v32.1 · Full UI Function Sweep & MMO Gear Progression Fixes", "Fixed 12 wire/UI buttons across Quests, Nova Shop consumables, Guild MOTD/live chat, Strikes & Raid LFG/attack/lockouts, Bio [7]–[0] Tactical Cells & HUD badges, Healing Tree points, Warfront capture owners/XP, Seasonal Leaderboards, and Star Map live counts. Re-synced Unity's Workshop catalog (adding T4–T6 Refineries & updated T3–T5 recipes), added Bio & Cooking to Exchange filters, fixed all 9 weapon craft families, restored Pyrene/Qubite/Prismatic Qubite mining alongside T4–T6 ores, fixed Overdrive Surge & Thermal Purge cells, unified Legendary boss floors & Gear Exchange trading, and eliminated idle server disk stalls." },
            new[] { "v32.0 · Space-MMO UI/UX Redesign", "Rebuilt Flight Deck, Station Deck, Galactic Command, and the Docked Command Strip into a cohesive 5-Pillar / 6-Tile Space-MMO layout with live telemetry, dynamic ready-crop & stat-point badges, 1-click cross-links, and full support for all 9 UI themes + Custom RGB." },
            new[] { "v32.0 · First-Class PvP Hub & Live PvP HUD", "Added the PvP Director (Ranked 1v1, Ranked 5v5 Any/TDM/Domination + Practice, and Live Hub Duels), Rank Tier Badges (Cadet to Apex), persistent top-center Queue Status Pill with direct Cancel, and clickable Hub Duel toasts." },
            new[] { "v32.0 · Bio-Industry Trio: Botany, Nebula Skimming & Cooking", "Introduced 3 new career skills (10 total) via [J] Bio-Lab: a 6-pod Hydroponics Bay with Fish-to-Bio-Compost fertilizing & bulk Plant/Fertilize/Harvest buttons, hold-[K] Nebula Skimming in sector gas clouds, and Galley Cooking for 7 timed Stat Rations plus 4 Frontline PvP/PvE Tactical Cells ([7]–[0]) tradable on the Hub Exchange." },
            new[] { "v32.0 · Visible Pilots Inside Every Ship Cockpit", "Every one of the 16 ships now features a translucent tinted canopy with a sculpted seated voxel pilot & glowing visor visible in 3rd-person, on other players, and in Hangar previews — plus a live animated 1st-person HOTAS flight stick & gloved pilot hand." },
            new[] { "v31.5 · Open Account Creation (No Tester Passwords)", "Removed the legacy tester password requirement from both the in-game Create Account screen and qub3.dev/play — new pilots can create an account directly with just a username, password, and callsign." },
            new[] { "v31.4 · Haven Sanctuary Asset & Cloud Fix", "Fixed ValidatePresentationAssets panorama catalog lookup and WorldView static cloud check for Haven (quarry) so entering the 12 o'clock Great Haven Mega Gate loads straight into the 120-asteroid mining sanctuary." },
            new[] { "v31.3 · Haven Sanctuary Loading Fix", "Fixed client-side sector validation in SourceRace, WorldView, SectorSky, mining rock bridge, and chat that caused a black screen and disconnect when entering the Haven mining sanctuary (quarry)." },
            new[] { "v31.2 · Clock-Face Hub Gate Ring", "Reorganized all Hub gates into an evenly spaced clock ring around the QUB3 station: the Great Haven Mega Gate sits at 12 o'clock with all six combat zones encircling clockwise (Solara Belt through Black Rim). Pilots now spawn between the QUB3 and the Great Haven Gate, facing the Hub." },
            new[] { "v31.1 · Gate & Mining Hotfix", "Fixed the Hub Grand Gate to Haven (mining sanctuary) and repositioned it clear of the Solara Belt flight lane. Fixed new pilots being unable to fire their default Mining Laser Mk I right out of the tutorial, defaulted tool mode on in Haven, and stopped the green starter route from re-appearing for leveled pilots." },
            new[] { "v31.0 · Haven Sanctuary & Solara Belt", "Renamed the Lv 1–10 starter zone to Solara Belt with a gentler World Boss, and opened the 2.2× Grand Gate in the Hub to Haven — a peaceful T1–T3 mining world with zero enemies." },
            new[] { "v31.0 · T4–T6 Ores, Random Craft Rarity & Uniques", "Added Aetherium, Solarium, and Voidstone ores plus high-zone enemy crafting drops for Mk III–V recipes. Level and rarity are decoupled (Common to Legendary at any tier), crafting rolls random rarity into your Vault, and Unique world drops glow red." },
            new[] { "v31.0 · Stat Points & Gear Overhaul", "Earn 2 Stat Points per Pilot Level (STR, DEX attack speed, DEF, AGI, MND) with a 500 cr Reset. Every pilot starts with all 9 standardized Lv 1 base weapons in the Vault, with fixed Workshop Equip dropdowns and live loadout sync." },
            new[] { "v31.0 · Combat, HUD & Party Polish", "Center-locked crosshair, ally targeting (HEAL LOCK) for the Med-Beam, bottom Pilot XP bar in 1st & 3rd person, prominent Dynamic Event banners, right-center Party HUD, bright real-player beacons, and theme-clean station art." },
            new[] { "v30.0 · PvP Menu, Visible Beams & Hitboxes", "Added the [V] PvP menu tab, visible remote players' Pulse & Mining Lasers, starter bots in Solara Belt, War Thunder / Star Citizen blended flight cursor, and fixed QCS Wayfarer & Black Crown hitboxes." },
        };
        public const string ThanksNote = "Thanks for flying with us. Use Feedback to report a problem or suggest a change.";
    }
}
