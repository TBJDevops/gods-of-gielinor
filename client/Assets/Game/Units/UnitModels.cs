using System.Collections.Generic;
using Pantheon.Client.Osrs;
using Pantheon.Sim.Data;
using UnityEngine;

namespace Pantheon.Client.Units
{
    /// <summary>How units look and what their attacks and abilities show. Ids match /data and tools/osrs-export/skin.ron.</summary>
    public static class UnitModels
    {
        /// <summary>
        /// Size on the board, as a multiple of the size in OSRS. Monsters keep their stature: an imp is knee-high, giants and
        /// bodyguards tower over people, and the King Black Dragon covers several hexes. Anything not listed is <see cref="People"/>.
        /// </summary>
        private static readonly Dictionary<string, float> Sizes = new Dictionary<string, float>
        {
            ["imp"] = 1.35f, // smaller than this it can't be read
            ["goblin"] = 1.15f,
            ["basilisk"] = 1.25f,
            ["vannaka"] = 1.22f, // champions stand out
            ["bloodveld"] = 1.12f,
            ["gargoyle"] = 1.0f,
            ["dark_beast"] = 1.2f,
            ["justiciar_zachariah"] = 0.95f,
            ["zakln_gritch"] = 1.1f,
            ["tstanon_karlak"] = 1.0f,
            ["growler"] = 0.95f,
            ["commander_zilyana"] = 1.0f,
            ["balfrug_kreeyath"] = 1.0f,
            ["kril_tsutsaroth"] = 0.8f, // the generals are huge in their own rooms already
            // Bandos
            ["hobgoblin"] = 1.3f,
            ["goblin_priest"] = 1.15f,
            ["ork_warrior"] = 1.12f,
            ["cyclops"] = 1.0f,
            ["sergeant_strongstack"] = 1.18f,
            ["sergeant_steelwill"] = 1.12f,
            ["sergeant_grimspike"] = 1.18f,
            ["general_graardor"] = 0.95f,
            // Zaros
            ["blood_reaver"] = 1.0f,
            ["nex"] = 1.12f,
            // Armadyl: their models hover well above the ground
            ["armadyl_ranger"] = 0.95f,
            ["armadyl_warrior"] = 0.95f,
            ["armadyl_mage"] = 0.95f,
            ["wingman_skree"] = 1.0f,
            ["flight_kilisa"] = 1.0f,
            ["flockleader_geerin"] = 1.0f,
            ["kreearra"] = 0.62f,
            // No god
            ["moss_giant"] = 1.08f,
            ["corporeal_beast"] = 0.7f,
            // Champions and followers
            ["general_khazard"] = 1.2f,
            ["khazard_scorpion"] = 0.85f,
            ["khazard_ogre"] = 1.2f,
            ["bouncer"] = 1.3f,
            ["dharok"] = 1.2f,
            ["crypt_spider"] = 1.25f,
            ["commander_montai"] = 1.35f,
            ["tortoise_archer"] = 1.2f, // gnomes stay shorter than people
            ["tortoise_mage"] = 1.2f,
            ["tortoise_driver"] = 1.2f,
            ["hazelmere"] = 1.25f,
            ["terrorbird_rider"] = 1.08f,
            ["battle_tortoise"] = 1.0f,
            ["lucien"] = 1.15f,
            ["tormented_demon"] = 0.85f,
            // Factions
            ["baby_blue_dragon"] = 1.0f,
            ["rune_dragon"] = 0.75f,
            ["zorgoth"] = 1.0f,
            ["vorkath"] = 0.58f, // seven tiles long in OSRS
            ["revenant_hellhound"] = 0.95f,
            ["callisto"] = 0.85f,
            ["chaos_elemental"] = 0.9f,
            ["captain_rovin"] = 1.22f,
            ["king_roald"] = 1.25f,
            ["werewolf"] = 1.1f,
            ["vanstrom_klause"] = 1.25f,
            ["verzik_vitur"] = 0.52f,
            ["dagannoth"] = 1.1f,
            ["koschei"] = 1.25f,
            ["brundt"] = 1.27f,
            ["locust_rider"] = 1.1f,
            ["kalphite_queen"] = 0.75f,
            ["kalphite_queen_airborne"] = 0.62f,
            ["tzhaar_xil"] = 1.0f,
            ["tzhaar_ket"] = 1.0f,
            ["tzhaar_mej"] = 1.0f,
            ["tztok_jad"] = 0.54f,
            ["arianwyn"] = 1.25f,
            ["crystalline_hunllef"] = 0.6f,
            ["black_guard"] = 1.25f, // dwarves and gnomes stay shorter than people
            ["drunken_dwarf"] = 1.25f,
            ["black_guard_berserker"] = 1.25f,
            ["commander_veldaban"] = 1.35f,
            ["dwarf_cannon"] = 1.0f,
            ["gnome_guard"] = 1.2f,
            ["blurberry"] = 1.2f,
            ["gnome_baller"] = 1.2f,
            ["king_narnode"] = 1.3f,
            // Monsters
            ["aviansie"] = 0.95f,
            ["hill_giant"] = 1.2f,
            ["king_black_dragon"] = 1.5f,
            ["giant_rat"] = 0.9f,
            ["giant_spider"] = 1.25f,
            ["ice_troll"] = 1.3f,
            ["lesser_demon"] = 1.15f,
            ["abyssal_demon"] = 1.35f,
            ["giant_mole"] = 1.5f,
            ["cerberus"] = 0.85f,
        };

