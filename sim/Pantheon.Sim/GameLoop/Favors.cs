using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.GameLoop
{
    /// <summary>A favor a player picked, and what it needs to remember.</summary>
    public sealed class OwnedFavor
    {
        public FavorDef Def { get; }
        public int Count;
        /// <summary>The stage it was picked in.</summary>
        public int Stage;
        public OwnedFavor(FavorDef def, int stage) { Def = def; Stage = stage; }
        public int V(string key) => Def.V(key);
    }

    /// <summary>
    /// What one divine favor does. One shared instance per effect, without state of its own (see <see cref="OwnedFavor"/>).
    /// Numbers are in favors.json. Favors that do something during a fight add a <see cref="CombatEffect"/> in <see cref="OnBoard"/>.
    /// </summary>
    public abstract class Favor
    {
        public abstract string Id { get; }

        /// <summary>False if this player couldn't use it: then it isn't offered.</summary>
        public virtual bool CanUse(Game g, Player p, FavorDef f) => true;
        public virtual void OnPicked(Game g, Player p, OwnedFavor f) { }
        /// <summary>At the start of every planning phase after the one it was picked in.</summary>
        public virtual void OnPlanning(Game g, Player p, OwnedFavor f) { }
        public virtual void AfterCombat(Game g, Player p, OwnedFavor f, bool won, CombatResult result, int team) { }
        /// <summary>Permanent bonuses for one of the player's units, each time it goes into a fight.</summary>
        public virtual void OnUnit(Game g, Player p, OwnedFavor f, OwnedUnit u, Placement place) { }
        /// <summary>What it adds to the player's side of a fight.</summary>
        public virtual void OnBoard(Game g, Player p, OwnedFavor f, CombatSetup setup, int team) { }
    }

    /// <summary>All favors by effect. Explicit list (no reflection) so it works under Unity IL2CPP.</summary>
    public static class FavorRegistry
    {
        private static readonly Dictionary<string, Favor> ById = Build(
            // Steel
            new CoinPouch(), new BankInterest(), new StockedShop(), new RunePack(), new IronRations(), new FrontLine(), new BackLine(),
            new StudentOfWar(), new LoyalBand(), new SmallButQuick(),
            // Rune
            new TraitDrill(), new GodsWhisper(), new MasterSmith(), new DoubleSlayerPoints(), new BloodMoney(), new CombatFavor("second_wind"),
            new CombatFavor("prayer_group"), new HeavyHitters(),
            // Dragon
            new GodSymbol(), new FullSet(), new ExtraSlot(), new Heroic(), new Wrath(), new EliteGuard(), new ThreeOfAKind());

        public static bool Exists(string id) => ById.ContainsKey(id);
        public static Favor Get(string id) => ById[id];

        private static Dictionary<string, Favor> Build(params Favor[] favors)
        {
            var d = new Dictionary<string, Favor>(StringComparer.Ordinal);
            foreach (var f in favors) d.Add(f.Id, f);
            return d;
        }
    }

    // ---------------- Steel ----------------

    public sealed class CoinPouch : Favor
    {
        public override string Id => "coin_pouch";
        public override void OnPicked(Game g, Player p, OwnedFavor f) => p.Gold += f.V("gold");
    }

    public sealed class BankInterest : Favor
    {
        public override string Id => "bank_interest";
        public override void OnPicked(Game g, Player p, OwnedFavor f)
        {
            p.ExtraInterest += f.V("interest");
            p.Gold += f.V("gold");
        }
    }

    public sealed class StockedShop : Favor
    {
        public override string Id => "stocked_shop";
        public override void OnPicked(Game g, Player p, OwnedFavor f) => p.FreeRerolls += f.V("rerolls");
    }

    /// <summary>A component now and one at the start of the next stage.</summary>
    public sealed class RunePack : Favor
    {
        public override string Id => "rune_pack";
        public override void OnPicked(Game g, Player p, OwnedFavor f)
        {
            p.Gold += f.V("gold");
            g.GiveItem(p, g.DrawComponent(p));
        }
        public override void OnPlanning(Game g, Player p, OwnedFavor f)
        {
            if (f.Count > 0 || g.Stage == f.Stage) return;
            f.Count = 1;
            g.GiveItem(p, g.DrawComponent(p));
        }
    }

    public sealed class IronRations : Favor
    {
        public override string Id => "iron_rations";
        public override bool CanUse(Game g, Player p, FavorDef f) => g.Script == null; // a chapter counts lives, not health
        public override void AfterCombat(Game g, Player p, OwnedFavor f, bool won, CombatResult result, int team)
        {
            if (won) p.Hp += f.V("hp");
        }
    }

    public sealed class FrontLine : Favor
    {
        public override string Id => "front_line";
        public override void OnUnit(Game g, Player p, OwnedFavor f, OwnedUnit u, Placement place)
        {
            if (u.Row == 0) place.With(StatKind.Armor, f.V("armor")).With(StatKind.MagicResist, f.V("mr"));
        }
    }

    public sealed class BackLine : Favor
    {
        public override string Id => "back_line";
        public override void OnUnit(Game g, Player p, OwnedFavor f, OwnedUnit u, Placement place)
        {
            if (u.Row == Core.Board<object>.RowsPerTeam - 1) place.With(StatKind.AttackSpeedPm, f.V("attack_speed_pm"));
        }
    }

    public sealed class StudentOfWar : Favor
    {
        public override string Id => "student_of_war";
        public override bool CanUse(Game g, Player p, FavorDef f) => p.Level < g.Econ.MaxLevel;
        public override void OnPicked(Game g, Player p, OwnedFavor f) => g.AddXp(p, f.V("xp"));
    }

    public sealed class LoyalBand : Favor
    {
        public override string Id => "loyal_band";
        public override bool CanUse(Game g, Player p, FavorDef f) => p.Champion != null;
        public override void OnUnit(Game g, Player p, OwnedFavor f, OwnedUnit u, Placement place)
        {
            if (u.Def.Category == UnitCategory.Follower || u.IsHero) place.With(StatKind.MaxHp, f.V("hp"));
        }
    }

    public sealed class SmallButQuick : Favor
    {
        public override string Id => "small_but_quick";
        public override void OnUnit(Game g, Player p, OwnedFavor f, OwnedUnit u, Placement place)
        {
            if (u.Def.Cost <= f.V("cost") && !u.IsHero) place.With(StatKind.AttackSpeedPm, f.V("attack_speed_pm"));
        }
    }

    // ---------------- Rune ----------------

    /// <summary>One class counts more units than there are. Only offered to players who have such a unit.</summary>
    public sealed class TraitDrill : Favor
    {
        public override string Id => "trait_drill";
        public override bool CanUse(Game g, Player p, FavorDef f) => p.Units.Where(u => u.HasTrait(f.Trait!)).Select(u => u.Def).Distinct().Count() >= 2;
        public override void OnPicked(Game g, Player p, OwnedFavor f) => p.Gold += f.V("gold");
        public override void OnBoard(Game g, Player p, OwnedFavor f, CombatSetup setup, int team)
        {
            setup.TraitBonus[team].TryGetValue(f.Def.Trait!, out int n);
            setup.TraitBonus[team][f.Def.Trait!] = n + f.V("count");
        }
    }

    /// <summary>The second value of each number under "gods" in traits.json.</summary>
    public sealed class GodsWhisper : Favor
    {
        public override string Id => "gods_whisper";
        public override bool CanUse(Game g, Player p, FavorDef f) => p.GodPowerTier == 1;
        public override void OnPicked(Game g, Player p, OwnedFavor f)
        {
            p.GodPowerTier = 2;
            p.Gold += f.V("gold");
        }
    }

    public sealed class MasterSmith : Favor
    {
        public override string Id => "master_smith";
        public override void OnPicked(Game g, Player p, OwnedFavor f) => p.ItemOffers.Add(g.RandomItems(ItemKind.Combined, f.V("choices")));
    }

    public sealed class DoubleSlayerPoints : Favor
    {
        public override string Id => "double_slayer_points";
        public override bool CanUse(Game g, Player p, FavorDef f) => p.Champion != null && p.Tier < 3;
        public override void OnPicked(Game g, Player p, OwnedFavor f) => g.AddRenown(p, f.V("renown"));
    }

    public sealed class BloodMoney : Favor
    {
        public override string Id => "blood_money";
        public override void AfterCombat(Game g, Player p, OwnedFavor f, bool won, CombatResult result, int team)
        {
            f.Count += result.KillsBy(team);
            p.Gold += f.Count / f.V("kills");
            f.Count %= f.V("kills");
        }
    }

    /// <summary>A favor that works during the fight: its <see cref="CombatEffect"/> has the same id (Traits/FavorEffects.cs).</summary>
    public sealed class CombatFavor : Favor
    {
        public override string Id { get; }
        public CombatFavor(string id) { Id = id; }
        public override void OnBoard(Game g, Player p, OwnedFavor f, CombatSetup setup, int team) => setup.AddEffect(team, new EffectRef(Id, f.Def.Values));
    }

    public sealed class HeavyHitters : Favor
    {
        public override string Id => "heavy_hitters";
        public override void OnUnit(Game g, Player p, OwnedFavor f, OwnedUnit u, Placement place)
        {
            if (u.Def.Stats.AttackSpeedPm <= f.V("slow_pm")) place.With(StatKind.DamageAmpPm, f.V("damage_pm"));
        }
    }

    // ---------------- Dragon ----------------

    public sealed class GodSymbol : Favor
    {
        public override string Id => "god_symbol";
        public override void OnPicked(Game g, Player p, OwnedFavor f)
        {
            p.Gold += f.V("gold");
            p.ItemOffers.Add(g.RandomItems(ItemKind.Symbol, f.V("choices")));
        }
    }

    public sealed class FullSet : Favor
    {
        public override string Id => "full_set";
        public override void OnPicked(Game g, Player p, OwnedFavor f)
        {
            for (int i = 0; i < f.V("components"); i++) g.GiveItem(p, g.DrawComponent(p));
            g.GiveItem(p, g.RandomItems(ItemKind.Sack, 1)[0]);
        }
    }

    public sealed class ExtraSlot : Favor
    {
        public override string Id => "extra_slot";
        public override void OnPicked(Game g, Player p, OwnedFavor f) => p.ExtraBoardSlots += f.V("slots");
    }

    public sealed class Heroic : Favor
    {
        public override string Id => "heroic";
        public override bool CanUse(Game g, Player p, FavorDef f) => p.Champion != null;
        public override void OnPicked(Game g, Player p, OwnedFavor f)
        {
            p.ExtraHeroItemSlots++;
            p.ItemOffers.Add(g.RandomItems(ItemKind.Combined, f.V("choices")));
        }
        public override void OnUnit(Game g, Player p, OwnedFavor f, OwnedUnit u, Placement place)
        {
            if (u.IsHero) place.With(StatKind.MaxHp, f.V("hp"));
        }
    }

    public sealed class Wrath : Favor
    {
        public override string Id => "wrath";
        public override void OnPicked(Game g, Player p, OwnedFavor f)
        {
            p.GodPowerTier = 2;
            p.GodPowerCount++;
        }
    }

    public sealed class EliteGuard : Favor
    {
        public override string Id => "elite_guard";
        public override void OnUnit(Game g, Player p, OwnedFavor f, OwnedUnit u, Placement place)
        {
            if (u.Def.Cost >= f.V("cost")) place.With(StatKind.MaxHp, f.V("hp")).With(StatKind.DamageAmpPm, f.V("damage_pm"));
        }
    }

    public sealed class ThreeOfAKind : Favor
    {
        public override string Id => "three_of_a_kind";
        public override void OnPicked(Game g, Player p, OwnedFavor f)
        {
            p.Gold += f.V("gold");
            var def = g.RandomSourceUnit(p, f.V("cost"), 3);
            if (def != null) g.GiveUnit(p, def, 2);
        }
    }
}
