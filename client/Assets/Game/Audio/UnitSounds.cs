using Pantheon.Client.Units;
using Pantheon.Sim.Data;

namespace Pantheon.Client.Audio
{
    /// <summary>What a unit sounds like: its attack, what its shots do where they land, its ability and its death.</summary>
    public static class UnitSounds
    {
        /// <param name="shot">The projectile it fires, or null for an attack up close.</param>
        public static string Attack(GameData data, string unit, string shot)
        {
            if (shot != null) return Shot(shot);
            switch (unit)
            {
                case "baby_blue_dragon": case "rune_dragon": case "king_black_dragon": case "camp_elvarg": case "vorkath": return "dragon";
                case "torag": case "verac": case "saradomin_priest": case "cyclops": case "abbot_langley": return "crush";
                case "dharok": case "mercenary_axeman": case "barbarian": case "black_guard": case "black_guard_berserker": case "camp_magic_axe": return "axe";
                case "commander_zilyana": case "vannaka": case "general_khazard": case "fremennik_warrior": return "greatsword";
                case "guthan": case "flight_kilisa": case "elf_warrior": case "justiciar_zachariah": case "thief": return "stab";
                case "bloodveld": return "bloodveld";
                case "basilisk": return "basilisk";
                case "gargoyle": return "gargoyle";
                case "abyssal_demon": return "abyssal";
                case "callisto": return "bear";
                case "camp_bat": return "bat";
                case "camp_ghost": case "camp_shade": return "ghost";
                case "kalphite_queen": case "camp_scarab": return "kalphite";
                case "khazard_scorpion": return "scorpion";
                case "cerberus": case "revenant_hellhound": case "camp_shadow_hound": case "camp_jackal": case "camp_ice_wolf": return "hound";
                case "vyrewatch": case "vanstrom_klause": case "camp_drakan": case "camp_dessous": return "vampire";
            }
            if (unit.Contains("spider")) return "spider";
            if (unit.Contains("werewolf")) return "werewolf";
            if (unit.Contains("troll")) return "troll";
            if (unit.Contains("tzhaar") || unit.Contains("tztok")) return "tzhaar";
            if (unit.Contains("skeleton")) return "skeleton";
            if (unit.Contains("giant") && !unit.Contains("rat")) return "giant";
            if (unit.Contains("goblin")) return "goblin";
            var def = data.HasUnit(unit) ? data.Unit(unit) : null;
            if (def == null) return "slash";
            switch (def.Kin)
            {
                case "demon": return "demon";
                case "giant": return "giant";
                case "goblinoid": return "goblin";
            }
            if (def.Classes.Contains("beast")) return "bite";
            if (def.Classes.Contains("brute")) return "crush";
            if (def.Classes.Contains("rogue")) return "stab";
            if (def.Classes.Contains("berserker")) return "axe";
            if (def.Classes.Contains("priest") || def.Classes.Contains("mage")) return "crush"; // a staff
            return "slash";
        }

        private static string Shot(string shot)
        {
            switch (shot)
            {
                case "arrow": return "bow";
                case "crossbow_bolt": case "ballista_bolt": return "crossbow";
                case "crystal_arrow": return "crystal_bow";
                case "eagle_spear": return "sky_spear";
                case "eagle_bolt": case "kree_wind": case "kree_magic": return "sky";
                case "lion_bolt": return "holy";
                case "fireball": case "demon_bolt": case "unholy_bolt": return "unholy";
                case "steelwill_bolt": case "grimspike_bolt": return "warmagic";
                case "tzhaar_ring": return "tzhaar_ring";
                case "jad_fire": return "dragonfire";
                case "dagannoth_spine": case "kalphite_bolt": case "vorkath_ranged": return "spines";
                case "cannonball": return "cannon";
                case "magic_dart": return "dart";
                case "entangle": return "entangle";
                case "basilisk_zap": return "spectre";
                case "gnomeball": case "troll_rock": case "archaeologist_book": return "thrown";
            }
            if (shot.Contains("smoke")) return "smoke";
            if (shot.Contains("shadow")) return "shadow";
            if (shot.Contains("blood")) return "blood";
            if (shot.StartsWith("dragon_") || shot.StartsWith("vorkath")) return "dragonfire";
            if (shot.Contains("ice")) return "ice";
            if (shot.Contains("fire")) return "fire";
            if (shot.Contains("wind")) return "wind";
            return "dark";
        }

        /// <summary>Where a shot lands. Arrows and blades have none: the attack itself is enough.</summary>
        public static string Landing(string shot)
        {
            if (shot == null) return null;
            switch (Shot(shot))
            {
                case "wind": return "wind_hit";
                case "fire": return "fire_hit";
                case "smoke": return "smoke_hit";
                case "shadow": return "shadow_hit";
                case "blood": return "blood_hit";
                case "ice": return "ice_hit";
                case "sky": return "sky_hit";
                case "unholy": return "unholy_hit";
                case "warmagic": return "warmagic_hit";
                case "dart": return "dart_hit";
                default: return null;
            }
        }

        public static string Cast(GameData data, string unit, string shot)
        {
            if (shot != null) return Shot(shot);
            var def = data.HasUnit(unit) ? data.Unit(unit) : null;
            if (def == null) return "special";
            if (def.Classes.Contains("priest")) return "heal";
            if (def.Classes.Contains("mage")) return Shot(UnitModels.Projectile(data, unit) ?? "curse");
            if (def.Classes.Contains("ranger")) return "darkbow";
            if (def.Classes.Contains("commander")) return "boost";
            if (def.Classes.Contains("beast")) return "bite";
            return "special";
        }

        public static string Death(GameData data, string unit)
        {
            if (unit.Contains("dragon") || unit == "vorkath" || unit == "zorgoth" || unit == "camp_elvarg") return "die_dragon";
            if (unit.Contains("tzhaar") || unit.Contains("tztok")) return "die_tzhaar";
            if (unit.Contains("kalphite") || unit.Contains("scarab")) return "die_kalphite";
            if (unit.Contains("vyre") || unit.Contains("vanstrom") || unit.Contains("drakan") || unit == "camp_dessous") return "die_vampire";
            if (unit.Contains("ghost") || unit.Contains("shade") || unit.Contains("spectre")) return "die_ghost";
            if (unit.Contains("skeleton") || unit.Contains("zombie") || unit.Contains("mummy") || unit.Contains("ghoul")) return "die_undead";
            if (unit.Contains("goblin") || unit == "imp") return "die_goblin";
            if (unit.Contains("demon")) return "die_demon";
            if (unit.Contains("giant") || unit.Contains("troll")) return "die_giant";
            if (unit == "dwarf_cannon" || unit == "camp_torch" || unit == "camp_brazier" || unit == "camp_cart") return "shield_break";
            var def = data.HasUnit(unit) ? data.Unit(unit) : null;
            switch (def?.Kin)
            {
                case "undead": return "die_undead";
                case "demon": return "die_demon";
                case "giant": return "die_giant";
                case "goblinoid": return "die_goblin";
                case "winged": return "die_winged";
            }
            return def != null && def.Classes.Contains("beast") ? "die_beast" : "die_human";
        }
    }
}