        private const float People = 1.08f;

        public static float SizeOf(string unitId) => Sizes.TryGetValue(unitId, out var s) || CampaignModels.Sizes.TryGetValue(unitId, out s) ? s : People;

        /// <summary>Big enough to shake the ground when it lands a hit or falls.</summary>
        public static bool IsHuge(string unitId) => Huge.Contains(unitId) || CampaignModels.Huge.Contains(unitId);

        private static readonly HashSet<string> Huge = new HashSet<string>
        {
            "king_black_dragon", "giant_mole", "cerberus", "hill_giant", "moss_giant", "cyclops", "general_graardor", "kril_tsutsaroth",
            "kreearra", "corporeal_beast", "battle_tortoise", "tormented_demon",
            "rune_dragon", "vorkath", "callisto", "verzik_vitur", "kalphite_queen", "kalphite_queen_airborne", "tztok_jad", "crystalline_hunllef",
        };

        public static bool IsBoss(string unitId) => unitId == "king_black_dragon" || unitId == "giant_mole" || unitId == "cerberus" || CampaignModels.Bosses.Contains(unitId);

        /// <summary>The Mahjarrat have no falling animation: they teleport away when beaten.</summary>
        public static bool Vanishes(string unitId) => unitId == "general_khazard" || unitId == "hazeel" || unitId == "azzanadra" || unitId == "lucien";

        private const float Hover = 0.4f;

        /// <summary>How far to lower a flying creature: left where its model has it, it seems to stand a hex further on.</summary>
        public static float Lower(OsrsModel m, float size) => Mathf.Max(0, m.Feet * size - Hover);

        /// <summary>How much to shrink a big creature on the board: past about a hex, only half of the extra size is kept, so its
        /// neighbours stay in sight. Bosses fight on the far side with room around them and keep their size.</summary>
        private static float Fit(string unitId, float wide, float tall)
        {
            if (IsBoss(unitId)) return 1f;
            float Ease(float v, float from) => v <= from ? 1f : (from + (v - from) * 0.5f) / v;
            return Mathf.Min(Ease(wide, 1.8f), Ease(tall, 2.2f));
        }

