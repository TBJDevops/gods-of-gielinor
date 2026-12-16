using System.Collections.Generic;
using UnityEngine;

namespace Pantheon.Client.Units
{
    /// <summary>The campaign's part of <see cref="UnitModels"/>: how its foes look and what their abilities show. Ids match data/units/campaign.json.</summary>
    public static class CampaignModels
    {
        public static readonly Dictionary<string, float> Sizes = new Dictionary<string, float>
        {
            ["camp_wormbrain"] = 1.5f,
            ["camp_zombie"] = 1.08f,
            ["camp_skeleton"] = 1.08f,
            ["camp_ghost"] = 1.1f,
            ["camp_melzar"] = 1.2f,
            ["camp_animated_armour"] = 1.12f,
            ["camp_magic_axe"] = 1.1f,
            ["camp_chaos_dwarf"] = 1.2f,
            ["camp_door_guardian"] = 1.6f,
            ["camp_pirate"] = 1.08f,
            ["camp_seagull"] = 1.5f,
            ["camp_pirate_captain"] = 1.22f,
            ["camp_moss_king"] = 1.4f,
            ["camp_elvarg"] = 1.35f,
            ["camp_shield_bearer"] = 1.1f,
            ["camp_menaphite"] = 1.1f,
            ["camp_scarab"] = 1.1f,
            ["camp_scarab_mage"] = 1.1f,
            ["camp_mummy"] = 1.1f,
            ["camp_jackal"] = 1.2f,
            ["camp_desert_champion"] = 1.25f,
            ["camp_relic_keeper"] = 1.22f,
            ["camp_legionary"] = 1.1f,
            ["camp_ancient_mage"] = 1.1f,
            ["camp_inquisitor"] = 1.22f,
            ["camp_praetor"] = 1.22f,
            ["camp_bodyguard"] = 1.15f,
            ["camp_shade"] = 1.12f,
            ["camp_hazeel"] = 1.1f,
            ["camp_zemouregal"] = 1.1f,
            ["camp_drakan"] = 1.0f,
            ["camp_avernic_demon"] = 0.85f,
            ["camp_cart"] = 0.6f,
            ["camp_cruor"] = 1.15f,
            ["camp_glacies"] = 1.15f,
            ["camp_umbra"] = 1.15f,
            ["camp_fumus"] = 1.15f,
            ["camp_nex"] = 1.35f,
            ["camp_bandit"] = 1.1f,
            ["camp_stranger"] = 1.15f,
            ["camp_ghoul"] = 1.12f,
            ["camp_bat"] = 1.1f,
            ["camp_werewolf"] = 1.1f,
            ["camp_dessous"] = 1.25f,
            ["camp_ice_troll"] = 1.25f,
            ["camp_ice_wolf"] = 1.0f,
            ["camp_ice_warrior"] = 1.12f,
            ["camp_kamil"] = 1.25f,
            ["camp_pyrefiend"] = 1.12f,
            ["camp_dust_devil"] = 1.0f,
            ["camp_fareed"] = 1.25f,
            ["camp_torch"] = 1.3f,
            ["camp_brazier"] = 1.5f,
            ["camp_giant_skeleton"] = 1.15f,
            ["camp_shadow_hound"] = 1.15f,
            ["camp_shadow_spider"] = 1.1f,
            ["camp_damis"] = 1.2f,
            ["camp_damis_shadow"] = 1.35f,
            ["camp_fire_warrior"] = 1.25f,
            ["camp_guardian"] = 1.12f,
            ["camp_mercenary"] = 1.1f,
            ["camp_assassin"] = 1.1f,
            ["camp_lucien"] = 1.2f,
            ["camp_lucien_staff"] = 1.3f,
            ["camp_khazard_guard"] = 1.12f,
            ["camp_khazard_bowman"] = 1.1f,
            ["camp_darve"] = 1.25f,
            ["camp_elite_knight"] = 1.15f,
            ["camp_elite_ranger"] = 1.1f,
            ["camp_elite_mage"] = 1.1f,
            ["camp_surok"] = 1.25f,
            ["camp_undead_hero"] = 1.12f,
            ["camp_undead_mage"] = 1.12f,
            ["camp_duradel"] = 1.2f,
            ["camp_cyrisus"] = 1.15f,
            ["camp_ghommal"] = 1.35f,
            ["camp_sloane"] = 1.2f,
            ["camp_idria"] = 1.15f,
            ["camp_balance_elemental"] = 0.9f,
            ["camp_tormented_demon"] = 0.9f,
        };

