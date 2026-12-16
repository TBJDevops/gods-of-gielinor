using System;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Abilities
{
    // Abilities of the factions, part 2: Kharidian Desert, TzHaar, Elves, Dwarves, Gnomes.

    // ---------------- Kharidian Desert ----------------

    /// <summary>Menaphite Guard: sand in the eyes of everyone next to him.</summary>
    public sealed class Sandstorm : Ability
    {
        public override string Id => "sandstorm";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in sim.UnitsNear(caster.Pos, 1, 1 - caster.Team))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                Weaken(sim, caster, e);
            }
        }
    }

    /// <summary>High Priest of Scabaras: scarabs eat at the nearest enemies and bring their strength to a wounded ally.</summary>
    public sealed class ScarabSwarm : Ability
    {
        public override string Id => "scarab_swarm";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in NearestEnemies(sim, caster, caster.AbilityValue("targets"))) DamageOverTime(sim, caster, e, "scarabs");
            foreach (var a in MostWounded(sim, caster, 1)) Heal(sim, caster, a);
        }
    }

    /// <summary>Locust Rider: hops away from trouble and shoots a poisoned arrow.</summary>
    public sealed class HopAndShoot : Ability
    {
        public override string Id => "hop_and_shoot";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            var near = sim.NearestEnemy(caster)!;
            if (!caster.Has(StatusKind.Root) && Hex.Distance(near.Pos, caster.Pos) <= 2)
                sim.Push(caster, near.Pos, caster.AbilityValue("hop"), "leap");
            Hit(sim, caster, target, DamageKind.Physical);
            DamageOverTime(sim, caster, target, "poison");
            sim.AddStatus(target, Id, StatusKind.HealCut, caster.AbilityValue("heal_cut_pm"), caster.AbilityValue("poison_ticks"), caster);
        }
    }

    /// <summary>Kalphite Queen: barbs at the nearest enemies. When her shell breaks, she takes wing.</summary>
    public sealed class KalphiteBarbs : Ability
    {
        /// <summary>The unit she becomes.</summary>
        public const string Winged = "kalphite_queen_airborne";

        public override string Id => "kalphite_barbs";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in NearestEnemies(sim, caster, caster.AbilityValue("targets"))) Hit(sim, caster, e, DamageKind.Physical);
        }

        public override void OnDeath(CombatSim sim, CombatUnit u)
        {
            if (u.IsSummon || u.HasRisen) return; // only once, and a shade has no shell to leave
            var winged = sim.Summon(sim.Data.Unit(Winged), u.Star, u.Team, u.Pos, "summon", u,
                Pm.Of(u.MaxHp, u.AbilityValue("second_form_pm")), u.AttackDamage);
            if (winged == null) return;
            u.HasRisen = true;
            sim.AddStatus(winged, "airborne", StatusKind.Airborne, 0, u.AbilityValue("airborne_ticks"), winged);
        }
    }

    // ---------------- TzHaar ----------------

    /// <summary>TzHaar-Xil: an obsidian ring that cuts through a line and comes back.</summary>
    public sealed class ObsidianRing : Ability
    {
        public override string Id => "obsidian_ring";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            var line = sim.EnemiesInLine(caster, target.Pos);
            foreach (var e in line) Hit(sim, caster, e, DamageKind.Physical);
            for (int i = line.Count - 1; i >= 0; i--) Hit(sim, caster, line[i], DamageKind.Physical);
        }
    }

    /// <summary>TzHaar-Ket: the heavier the TzHaar, the harder the maul.</summary>
    public sealed class ObsidianMaul : Ability
    {
        public override string Id => "obsidian_maul";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            int damage = Power(sim, caster, "damage") + Pm.Of(caster.MaxHp, caster.AbilityValue("hp_pm"));
            sim.DealDamage(caster, target, damage, DamageKind.Physical, DamageSource.Ability, Id);
            Stun(sim, caster, target);
        }
    }

    /// <summary>TzHaar-Mej: lava mends wounds and sets weapons aglow.</summary>
    public sealed class MoltenBlessing : Ability
    {
        public override string Id => "molten_blessing";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in MostWounded(sim, caster, caster.AbilityValue("targets")))
            {
                Heal(sim, caster, a);
                sim.AddStatus(a, Id, StatusKind.OnHitMagic, Power(sim, caster, "attack_damage"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>TzTok-Jad: a fireball, then a falling boulder, then a fireball...</summary>
    public sealed class JadsWrath : Ability
    {
        public override string Id => "jads_wrath";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            if (caster.Casts % 2 == 1)
            {
                var center = Crowd(sim, caster, 1);
                if (center == null) return;
                foreach (var e in Around(sim, center, 1)) Hit(sim, caster, e, DamageKind.Magic, "fire");
                return;
            }
            var target = HealthiestEnemy(sim, caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Physical, "boulder");
            Stun(sim, caster, target);
        }
    }

    // ---------------- Elves ----------------

    /// <summary>Iorwerth Archer: the farther the arrow flies, the harder it hits.</summary>
    public sealed class LongShot : Ability
    {
        public override string Id => "long_shot";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = sim.FarthestEnemy(caster);
            if (target == null) return;
            int hexes = Math.Min(caster.AbilityValue("max_hexes"), Hex.Distance(caster.Pos, target.Pos));
            int damage = Pm.Boost(Power(sim, caster, "damage"), hexes * caster.AbilityValue("per_hex_pm"));
            sim.DealDamage(caster, target, damage, DamageKind.Physical, DamageSource.Ability, Id);
        }
    }

    /// <summary>Elf Warrior: the crystal halberd hits anything bigger than the Elf twice.</summary>
    public sealed class CrystalHalberd : Ability
    {
        public override string Id => "crystal_halberd";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Physical);
            if (target.MaxHp > caster.MaxHp) Hit(sim, caster, target, DamageKind.Physical);
        }
    }

    /// <summary>Arianwyn: a song that brings those closest to their abilities even closer.</summary>
    public sealed class CrystalSong : Ability
    {
        public override string Id => "crystal_song";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in sim.Allies(caster).Where(a => a != caster && a.Def.Ability.Id != Id) // two singers would never stop
                         .OrderByDescending(a => Pm.MulDiv(a.Mana, 1000, a.ManaMax)).ThenBy(a => a.Id)
                         .Take(caster.AbilityValue("targets")).ToList())
            {
                a.Mana = Math.Min(a.ManaMax, a.Mana + caster.AbilityValue("mana"));
                sim.AddStatus(a, Id, StatusKind.AbilityPower, caster.AbilityValue("ability_power_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Crystalline Hunllef: tornadoes chase random enemies while it prays.</summary>
    public sealed class CrystalTornadoes : Ability
    {
        public override string Id => "crystal_tornadoes";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            sim.AddStatus(caster, Id, StatusKind.DamageReduction, caster.AbilityValue("reduction_pm"), caster.AbilityValue("duration"), caster);
            for (int i = 0; i < caster.AbilityValue("tornadoes"); i++)
            {
                var target = RandomEnemy(sim, caster);
                if (target == null) return;
                Hit(sim, caster, target, DamageKind.Magic);
            }
        }
    }

    // ---------------- Dwarves ----------------

    /// <summary>Black Guard: the better the armour, the better the shield.</summary>
    public sealed class DwarvenSteel : Ability
    {
        public override string Id => "dwarven_steel";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            int amount = Power(sim, caster, "shield") + Pm.Of(sim.EffectiveArmor(caster), caster.AbilityValue("armor_pm"));
            sim.AddShield(caster, Id, amount, caster.AbilityValue("duration"));
        }
    }

    /// <summary>Drunken Dwarf: a kebab for the most wounded ally. You never know with kebabs.</summary>
    public sealed class HaveAKebab : Ability
    {
        public override string Id => "have_a_kebab";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in MostWounded(sim, caster, 1))
            {
                int least = Power(sim, caster, "heal_min"), most = Math.Max(least, Power(sim, caster, "heal_max"));
                sim.Heal(caster, a, least + sim.Rng.NextInt(most - least + 1), Id);
                sim.AddStatus(a, Id, StatusKind.AttackSpeed, caster.AbilityValue("attack_speed_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Black Guard Berserker: spins, and every enemy he hits keeps him going.</summary>
    public sealed class WhirlingAxe : Ability
    {
        public override string Id => "whirling_axe";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in sim.UnitsNear(caster.Pos, 1, 1 - caster.Team))
            {
                Hit(sim, caster, e, DamageKind.Physical);
                Heal(sim, caster, caster);
            }
        }
    }

    /// <summary>Commander Veldaban: he and everyone around him strike at once.</summary>
    public sealed class FireAtWill : Ability
    {
        public override string Id => "fire_at_will";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            int pm = Power(sim, caster, "strike_pm");
            foreach (var a in Around(sim, caster, caster.AbilityValue("radius")))
            {
                var target = CurrentOrNearest(sim, a);
                if (target == null) return;
                sim.DealDamage(a, target, Pm.Of(a.AttackDamage, pm), DamageKind.Physical, DamageSource.Ability, Id);
            }
        }
    }

    /// <summary>The Dwarves' cannon: a ball that bursts in the tightest group.</summary>
    public sealed class GraniteShot : Ability
    {
        public override string Id => "granite_shot";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = Crowd(sim, caster, 1);
            if (target == null) return;
            int damage = Pm.Of(caster.AttackDamage, Power(sim, caster, "damage_pm"));
            foreach (var e in Around(sim, target, 1)) sim.DealDamage(caster, e, damage, DamageKind.Physical, DamageSource.Ability, Id);
        }
    }

    // ---------------- Gnomes ----------------

    /// <summary>Gnome Guard: in, out, and gone before the answer comes.</summary>
    public sealed class HitAndHide : Ability
    {
        public override string Id => "hit_and_hide";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Physical);
            sim.AddStatus(caster, Id, StatusKind.Dodge, caster.AbilityValue("dodge_pm"), caster.AbilityValue("duration"), caster);
        }
    }

    /// <summary>Blurberry: cocktails for the wounded. They heal, and they make you hard to hit.</summary>
    public sealed class BlurberrySpecial : Ability
    {
        public override string Id => "blurberry_special";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var a in MostWounded(sim, caster, caster.AbilityValue("targets")))
            {
                Heal(sim, caster, a);
                sim.AddStatus(a, Id, StatusKind.Dodge, caster.AbilityValue("dodge_pm"), caster.AbilityValue("duration"), caster);
            }
        }
    }

    /// <summary>Gnome Baller: passes to whoever is about to score, then tackles.</summary>
    public sealed class PassAndTackle : Ability
    {
        public override string Id => "pass_and_tackle";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            var mate = sim.Allies(caster).Where(a => a != caster && a.Def.Ability.Id != Id)
                .OrderByDescending(a => Pm.MulDiv(a.Mana, 1000, a.ManaMax)).ThenBy(a => a.Id).FirstOrDefault();
            if (mate != null) mate.Mana = Math.Min(mate.ManaMax, mate.Mana + caster.AbilityValue("mana"));
            var target = CurrentOrNearest(sim, caster);
            if (target == null) return;
            Hit(sim, caster, target, DamageKind.Physical);
            Stun(sim, caster, target);
        }
    }

    /// <summary>King Narnode Shareen: roots of the Grand Tree hold the enemy and squeeze.</summary>
    public sealed class RootsOfTheGrandTree : Ability
    {
        public override string Id => "roots_of_the_grand_tree";

        public override void Cast(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in NearestEnemies(sim, caster, caster.AbilityValue("targets")))
            {
                Hit(sim, caster, e, DamageKind.Magic);
                Root(sim, caster, e);
                DamageOverTime(sim, caster, e, "roots");
            }
        }
    }
}