        /// <summary>For pictures: scales everything to about the same size.</summary>
        public static float PortraitScale(OsrsModel m)
        {
            var b = m.Bounds;
            float tall = b.max.y, wide = Mathf.Max(b.size.x, b.size.z);
            float s = 0.92f;
            if (tall < 1.1f && wide < 1.4f) s = Mathf.Min(1.25f, 1.1f / tall);
            return Mathf.Min(s, 2.3f / tall, (wide > 4f ? 2.7f : 1.9f) / wide);
        }

        /// <summary>Creates the view for a unit: its OSRS model if exported, otherwise a capsule in its god's colour.</summary>
        public static UnitView Create(GameData data, string unitId, int star, Transform parent)
        {
            var go = new GameObject(unitId);
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<UnitView>();
            var model = OsrsFiles.Model("model.unit." + unitId);
            if (model != null)
            {
                float size = SizeOf(unitId);
                size *= Fit(unitId, Mathf.Max(model.Bounds.size.x, model.Bounds.size.z) * size, model.Bounds.max.y * size - Lower(model, size));
                float lower = Lower(model, size);
                model.Floor = lower / size;
                var body = OsrsBody.Create(model, go.transform);
                body.transform.localScale = Vector3.one * size;
                body.transform.localPosition = Vector3.down * lower;
                view.Init(data, unitId, star, body.gameObject, model.Bounds.max.y * size - lower, Mathf.Max(model.Bounds.size.x, model.Bounds.size.z) * size, body);
                return view;
            }
            var capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "Body";
            capsule.transform.SetParent(go.transform, false);
            capsule.transform.localScale = new Vector3(0.55f, 0.5f, 0.55f);
            capsule.transform.localPosition = new Vector3(0, 0.5f, 0);
            Look.Tint(capsule, Look.UnitColor(data, unitId));
            view.Init(data, unitId, star, capsule, 1.0f, 0.6f, null);
            return view;
        }

        /// <summary>Seconds between basic attacks at base attack speed (buffs aren't in the log, so this is a guide).</summary>
        public static float AttackInterval(GameData data, string unitId) =>
            1000f / Mathf.Max(100, data.HasUnit(unitId) ? data.Unit(unitId).Stats.AttackSpeedPm : 700);

        /// <summary>What a ranged unit's basic attack sends, or null for melee.</summary>
        public static string Projectile(GameData data, string unitId)
        {
            if (!data.HasUnit(unitId)) return null;
            var def = data.Unit(unitId);
            if (def.Stats.Range <= 1) return null;
            if (CampaignModels.Projectiles.TryGetValue(unitId, out var thrown)) return thrown;
            switch (unitId)
            {
                case "zakln_gritch": return "demon_bolt";
                case "aberrant_spectre": return "basilisk_zap";
                case "aviansie": return "wind_strike";
                case "growler": return "lion_bolt";
                case "balfrug_kreeyath": return "fireball";
                case "sergeant_steelwill": return "steelwill_bolt";
                case "sergeant_grimspike": return "grimspike_bolt";
                case "fumus": return "smoke_orb";
                case "umbra": return "shadow_orb";
                case "cruor": return "blood_orb";
                case "glacies": return "ice_orb";
                case "nex": return "shadow_orb";
                case "azzanadra": case "hazeel": case "lucien": return "mahjarrat_bolt";
                case "armadyl_ranger": case "flockleader_geerin": return "eagle_spear";
                case "armadyl_mage": case "wingman_skree": return "eagle_bolt";
                case "kreearra": return "kree_wind";
                case "karil": return "crossbow_bolt";
                case "ahrim": return "fire_strike";
                case "wise_old_man": return "wind_surge";
                case "zorgoth": return "dragon_fire";
                case "vorkath": return "vorkath_ranged";
                case "crazy_archaeologist": return "archaeologist_book";
                case "chaos_elemental": return "chaos_bolt";
                case "verzik_vitur": return "verzik_bolt";
                case "dagannoth": return "dagannoth_spine";
                case "high_priest_of_scabaras": return "scarab";
                case "kalphite_queen": case "kalphite_queen_airborne": return "kalphite_bolt";
                case "tzhaar_xil": return "tzhaar_ring";
                case "tzhaar_mej": return "fire_strike";
                case "tztok_jad": return "jad_fire";
                case "iorwerth_archer": case "arianwyn": return "crystal_arrow";
                case "elf_warrior": return null; // a halberd reaches two hexes
                case "crystalline_hunllef": return "hunllef_magic";
                case "dwarf_cannon": return "cannonball";
                case "king_black_dragon": return Breaths[_breath++ % Breaths.Length];
            }
            if (def.Classes.Contains("ranger")) return "arrow";
            return def.Domains.Contains("chaos") || unitId == "dark_wizard" ? "fire_strike" : "wind_strike";
        }

