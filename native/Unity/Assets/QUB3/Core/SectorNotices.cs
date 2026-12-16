using System;

namespace Qub3.Native
{
    // Presentation strings and tiny state machines ported from public/_partB.js startMatch/snap
    // (presence text, leave-button note, sector HUD tag, Drift "Under fire" tool drop).
    public static class SectorNotices
    {
        public static string Presence(string mode)
        {
            switch (mode)
            {
                case "hub": return "Hanging out at the Hub";
                case "quarry": return "Mining in Haven";
                case "haven": return "Patrolling Solara Belt";
                case "abyss": return "Drifting in Velvet Abyss";
                case "drift": return "Hunting pirates in the Drift";
                case "foundry": return "Smelting ore in The Foundry";
                case "reach": return "Salvaging in Shattered Reach";
                case "rim": return "Risking it all in Black Rim";
                default: return null;
            }
        }

        // Source #leavenote/leave button text for a sector.
        public static string LeaveLabel(string sector)
        {
            switch (sector)
            {
                case "rim": return "Log off in Black Rim (your ship stays in space for 60 s)";
                case "abyss": return "Leave Velvet Abyss";
                case "drift": return "Leave the Drift";
                case "foundry": return "Leave The Foundry";
                case "reach": return "Leave Shattered Reach";
                case "hub": return "Leave The Hub (your cargo is kept)";
                case "quarry": return "Leave Haven (your cargo is kept)";
                case "haven": return "Leave Solara Belt (your cargo is kept)";
                default: return null;
            }
        }

        // Source #hud.safe / #hud.pvp classes: pve=false sectors are safe, rim is open PvP.
        public static bool IsSafe(string sector) => sector == "hub" || sector == "quarry";
        public static bool IsPvp(string sector) => sector == "crucible";

        public static string HudTag(string sector)
        {
            switch (sector)
            {
                case "hub": return "SAFE STATION";
                case "quarry": return "PEACEFUL MINING · T1–T3 ORES · NO ENEMIES";
                case "haven": return "LV 1–10 · ITEMS KEPT ON DEATH";
                case "abyss": return "LV 10–20 · ITEMS KEPT ON DEATH";
                case "drift": return "LV 20–30 · ITEMS KEPT ON DEATH";
                case "foundry": return "LV 30–40 · ITEMS KEPT ON DEATH";
                case "reach": return "LV 40–50 · ITEMS KEPT ON DEATH";
                case "rim": return "LV 50–60 · ENDGAME · ITEMS KEPT";
                case "crucible": return "WARFRONT PVP · 2-TEAM AUTO-BALANCED";
                default: return null;
            }
        }

        public static string ScoreboardTitle(string sector) =>
            sector == "crucible" ? "The Crucible · Solaris vs Obsidian" : null;

        public const string UnderFireTitle = "Under fire";
        public const string UnderFireDetail = "Weapons online. T switches back to tools.";
        public const double UnderFireSeconds = 2.2;

        // Source snap(): in Drift tool mode, any drop in own hp+shield below the last total
        // (>1) while alive leaves tool mode. hpTot always updates.
        public sealed class UnderFireTracker
        {
            double? last;
            public void Reset() { last = null; }
            public bool Observe(string sector, bool toolMode, bool alive, double hpTot)
            {
                bool fire = toolMode && (sector == "abyss" || sector == "drift" || sector == "foundry" || sector == "reach") && alive && last.HasValue && hpTot < last.Value - 1;
                last = hpTot;
                return fire;
            }
        }
    }
}