        /// <summary>Big enough to shake the ground.</summary>
        public static readonly HashSet<string> Huge = new HashSet<string>
        {
            "camp_door_guardian", "camp_moss_king", "camp_elvarg", "camp_avernic_demon", "camp_nex", "camp_lucien_staff", "camp_balance_elemental", "camp_tormented_demon",
        };

        public static readonly HashSet<string> Bosses = new HashSet<string>
        {
            "camp_wormbrain", "camp_melzar", "camp_door_guardian", "camp_pirate_captain", "camp_moss_king", "camp_elvarg", "camp_desert_champion",
            "camp_relic_keeper", "camp_inquisitor", "camp_praetor", "camp_nex", "camp_stranger", "camp_dessous", "camp_kamil",
            "camp_fareed", "camp_damis", "camp_damis_shadow", "camp_fire_warrior", "camp_lucien", "camp_lucien_staff", "camp_darve",
            "camp_surok", "camp_balance_elemental", "camp_tormented_demon",
        };

        /// <summary>What a ranged foe's basic attack sends.</summary>
        public static readonly Dictionary<string, string> Projectiles = new Dictionary<string, string>
        {
            ["camp_ghost"] = "camp_ghost_bolt",
            ["camp_melzar"] = "fire_strike",
            ["camp_elvarg"] = "dragon_fire",
            ["camp_scarab_mage"] = "camp_scarab_bolt",
            ["camp_ancient_mage"] = "camp_shadow_bolt",
            ["camp_hazeel"] = "camp_mahjarrat_bolt",
            ["camp_zemouregal"] = "camp_mahjarrat_bolt",
            ["camp_cruor"] = "camp_blood_bolt",
            ["camp_glacies"] = "camp_ice_bolt",
            ["camp_umbra"] = "camp_shadow_bolt",
            ["camp_fumus"] = "camp_smoke_bolt",
            ["camp_nex"] = "camp_shadow_bolt",
            ["camp_pyrefiend"] = "fire_strike",
            ["camp_fire_warrior"] = "fire_strike",
            ["camp_lucien"] = "camp_mahjarrat_bolt",
            ["camp_lucien_staff"] = "camp_lucien_bolt",
            ["camp_khazard_bowman"] = "arrow",
            ["camp_elite_ranger"] = "arrow",
            ["camp_elite_mage"] = "fire_strike",
            ["camp_surok"] = "camp_fire_surge",
            ["camp_undead_mage"] = "camp_shadow_bolt",
            ["camp_idria"] = "wind_strike",
            ["camp_balance_elemental"] = "camp_balance_bolt",
        };

        /// <summary>What those projectiles leave where they land.</summary>
        public static readonly Dictionary<string, string> Impacts = new Dictionary<string, string>
        {
            ["camp_ghost_bolt"] = "camp_shadow_hit", ["camp_shadow_bolt"] = "camp_shadow_hit", ["camp_ice_bolt"] = "ice_hit", ["camp_blood_bolt"] = "blood",
            ["camp_smoke_bolt"] = "smoke", ["camp_mahjarrat_bolt"] = "camp_mahjarrat_hit", ["camp_lucien_bolt"] = "camp_lucien_hit",
            ["camp_fire_surge"] = "camp_fire_surge_hit", ["camp_balance_bolt"] = "camp_balance_hit",
        };

        public static readonly Dictionary<string, Color> Glows = new Dictionary<string, Color>
        {
            ["camp_ghost_bolt"] = new Color(0.6f, 0.35f, 1f), ["camp_shadow_bolt"] = new Color(0.6f, 0.35f, 1f), ["camp_mahjarrat_bolt"] = new Color(0.6f, 0.35f, 1f),
            ["camp_ice_bolt"] = new Color(0.45f, 0.8f, 1f), ["camp_lucien_bolt"] = new Color(0.45f, 0.8f, 1f), ["camp_blood_bolt"] = new Color(1f, 0.12f, 0.1f),
            ["camp_smoke_bolt"] = new Color(0.75f, 0.75f, 0.7f), ["camp_scarab_bolt"] = new Color(1f, 0.8f, 0.35f),
        };