        private static readonly string[] Breaths = { "dragon_fire", "dragon_toxic", "dragon_fire", "dragon_ice", "dragon_fire", "dragon_shock" };
        private static int _breath;

        /// <summary>What a projectile leaves where it lands.</summary>
        public static string Impact(string projectile)
        {
            if (projectile != null && CampaignModels.Impacts.TryGetValue(projectile, out var hit)) return hit;
            switch (projectile)
            {
                case "wind_strike": return "wind_hit";
                case "fire_strike": return "fire_hit";
                case "unholy_bolt": return "unholy_magic";
                case "dragon_fire": case "dragon_shock": return "fire_blast";
                case "dragon_ice": return "ice_hit";
                case "dragon_toxic": case "smoke_orb": return "smoke";
                case "lion_bolt": return "lion_hit";
                case "fireball": return "demon_fire";
                case "steelwill_bolt": return "steelwill_hit";
                case "shadow_orb": return "shadow";
                case "blood_orb": return "blood";
                case "ice_orb": return "ice_hit";
                case "mahjarrat_bolt": return "mahjarrat_hit";
                case "wind_surge": return "wind_surge_hit";
                case "eagle_bolt": return "wind_hit";
                case "tormented_bolt": return "tormented_hit";
                case "magic_dart": return "magic_dart_hit";
                case "entangle": return "entangle_hit";
                case "vorkath_fire": case "jad_fire": return "fire_blast";
                case "archaeologist_book": return "fire_hit";
                case "chaos_bolt": return "chaos_hit";
                case "verzik_blood": return "verzik_blood_hit";
                case "hunllef_magic": return "hunllef_magic_hit";
                case "cannonball": return "puff";
                case "curse": return "curse_hit";
                default: return null;
            }
        }

        /// <summary>The light a projectile gives off.</summary>
        public static Color Glow(string projectile)
        {
            if (projectile != null && CampaignModels.Glows.TryGetValue(projectile, out var light)) return light;
            switch (projectile)
            {
                case "arrow": case "crossbow_bolt": case "eagle_spear": case "grimspike_bolt": case "troll_rock": case "ballista_bolt":
                case "dagannoth_spine": case "cannonball": case "gnomeball": case "archaeologist_book":
                    return new Color(1f, 0.95f, 0.8f, 1f);
                case "wind_strike": case "wind_surge": case "eagle_bolt": case "kree_wind": case "kree_magic": case "lion_bolt":
                    return new Color(0.75f, 0.9f, 1f);
                case "dragon_ice": case "ice_orb": case "snowball": case "magic_dart": case "verzik_bolt": case "kalphite_bolt":
                case "crystal_arrow": case "hunllef_magic":
                    return new Color(0.45f, 0.8f, 1f);
                case "dragon_toxic": case "basilisk_zap": case "entangle": case "steelwill_bolt": case "vorkath_ranged": case "scarab": return new Color(0.45f, 1f, 0.3f);
                case "smoke_orb": return new Color(0.75f, 0.75f, 0.7f);
                case "blood_orb": case "verzik_blood": return new Color(1f, 0.12f, 0.1f);
                case "shadow_orb": case "mahjarrat_bolt": case "corp_core": case "curse": case "chaos_bolt": return new Color(0.6f, 0.35f, 1f);
                case "dragon_shock": return new Color(0.75f, 0.7f, 1f);
                default: return new Color(1f, 0.42f, 0.12f);
            }
        }

