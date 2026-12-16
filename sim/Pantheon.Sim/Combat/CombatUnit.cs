using System;
using System.Collections.Generic;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Combat
{
    public enum DamageKind { Physical, Magic, True }

    /// <summary>What caused a damage instance. Traits use this (e.g. Holy Light only chains ability damage).</summary>
    public enum DamageSource { Attack, Ability, OnHit, Chain, Trait, Item, Bleed, SuddenDeath }

    /// <summary>
    /// Every stat that can be changed. Permanent changes go through <see cref="CombatUnit.AddBonus"/>, temporary ones through
    /// statuses and <see cref="CombatEffect.StatBonus"/>; <see cref="CombatSim.StatBonus"/> adds them up. "Pm" ones are per-mille.
    /// </summary>
    public enum StatKind
    {
        MaxHp, AttackDamage, Armor, MagicResist, Range, StartMana,
        AttackSpeedPm, DamageAmpPm, DamageReductionPm, AbilityPowerPm, LifestealPm, CritChancePm, CritDamagePm, DodgePm,
        /// <summary>Per-mille more from all of a unit's ability power.</summary>
        AbilityPowerScalePm,
    }

    public enum StatusKind
    {
        // ---- Loss of control ----
        /// <summary>Can't do anything.</summary>
        Stun,
        /// <summary>Can't walk, leap or dash.</summary>
        Root,
        /// <summary>Can't use its ability.</summary>
        Silence,
        /// <summary>Must fight the status' source.</summary>
        Taunt,
        // ---- Stats (a negative value weakens) ----
        AttackSpeed, DamageAmp, DamageReduction, AbilityPower, Lifesteal, Armor, Dodge,
        /// <summary>Per-mille of armor or magic resist lost; the strongest counts.</summary>
        ArmorShred, MrShred,
        /// <summary>Per-mille less healing received; the strongest counts.</summary>
        HealCut,
        // ---- Others ----
        /// <summary>Basic attacks deal this much extra magic damage.</summary>
        OnHitMagic,
        /// <summary>Damage each second that ignores resistances (bleed, poison, burn).</summary>
        Bleed,
        /// <summary>Like a bleed, but worse every second.</summary>
        Venom,
        /// <summary>HP each second.</summary>
        Regen,
        /// <summary>Up in the air: melee attacks miss.</summary>
        Airborne,
        /// <summary>Can't be aimed at, and attacks already on their way miss. Area damage still hits.</summary>
        Untargetable,
    }

    public sealed class Status
    {
        /// <summary>Statuses with the same Id on a unit refresh instead of stacking.</summary>
        public string Id = "";
        public StatusKind Kind;
        public int Value;
        public int RemainingTicks;
        public int ElapsedTicks;
        public CombatUnit? Source;
        /// <summary>Put there by an enemy, so it can be cleansed.</summary>
        public bool Harmful;
    }

    public sealed class Shield
    {
        public string Id = "";
        public int Amount;
        public int RemainingTicks;
        /// <summary>Called when damage breaks the shield (not when it expires).</summary>
        public Action<CombatSim>? OnBreak;
    }

    /// <summary>A unit's state during one combat. Created from a <see cref="UnitDef"/> at combat start.</summary>
    public sealed class CombatUnit
    {
        public int Id;
        public int Team;
        public UnitDef Def;
        public int Star;
        public Hex Pos;
        /// <summary>Where it stood when it joined.</summary>
        public readonly Hex Start;
        public bool Alive = true;
        /// <summary>Joined during the fight (a shade, a tortoise's crew): doesn't count as a survivor or a kill.</summary>
        public bool IsSummon;
        /// <summary>Already came back once as a shade.</summary>
        public bool HasRisen;

        public int MaxHp;
        public int Hp;
        public int AttackDamage;
        public int AttackSpeedPm;
        public int Armor;
        public int MagicResist;
        public int Range;
        public int Windup;
        public int ManaPerAttack;
        public int Mana;
        public int ManaMax;
        public int CritChancePm = CombatRules.BaseCritChancePm;
        public int CritDamagePm = CombatRules.BaseCritDamagePm;

        public CombatUnit? Target;
        public int AttackProgress = CombatRules.AttackThreshold / 2;
        public int MoveCooldown;
        /// <summary>Until this tick it can't be stunned or pushed.</summary>
        public int SteadyUntil;
        /// <summary>Casts so far (some abilities change every cast).</summary>
        public int Casts;

        public readonly List<Status> Statuses = new List<Status>();
        public readonly List<Shield> Shields = new List<Shield>();

        public readonly List<ItemDef> Items = new List<ItemDef>();

        // Trait state
        public int ChaosStacks;
        /// <summary>Holy Light chains once per cast; reset when a cast starts.</summary>
        public bool ChainedThisCast;

        private readonly HashSet<string> _traits;
        private readonly int[] _bonus = new int[(int)StatKind.AbilityPowerScalePm + 1];

        public CombatUnit(int id, int team, UnitDef def, int star, Hex pos)
        {
            Id = id;
            Team = team;
            Def = def;
            Star = star;
            Pos = pos;
            Start = pos;
            _traits = new HashSet<string>(def.AllTraits(), StringComparer.Ordinal);

            int mult = CombatRules.StarMultiplierPm[star - 1];
            var s = def.Stats;
            MaxHp = Pm.Of(s.Hp, mult);
            Hp = MaxHp;
            AttackDamage = Pm.Of(s.AttackDamage, mult);
            AttackSpeedPm = s.AttackSpeedPm;
            Armor = s.Armor;
            MagicResist = s.MagicResist;
            Range = s.Range;
            Windup = s.Windup;
            ManaPerAttack = Pm.MulDiv(CombatRules.ManaPerAttackSecond, 1000, s.AttackSpeedPm);
            Mana = s.ManaStart;
            ManaMax = s.ManaMax;
        }

        /// <summary>Makes it count for one more trait (a god symbol).</summary>
        public void AddTrait(string traitId) => _traits.Add(traitId);

        public bool HasTrait(string traitId) => _traits.Contains(traitId);

        /// <summary>0-based star index for per-star value arrays.</summary>
        public int StarIndex => Star - 1;

        /// <summary>This unit's ability value for its current star level.</summary>
        public int AbilityValue(string key) => Def.Ability.Values.Get(key, StarIndex);

        public bool IsStunned => Has(StatusKind.Stun);

        public bool Has(StatusKind kind)
        {
            foreach (var s in Statuses) if (s.Kind == kind) return true;
            return false;
        }

        /// <summary>The strongest status of a kind that doesn't stack, 0 if there is none.</summary>
        public int Strongest(StatusKind kind)
        {
            int max = 0;
            foreach (var s in Statuses) if (s.Kind == kind && s.Value > max) max = s.Value;
            return max;
        }

        /// <summary>The one way to change a stat for the whole combat.</summary>
        public void AddBonus(StatKind kind, int value)
        {
            switch (kind)
            {
                case StatKind.MaxHp: MaxHp += value; Hp += value; break;
                case StatKind.AttackDamage: AttackDamage += value; break;
                case StatKind.Armor: Armor += value; break;
                case StatKind.MagicResist: MagicResist += value; break;
                case StatKind.Range: Range += value; break;
                case StatKind.StartMana: Mana = Math.Min(ManaMax, Mana + value); break;
                default: _bonus[(int)kind] += value; break;
            }
        }

        /// <summary>Permanent bonus to a per-mille stat (the other stats already hold theirs).</summary>
        public int Bonus(StatKind kind) => _bonus[(int)kind];

        /// <summary>HP as per-mille of max (for "lowest HP%" targeting).</summary>
        public int HpPm => MaxHp <= 0 ? 0 : Pm.MulDiv(Hp, 1000, MaxHp);

        public override string ToString() => $"#{Id} {Def.Id}{new string('*', Star)} (team {Team})";
    }

    /// <summary>Fixed combat rules. Change with care: golden replay tests will (correctly) fail.</summary>
    public static class CombatRules
    {
        public const int TicksPerSecond = 20;
        /// <summary>Sudden death starts after 30 s.</summary>
        public const int SuddenDeathTick = 600;
        public const int SuddenDeathDamagePerPulse = 50;
        /// <summary>Hard stop at 60 s: draw.</summary>
        public const int MaxTicks = 1200;

        /// <summary>Attack speed accumulates each tick; an attack fires at 1000 pm × 20 ticks.</summary>
        public const int AttackThreshold = 1000 * TicksPerSecond;
        public const int MaxAttackSpeedPm = 5000;
        public const int MoveTicksPerHex = 10;

        /// <summary>Mana per attack at 1 attack per second. Slower units get more per hit, so rhythm doesn't change how often they cast.</summary>
        public const int ManaPerAttackSecond = 7;
        /// <summary>Flight time of arrows and spells, per hex in tenths of a tick.</summary>
        public const int MissileTenthTicksPerHex = 15;
        public const int MaxManaFromDamage = 15;

        public const int BaseCritChancePm = 100;
        public const int BaseCritDamagePm = 1500;
        /// <summary>Damage reduction and dodge chance can't go past these.</summary>
        public const int MaxDamageReductionPm = 750;
        public const int MaxDodgePm = 600;

        public static readonly int[] StarMultiplierPm = { 1000, 1800, 3240 };
    }
}