        public static readonly Dictionary<string, UnitModels.AbilityFx> Fx = new Dictionary<string, UnitModels.AbilityFx>
        {
            ["grave_claw"] = new UnitModels.AbilityFx { Hit = "blood" },
            ["bone_cleave"] = new UnitModels.AbilityFx { Caster = "two_handed", Slam = 1.6f },
            ["chilling_touch"] = new UnitModels.AbilityFx { Projectile = "camp_ghost_bolt", Hit = "camp_shadow_hit" },
            ["cutlass_flurry"] = new UnitModels.AbilityFx { Caster = "claws" },
            ["swoop"] = new UnitModels.AbilityFx { Hit = "puff" },
            ["axe_spin"] = new UnitModels.AbilityFx { Caster = "two_handed", Slam = 1.6f },
            ["fire_bolt"] = new UnitModels.AbilityFx { Projectile = "fire_strike", Hit = "fire_blast" },
            ["camp_sandstorm"] = new UnitModels.AbilityFx { Caster = "camp_sand", Hit = "camp_sand", Slam = 2.2f },
            ["khopesh_cut"] = new UnitModels.AbilityFx { Caster = "warhammer" },
            ["shield_bash"] = new UnitModels.AbilityFx { Hit = "puff" },
            ["expose_traitor"] = new UnitModels.AbilityFx { Projectile = "camp_shadow_bolt", Hit = "camp_shadow_hit" },
            ["blood_drain"] = new UnitModels.AbilityFx { Projectile = "camp_blood_bolt", Hit = "blood" },
            ["frost_bite"] = new UnitModels.AbilityFx { Hit = "ice_hit" },
            ["ice_shards"] = new UnitModels.AbilityFx { Projectile = "camp_ice_bolt", Hit = "ice_hit" },
            ["cinder_breath"] = new UnitModels.AbilityFx { Projectile = "fire_strike", Hit = "fire_hit" },
            ["choking_dust"] = new UnitModels.AbilityFx { Caster = "camp_sand", Hit = "camp_sand", Slam = 1.6f },
            ["shadow_bolt"] = new UnitModels.AbilityFx { Projectile = "camp_shadow_bolt", Hit = "camp_shadow_hit" },
            ["venom_web"] = new UnitModels.AbilityFx { Hit = "camp_web" },
            ["camp_long_shot"] = new UnitModels.AbilityFx { Projectile = "arrow" },
            ["ogre_slam"] = new UnitModels.AbilityFx { Caster = "warhammer", Slam = 3.0f },
            ["great_fireball"] = new UnitModels.AbilityFx { Projectile = "dragon_fire", Hit = "demon_fire" },
            ["kamils_ice"] = new UnitModels.AbilityFx { Projectile = "camp_ice_bolt", Hit = "ice_hit" },
            ["fareeds_fire"] = new UnitModels.AbilityFx { Caster = "demon_fire", Hit = "fire_blast" },
            ["wall_of_flame"] = new UnitModels.AbilityFx { Caster = "demon_fire", Hit = "fire_blast", Slam = 2.6f },
            ["tormented_blast"] = new UnitModels.AbilityFx { Projectile = "dragon_fire", Hit = "camp_tormented_hit" },
            ["goblin_gang"] = new UnitModels.AbilityFx { Caster = "puff" },
            ["all_hands"] = new UnitModels.AbilityFx { Caster = "puff_huge" },
            ["scarab_call"] = new UnitModels.AbilityFx { Caster = "camp_sand" },
            ["camp_shield_wall"] = new UnitModels.AbilityFx { Caster = "holy_magic", Hit = "holy_shield" },
            ["guards_prayer"] = new UnitModels.AbilityFx { Caster = "holy_magic", Hit = "heal" },
            ["forward_march"] = new UnitModels.AbilityFx { Caster = "unholy_power" },
            ["stone_guard"] = new UnitModels.AbilityFx { Caster = "holy_shield", Slam = 1.6f },
            ["melzars_madness"] = new UnitModels.AbilityFx { Projectile = "camp_cabbage", Hit = "puff" },
            ["elvargs_breath"] = new UnitModels.AbilityFx { Projectile = "dragon_fire", Hit = "fire_blast" },
            ["poisoned_dagger"] = new UnitModels.AbilityFx { Caster = "abyssal_teleport", Hit = "smoke" },
            ["hunt_in_the_dark"] = new UnitModels.AbilityFx { Caster = "camp_bats", Hit = "blood" },
            ["damis_shadow"] = new UnitModels.AbilityFx { Projectile = "camp_shadow_bolt", Hit = "camp_shadow_hit" },
            ["stolen_staff"] = new UnitModels.AbilityFx { Caster = "camp_lucien_cast", Projectile = "camp_lucien_bolt", Hit = "camp_lucien_hit" },
            ["fire_surge"] = new UnitModels.AbilityFx { Projectile = "camp_fire_surge", Hit = "camp_fire_surge_hit" },
            ["shifting_balance"] = new UnitModels.AbilityFx { Caster = "camp_balance_special", Projectile = "camp_balance_bolt", Hit = "camp_balance_hit" },
            ["wrath_of_nex"] = new UnitModels.AbilityFx { Projectile = "camp_shadow_bolt", Hit = "camp_nex_final" },
        };
    }
}