        /// <summary>Graphics for an ability: on the caster, and on each unit it hits or heals.</summary>
        public struct AbilityFx
        {
            public string Caster, Hit, Projectile;
            /// <summary>A shockwave of this radius around the caster, shaking the view.</summary>
            public float Slam;
        }

        private static readonly Dictionary<string, AbilityFx> Fx = new Dictionary<string, AbilityFx>
        {
            ["holy_shield"] = new AbilityFx { Caster = "holy_shield" },
            ["blessed_arrow"] = new AbilityFx { Projectile = "arrow", Hit = "saradomin_lightning" },
            ["saradomin_strike"] = new AbilityFx { Caster = "holy_magic", Hit = "saradomin_lightning" },
            ["unicorn_charge"] = new AbilityFx { Hit = "saradomin_lightning" },
            ["zealots_slam"] = new AbilityFx { Caster = "warhammer", Slam = 2.6f },
            ["monastery_blessing"] = new AbilityFx { Hit = "heal" },
            ["blood_frenzy"] = new AbilityFx { Caster = "blood" },
            ["unholy_volley"] = new AbilityFx { Projectile = "arrow", Hit = "zamorak_flame" },
            ["imp_ambush"] = new AbilityFx { Caster = "abyssal_teleport" },
            ["dark_prayer"] = new AbilityFx { Caster = "unholy_power", Hit = "heal" },
            ["demonic_barrage"] = new AbilityFx { Projectile = "unholy_bolt", Hit = "zamorak_flame" },
            ["infernal_command"] = new AbilityFx { Caster = "demon_fire", Slam = 2.4f },
            ["slayers_cleave"] = new AbilityFx { Caster = "two_handed", Slam = 2.0f },
            ["petrifying_gaze"] = new AbilityFx { Projectile = "basilisk_zap" },
            ["slayer_supplies"] = new AbilityFx { Hit = "heal" },
            ["stone_skin"] = new AbilityFx { Caster = "holy_shield" },
            ["slayer_tactics"] = new AbilityFx { Caster = "claws" },
            ["foul_stench"] = new AbilityFx { Projectile = "basilisk_zap", Hit = "smoke" },
            ["beast_charge"] = new AbilityFx { Slam = 2.2f },
            ["holy_roar"] = new AbilityFx { Caster = "lion_magic", Projectile = "lion_bolt", Hit = "lion_hit" },
            ["light_of_saradomin"] = new AbilityFx { Caster = "chain_light", Hit = "saradomin_lightning", Slam = 2.4f },
            ["hellfire"] = new AbilityFx { Projectile = "fireball", Hit = "demon_fire" },
            ["prayer_smash"] = new AbilityFx { Caster = "unholy_power", Hit = "zamorak_flame", Slam = 2.8f },
            ["war_cry"] = new AbilityFx { Caster = "war_blade" },
            ["gods_mercy"] = new AbilityFx { Caster = "steelwill_cast", Hit = "heal" },
            ["heavy_blow"] = new AbilityFx { Caster = "warhammer" },
            ["cyclops_stomp"] = new AbilityFx { Slam = 2.2f },
            ["withering_curse"] = new AbilityFx { Caster = "steelwill_cast", Projectile = "steelwill_bolt", Hit = "vulnerability_hit" },
            ["flurry"] = new AbilityFx { Caster = "claws" },
            ["skewer_shot"] = new AbilityFx { Caster = "grimspike_cast", Projectile = "grimspike_bolt" },
            ["generals_slam"] = new AbilityFx { Caster = "war_blade", Slam = 3.4f },
            ["deathless_ward"] = new AbilityFx { Caster = "shadow" },
            ["blood_bite"] = new AbilityFx { Hit = "blood" },
            ["smoke_barrage"] = new AbilityFx { Projectile = "smoke_orb", Hit = "smoke" },
            ["shadow_barrage"] = new AbilityFx { Projectile = "shadow_orb", Hit = "shadow" },
            ["blood_barrage"] = new AbilityFx { Projectile = "blood_orb", Hit = "blood" },
            ["ice_barrage"] = new AbilityFx { Projectile = "ice_orb", Hit = "ice_hit" },
            ["judgement_of_zaros"] = new AbilityFx { Projectile = "mahjarrat_bolt", Hit = "mahjarrat_hit" },
            ["ancient_magicks"] = new AbilityFx { Projectile = "shadow_orb", Hit = "shadow" },
            ["guardians_oath"] = new AbilityFx { Caster = "eagle_blade", Hit = "holy_shield" },
            ["piercing_bolt"] = new AbilityFx { Projectile = "eagle_spear" },
            ["wing_buffet"] = new AbilityFx { Caster = "eagle_magic", Hit = "wind_hit", Slam = 2.0f },
            ["updraft"] = new AbilityFx { Caster = "eagle_magic", Hit = "heal" },
            ["howling_gale"] = new AbilityFx { Projectile = "eagle_bolt", Hit = "wind_wave_hit" },
            ["death_from_above"] = new AbilityFx { Caster = "eagle_blade", Slam = 1.8f },
            ["feather_storm"] = new AbilityFx { Projectile = "eagle_spear" },
            ["whirlwind"] = new AbilityFx { Projectile = "kree_magic", Hit = "wind_wave_hit" },
            ["herbal_brew"] = new AbilityFx { Hit = "heal" },
            ["pickpocket"] = new AbilityFx { Caster = "puff" },
            ["reassemble"] = new AbilityFx { Caster = "puff_huge" },
            ["battle_rage"] = new AbilityFx { Caster = "blood" },
            ["mossy_slam"] = new AbilityFx { Hit = "entangle_hit", Slam = 2.2f },
            ["slayers_dart"] = new AbilityFx { Projectile = "magic_dart", Hit = "magic_dart_hit" },
            ["old_tricks"] = new AbilityFx { Hit = "saradomin_lightning" },
            ["dark_core"] = new AbilityFx { Caster = "corp_stomp", Projectile = "corp_core", Slam = 3.0f },
            ["warlords_fury"] = new AbilityFx { Caster = "unholy_magic", Hit = "mahjarrat_hit", Slam = 2.0f },
            ["close_ranks"] = new AbilityFx { Caster = "holy_shield" },
            ["venomous_sting"] = new AbilityFx { Hit = "poison" },
            ["club_swing"] = new AbilityFx { Caster = "warhammer", Slam = 2.2f },
            ["rallying_blow"] = new AbilityFx { Caster = "two_handed", Hit = "heal" },
            ["savage_pounce"] = new AbilityFx { Hit = "blood", Slam = 1.8f },
            ["hazeels_rite"] = new AbilityFx { Projectile = "mahjarrat_bolt", Hit = "blood" },
            ["wretched_strength"] = new AbilityFx { Caster = "two_handed", Slam = 1.8f },
            ["sticky_web"] = new AbilityFx { Hit = "web" },
            ["corruption"] = new AbilityFx { Hit = "torag", Slam = 1.8f },
            ["defiler"] = new AbilityFx { Hit = "verac" },
            ["tainted_bolts"] = new AbilityFx { Projectile = "crossbow_bolt", Hit = "karil" },
            ["infestation"] = new AbilityFx { Hit = "guthan" },
            ["blighted_aura"] = new AbilityFx { Hit = "ahrim" },
            ["hold_the_line"] = new AbilityFx { Caster = "two_handed", Hit = "holy_shield" },
            ["split_shot"] = new AbilityFx { Projectile = "arrow" },
            ["peck_and_run"] = new AbilityFx { Caster = "puff" },
            ["entangle"] = new AbilityFx { Projectile = "entangle", Hit = "entangle_hit" },
            ["decoy"] = new AbilityFx { Caster = "puff_huge" },
            ["ancient_wisdom"] = new AbilityFx { Caster = "heal_group", Hit = "heal" },
            ["withdraw"] = new AbilityFx { Caster = "holy_shield" },
            ["staff_of_armadyl"] = new AbilityFx { Projectile = "mahjarrat_bolt", Hit = "mahjarrat_hit" },
            ["dirty_fighting"] = new AbilityFx { Caster = "claws" },
            ["enfeeble"] = new AbilityFx { Projectile = "curse", Hit = "enfeeble_hit" },
            ["wall_of_fire"] = new AbilityFx { Caster = "fire_blast", Hit = "fire_hit" },
            ["stolen_secrets"] = new AbilityFx { Projectile = "curse", Hit = "weaken_hit" },
            ["black_guard"] = new AbilityFx { Caster = "vengeance" },
            ["tormented_fire"] = new AbilityFx { Caster = "tormented_shield", Projectile = "tormented_bolt", Hit = "tormented_hit" },
            // Factions
            ["growth_spurt"] = new AbilityFx { Caster = "heal" },
            ["runic_discharge"] = new AbilityFx { Caster = "electro_vortex", Hit = "saradomin_lightning", Slam = 2.2f },
            ["dragonkin_fire"] = new AbilityFx { Projectile = "dragon_fire", Hit = "fire_blast" },
            ["deadly_firebomb"] = new AbilityFx { Projectile = "vorkath_fire", Hit = "fire_blast" },
            ["tele_block"] = new AbilityFx { Hit = "tele_block" },
            ["rain_of_knowledge"] = new AbilityFx { Projectile = "archaeologist_book", Hit = "fire_hit" },
            ["callistos_roar"] = new AbilityFx { Caster = "puff_huge", Slam = 2.8f },
            ["primal_chaos"] = new AbilityFx { Caster = "chaos_cast", Projectile = "chaos_bolt", Hit = "chaos_hit" },
            ["shield_wall"] = new AbilityFx { Hit = "holy_shield" },
            ["essence_teleport"] = new AbilityFx { Caster = "curse_cast", Hit = "puff_huge" },
            ["captains_orders"] = new AbilityFx { Caster = "two_handed" },
            ["royal_decree"] = new AbilityFx { Hit = "holy_shield" },
            ["rend"] = new AbilityFx { Hit = "blood" },
            ["blood_tithe"] = new AbilityFx { Projectile = "blood_orb", Hit = "blood" },
            ["darkness"] = new AbilityFx { Hit = "vanstrom_lightning" },
            ["crimson_tornadoes"] = new AbilityFx { Projectile = "verzik_blood", Hit = "verzik_blood_hit" },
            ["glory_strike"] = new AbilityFx { Caster = "warhammer" },
            ["spine_volley"] = new AbilityFx { Projectile = "dagannoth_spine" },
            ["trial_of_combat"] = new AbilityFx { Caster = "two_handed" },
            ["toast_to_the_fallen"] = new AbilityFx { Caster = "beer", Hit = "heal" },
            ["sandstorm"] = new AbilityFx { Caster = "puff_huge", Slam = 1.8f },
            ["scarab_swarm"] = new AbilityFx { Projectile = "scarab", Hit = "poison" },
            ["hop_and_shoot"] = new AbilityFx { Projectile = "arrow", Hit = "poison" },
            ["kalphite_barbs"] = new AbilityFx { Projectile = "kalphite_barb" },
            ["obsidian_ring"] = new AbilityFx { Projectile = "tzhaar_ring" },
            ["obsidian_maul"] = new AbilityFx { Caster = "warhammer", Slam = 1.6f },
            ["molten_blessing"] = new AbilityFx { Hit = "tzhaar_heal" },
            ["jads_wrath"] = new AbilityFx { Projectile = "jad_fire", Hit = "fire_blast" },
            ["long_shot"] = new AbilityFx { Projectile = "crystal_arrow" },
            ["crystal_halberd"] = new AbilityFx { Caster = "claws" },
            ["crystal_song"] = new AbilityFx { Hit = "hunllef_magic_hit" },
            ["crystal_tornadoes"] = new AbilityFx { Projectile = "hunllef_magic", Hit = "hunllef_magic_hit" },
            ["dwarven_steel"] = new AbilityFx { Caster = "holy_shield" },
            ["have_a_kebab"] = new AbilityFx { Projectile = "kebab", Hit = "heal" },
            ["whirling_axe"] = new AbilityFx { Caster = "warhammer", Slam = 1.8f },
            ["fire_at_will"] = new AbilityFx { Caster = "cannon_blast" },
            ["hit_and_hide"] = new AbilityFx { Caster = "puff" },
            ["blurberry_special"] = new AbilityFx { Projectile = "beer", Hit = "heal" },
            ["pass_and_tackle"] = new AbilityFx { Projectile = "gnomeball", Hit = "puff" },
            ["roots_of_the_grand_tree"] = new AbilityFx { Projectile = "entangle", Hit = "entangle_hit" },
            ["granite_shot"] = new AbilityFx { Caster = "cannon_blast", Projectile = "cannonball", Hit = "puff_huge" },
            // Monsters
            ["goblin_rage"] = new AbilityFx { Caster = "blood" },
            ["gnaw"] = new AbilityFx { Hit = "blood" },
            ["dark_curse"] = new AbilityFx { Projectile = "curse", Hit = "curse_hit" },
            ["spider_bite"] = new AbilityFx { Hit = "poison" },
            ["cow_kick"] = new AbilityFx { Hit = "puff" },
            ["gust_of_wind"] = new AbilityFx { Projectile = "wind_strike", Hit = "wind_hit" },
            ["ground_pound"] = new AbilityFx { Slam = 2.6f },
            ["rock_throw"] = new AbilityFx { Projectile = "troll_rock", Hit = "puff" },
            ["demon_fireball"] = new AbilityFx { Projectile = "fireball", Hit = "demon_fire" },
            ["abyssal_leap"] = new AbilityFx { Caster = "abyssal_teleport" },
            ["burrow"] = new AbilityFx { Caster = "mole_mud", Slam = 3.0f },
            ["dragon_breath"] = new AbilityFx { Projectile = "dragon_fire", Hit = "fire_blast", Slam = 2.4f },
            ["soul_leech"] = new AbilityFx { Projectile = "fireball", Hit = "cerberus_flame" },
            // Traits and god powers that strike for themselves
            ["saradomin"] = new AbilityFx { Hit = "saradomin_lightning" },
            ["holy_light"] = new AbilityFx { Hit = "saradomin_lightning" },
            ["ballista"] = new AbilityFx { Projectile = "ballista_bolt", Hit = "puff" },
        };

        /// <summary>Statuses that hold a unit back rather than power it up; everything else makes it give off light.</summary>
        public static bool HasAura(string status)
        {
            switch (status)
            {
                case "stun": case "root": case "silence": case "taunt": case "slow": case "weaken": case "sunder": case "vulnerable":
                case "mr_shred": case "holy_light_shred": case "heal_cut": case "bleed": case "poison": case "burn": case "spectre_stench":
                case "airborne": case "holy_shield": case "dragonfire": case "grave_chill": case "heat": case "dragonkin_fire": case "trial_of_combat": case "trial_of_combat_magic":
                case "hop_and_shoot": case "scarabs": case "roots": case "fixture": case "fire_shield_down":
                    return false;
                default: return true;
            }
        }

        public static AbilityFx FxFor(string ability) => ability != null && (Fx.TryGetValue(ability, out var f) || CampaignModels.Fx.TryGetValue(ability, out f)) ? f : default;
    }
}
