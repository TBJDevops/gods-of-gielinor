using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;

namespace Pantheon.Sim.Campaign
{
    // What twists do during a fight. In a campaign the player is always team 0 and the foes are team 1.
    // Things that aren't a unit's doing are logged as "hazard" events: {kind, src?, dst?, col?, row?, count?} (docs/12-campaign.md).

    /// <summary>Shared by campaign effects: optional numbers, the units a twist names, and hazard events.</summary>
    public abstract class CampaignEffect : CombatEffect
    {
        public const int You = 0, Foes = 1;

        /// <summary>The campaign's part of <see cref="Traits.EffectRegistry"/>.</summary>
        public static CombatEffect[] All() => new CombatEffect[]
        {
            new FixturesEffect(), new ProtectEffect(), new TeamBonusEffect(), new HoldOutEffect(), new TimeLimitEffect(), new FleesEffect(),
            new LateArrivalsEffect(), new DragonfireEffect(), new CreepingIceEffect(), new ChokingSmokeEffect(), new RoughSeasEffect(),
            new ShadowPresenceEffect(), new BossPhasesEffect(), new FireShieldEffect(), new RangedWeaknessEffect(),
        };

        protected static int Opt(ActiveEffect t, string key, int fallback = 0) => t.Entries(key) > 0 ? t.V(key) : fallback;

        protected static List<CombatUnit> Living(CombatSim sim, int team) => sim.EnemiesOfTeam(1 - team);

        /// <summary>True if the twist names this unit.</summary>
        protected static bool Names(ActiveEffect t, CombatUnit u)
        {
            for (int i = 0; i < t.Entries("unit"); i++) if (t.V("unit", i) == u.Def.Index) return true;
            return false;
        }

        /// <summary>True next to (or as) one of the units the twist names: the shield bearer, a brazier.</summary>
        protected static bool Sheltered(CombatSim sim, ActiveEffect t, CombatUnit u)
        {
            if (t.Entries("unit") == 0) return false;
            foreach (var x in sim.UnitsNear(u.Pos, Opt(t, "shelter_radius", 1), u.Team)) if (Names(t, x)) return true;
            return false;
        }

        protected static void Hazard(CombatSim sim, string kind, Hex? at = null, CombatUnit? on = null, int? count = null, int? row = null, CombatUnit? by = null) =>
            sim.Emit(new CombatEvent { Type = "hazard", Kind = kind, Src = by?.Id, Dst = on?.Id, Col = at?.Col, Row = row ?? at?.Row, Count = count });
    }

    /// <summary>Always on: torches, carts and braziers stand still and do nothing; when only they are left, the fight is lost.</summary>
    public sealed class FixturesEffect : CampaignEffect
    {
        public override string Id => "fixtures";
        public static bool IsFixture(CombatUnit u) => u.Def.Ability.Id == "fixture";

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t)
        {
            foreach (var u in sim.Units.ToList())
                if (IsFixture(u)) sim.AddStatus(u, "fixture", StatusKind.Stun, 0, CombatRules.MaxTicks + 1, null);
        }

        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (victim.Team == You && Living(sim, You).All(IsFixture)) sim.End(Foes);
        }
    }

    /// <summary>The fight is lost when fewer than "protect" of the named units are left.</summary>
    public sealed class ProtectEffect : CampaignEffect
    {
        public override string Id => "protect";
        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (victim.Team != You || !Names(t, victim)) return;
            if (Living(sim, You).Count(u => Names(t, u)) >= t.V("protect")) return;
            Hazard(sim, "protect_failed", on: victim);
            sim.End(Foes);
        }
    }

    /// <summary>Changes the stats of a whole team (yours, or the foes' with "foes").</summary>
    public sealed class TeamBonusEffect : CampaignEffect
    {
        public override string Id => "team_bonus";

        public override void OnCombatStart(CombatSim sim, ActiveEffect t)
        {
            int hp = Opt(t, "hp_pm"), armor = Opt(t, "armor");
            foreach (var u in sim.Units)
            {
                if (u.Team != t.Team) continue;
                if (hp != 0) u.AddBonus(StatKind.MaxHp, Pm.Of(u.MaxHp, hp));
                if (armor != 0) { u.AddBonus(StatKind.Armor, armor); u.AddBonus(StatKind.MagicResist, armor); }
            }
        }

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind)
        {
            if (u.Team != t.Team) return 0;
            return kind switch
            {
                StatKind.DamageAmpPm => Opt(t, "damage_pm"),
                StatKind.AttackSpeedPm => Opt(t, "attack_speed_pm"),
                StatKind.AbilityPowerPm => Opt(t, "ability_power_pm"),
                StatKind.LifestealPm => Opt(t, "lifesteal_pm"),
                StatKind.DamageReductionPm => Opt(t, "reduction_pm"),
                _ => 0,
            };
        }
    }

    /// <summary>Survive for "ticks" and the fight is won.</summary>
    public sealed class HoldOutEffect : CampaignEffect
    {
        public override string Id => "hold_out";
        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (sim.Tick >= t.V("ticks")) sim.End(You);
        }
    }

    /// <summary>Win within "ticks" or the fight is lost.</summary>
    public sealed class TimeLimitEffect : CampaignEffect
    {
        public override string Id => "time_limit";
        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (sim.Tick >= t.V("ticks")) sim.End(Foes);
        }
    }

    /// <summary>Its carrier runs away at "at_pm" of its HP, and the fight is won.</summary>
    public sealed class FleesEffect : CampaignEffect
    {
        public override string Id => "flees";
        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            if (t.Used || info.Target != t.Members[0] || info.Target.HpPm > t.V("at_pm")) return;
            t.Used = true;
            Hazard(sim, "flees", by: info.Target);
            sim.End(You);
        }
    }

    /// <summary>
    /// More foes join during the fight, at "at_tick" (0: when the others are down), then every "every" ticks, "times" in all.
    /// They come early if nobody is left. With "behind" they appear behind your lines (their places are then on your side).
    /// </summary>
    public sealed class LateArrivalsEffect : CampaignEffect
    {
        public override string Id => "late_arrivals";

        // The wave counter belongs to nobody in particular, so it hangs on the first unit of the fight.
        private static int Waves(CombatSim sim, ActiveEffect t) => t.CounterOf(sim.Units[0]);

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            int at = t.V("at_tick"), done = Waves(sim, t);
            if (at > 0 && sim.Tick == at + done * Opt(t, "every")) Arrive(sim, t);
        }

        public override void OnUnitDied(CombatSim sim, ActiveEffect t, CombatUnit victim, CombatUnit? killer)
        {
            if (victim.Team == Foes && Living(sim, Foes).Count == 0) Arrive(sim, t);
        }

        private static void Arrive(CombatSim sim, ActiveEffect t)
        {
            if (Waves(sim, t) >= Opt(t, "times", 1)) return;
            t.Increase(sim.Units[0]);
            bool behind = Opt(t, "behind") != 0;
            for (int i = 0; i < t.Entries("unit"); i++)
            {
                var def = sim.Data.Units[t.V("unit", i)];
                int star = t.V("star", i), mult = Pm.Of(CombatRules.StarMultiplierPm[star - 1], t.V("power_pm"));
                var u = sim.Summon(def, star, Foes, CombatSim.ToBoard(behind ? You : Foes, t.V("col", i), t.V("row", i)), "summon", null!,
                    Pm.Of(def.Stats.Hp, mult), Pm.Of(def.Stats.AttackDamage, mult));
                u?.AddBonus(StatKind.AbilityPowerPm, t.V("power_pm") - 1000);
            }
        }
    }

    /// <summary>
    /// Elvarg's breath: every "interval" ticks it sweeps the row where most of your units stand, for "damage_pm" of their max HP.
    /// Units next to a shield bearer (the named unit) are safe. With a carrier it stops when the carrier falls.
    /// </summary>
    public sealed class DragonfireEffect : CampaignEffect
    {
        public override string Id => "dragonfire";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (!ActiveEffect.Every(sim, t.V("interval"))) return;
            var row = Living(sim, You).GroupBy(u => u.Pos.Row).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault();
            if (row == null) return;
            var dragon = t.Members.FirstOrDefault(m => m.Alive);
            if (t.Members.Count > 0 && dragon == null) return;
            Hazard(sim, "dragonfire", row: row.Key, by: dragon);
            foreach (var u in row.ToList())
            {
                if (Sheltered(sim, t, u)) Hazard(sim, "dragonfire_blocked", on: u);
                else sim.DealDamage(dragon, u, Pm.Of(u.MaxHp, t.V("damage_pm")), DamageKind.True, DamageSource.Trait, Id);
            }
        }
    }

    /// <summary>
    /// Ice spreads over the board: "hexes" more every "interval" ticks ("start" at the beginning), always in the same pattern.
    /// Your units on it attack "slow_pm" slower and are rooted for a moment when it forms under them.
    /// Units next to a brazier (the named unit) don't mind.
    /// </summary>
    public sealed class CreepingIceEffect : CampaignEffect
    {
        public override string Id => "creeping_ice";
        private const int RootTicks = 30;

        /// <summary>A fixed shuffled order in which hexes freeze.</summary>
        private static int Order(Hex h) => (h.Col * 31 + h.Row * 17 + 5) % 71;
        private static int Frozen(CombatSim sim, ActiveEffect t) => Opt(t, "start") + sim.Tick / t.V("interval") * t.V("hexes");

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t) => Show(sim, 0, Opt(t, "start"));

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (!ActiveEffect.Every(sim, t.V("interval"))) return;
            int now = Frozen(sim, t), before = now - t.V("hexes");
            Show(sim, before, now);
            foreach (var u in Living(sim, You))
                if (Order(u.Pos) >= before && Order(u.Pos) < now && !Sheltered(sim, t, u))
                    sim.AddStatus(u, "root", StatusKind.Root, 0, RootTicks, null);
        }

        private static void Show(CombatSim sim, int from, int to)
        {
            for (int row = 0; row < Board<CombatUnit>.Rows; row++)
                for (int col = 0; col < Board<CombatUnit>.Cols; col++)
                {
                    var h = new Hex(col, row);
                    if (Order(h) >= from && Order(h) < to) Hazard(sim, "ice", h);
                }
        }

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.AttackSpeedPm && u.Team == You && Order(u.Pos) < Frozen(sim, t) && !Sheltered(sim, t, u) ? -t.V("slow_pm") : 0;
    }

    /// <summary>Every "interval" ticks your units lose "damage_pm" of their max HP for each torch (the named unit) that is out.</summary>
    public sealed class ChokingSmokeEffect : CampaignEffect
    {
        public override string Id => "choking_smoke";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (!ActiveEffect.Every(sim, t.V("interval"))) return;
            int dark = 0;
            foreach (var u in sim.Units) if (u.Team == You && !u.Alive && Names(t, u)) dark++;
            if (dark == 0) return;
            Hazard(sim, "smoke", count: dark);
            foreach (var u in Living(sim, You))
                if (!Names(t, u)) sim.DealDamage(null, u, Pm.Of(u.MaxHp, t.V("damage_pm") * dark), DamageKind.True, DamageSource.Trait, Id);
        }
    }

    /// <summary>Every "interval" ticks a wave tilts the deck: everyone slides one hex, to the right and to the left in turn.</summary>
    public sealed class RoughSeasEffect : CampaignEffect
    {
        public override string Id => "rough_seas";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (!ActiveEffect.Every(sim, t.V("interval"))) return;
            int side = sim.Tick / t.V("interval") % 2 == 1 ? 1 : -1;
            Hazard(sim, "wave", count: side);
            // Whoever stands closest to that side goes first, so nobody blocks the next one.
            foreach (var u in sim.Units.Where(u => u.Alive).OrderByDescending(u => u.Pos.Col * side).ThenBy(u => u.Id).ToList())
            {
                var to = new Hex(u.Pos.Col + side, u.Pos.Row);
                if (FixturesEffect.IsFixture(u) || !Board<CombatUnit>.InBounds(to) || sim.Units.Any(x => x.Alive && x.Pos == to)) continue;
                sim.MoveUnit(u, to, "push");
            }
        }
    }

    /// <summary>The Empty Lord: no body to strike, only shadow. Every "interval" ticks it hits your healthiest units, a little harder each time.</summary>
    public sealed class ShadowPresenceEffect : CampaignEffect
    {
        public override string Id => "shadow_presence";

        public override void OnTick(CombatSim sim, ActiveEffect t)
        {
            if (!ActiveEffect.Every(sim, t.V("interval"))) return;
            int n = sim.Tick / t.V("interval");
            foreach (var u in Living(sim, You).OrderByDescending(u => u.Hp).ThenBy(u => u.Id).Take(Opt(t, "targets", 1)).ToList())
            {
                Hazard(sim, "shadow", on: u);
                sim.DealDamage(null, u, t.V("damage") + t.V("growth") * (n - 1), DamageKind.Magic, DamageSource.Trait, Id);
            }
        }
    }

    /// <summary>
    /// Nex: every fifth of its HP lost starts the next phase (1-5: smoke, shadow, blood, ice, Zaros). The helpers named by the twist
    /// come out one per phase, and while the latest one stands the boss takes "reduction_pm" less damage.
    /// </summary>
    public sealed class BossPhasesEffect : CampaignEffect
    {
        public override string Id => "boss_phases";
        private static readonly string[] PhaseNames = { "smoke", "shadow", "blood", "ice", "zaros" };

        /// <summary>Current phase of a boss, 0-based.</summary>
        public static int PhaseOf(CombatSim sim, CombatUnit boss)
        {
            foreach (var e in sim.ActiveEffects)
                if (e.Behavior is BossPhasesEffect && e.Members[0] == boss) return e.CounterOf(boss);
            return Math.Min(4, (1000 - boss.HpPm) / 200);
        }

        public override void OnCombatOpening(CombatSim sim, ActiveEffect t) => Begin(sim, t, t.Members[0]);

        public override void OnDamageDealt(CombatSim sim, ActiveEffect t, DamageInfo info)
        {
            var boss = t.Members[0];
            if (info.Target != boss) return;
            while (boss.Alive && t.CounterOf(boss) < 4 && (1000 - boss.HpPm) / 200 > t.CounterOf(boss))
            {
                t.Increase(boss);
                sim.Cleanse(boss);
                Begin(sim, t, boss);
            }
        }

        private static void Begin(CombatSim sim, ActiveEffect t, CombatUnit boss)
        {
            int phase = t.CounterOf(boss);
            Hazard(sim, "phase_" + PhaseNames[phase], by: boss, count: phase + 1);
            if (phase >= t.Entries("unit")) { t.Mark = null; return; }
            var def = sim.Data.Units[t.V("unit", phase)];
            int mult = Pm.Of(CombatRules.StarMultiplierPm[t.V("star", phase) - 1], t.V("power_pm"));
            t.Mark = sim.Summon(def, t.V("star", phase), Foes, CombatSim.ToBoard(Foes, t.V("col", phase), t.V("row", phase)), "summon", boss,
                Pm.Of(def.Stats.Hp, mult), Pm.Of(def.Stats.AttackDamage, mult));
        }

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.DamageReductionPm && u == t.Members[0] && t.Mark != null && t.Mark.Alive ? t.V("reduction_pm") : 0;
    }

    /// <summary>A tormented demon's fire shield: "reduction_pm" less damage until it has taken "hits" attacks; then it is down for "down_ticks".</summary>
    public sealed class FireShieldEffect : CampaignEffect
    {
        public override string Id => "fire_shield";
        private const string Down = "fire_shield_down";

        private static bool IsDown(CombatUnit u) => u.Statuses.Exists(s => s.Id == Down);

        public override void OnAttackLanded(CombatSim sim, ActiveEffect t, CombatUnit attacker, CombatUnit target)
        {
            if (target != t.Members[0] || !target.Alive || IsDown(target)) return;
            if (t.Increase(target) % t.V("hits") == 0) sim.AddStatus(target, Down, StatusKind.DamageReduction, 0, t.V("down_ticks"), null);
        }

        public override int StatBonus(CombatSim sim, ActiveEffect t, CombatUnit u, StatKind kind) =>
            kind == StatKind.DamageReductionPm && u == t.Members[0] && !IsDown(u) ? t.V("reduction_pm") : 0;
    }

    /// <summary>Its carrier takes "reduction_pm" less damage from anyone who fights within 2 hexes.</summary>
    public sealed class RangedWeaknessEffect : CampaignEffect
    {
        public override string Id => "ranged_weakness";
        public override int DamageBonusAgainst(CombatSim sim, ActiveEffect t, CombatUnit src, CombatUnit dst) =>
            dst == t.Members[0] && src.Range < 3 ? -t.V("reduction_pm") : 0;
    }
}
