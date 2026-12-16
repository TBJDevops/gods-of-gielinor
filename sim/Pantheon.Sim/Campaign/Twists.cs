using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.Campaign
{
    /// <summary>
    /// A rule of the story, registered by ID. One shared instance without state: numbers and units come from the chapter's
    /// <see cref="TwistDef"/>, what has happened so far is in the <see cref="CampaignRun"/>. Called only in the rounds it works in.
    /// What happens during a fight is a <see cref="CombatEffect"/> (CampaignEffects.cs), switched on from here.
    /// </summary>
    public abstract class Twist
    {
        public abstract string Id { get; }
        /// <summary>Values a chapter must give.</summary>
        public virtual string[] Needs => Array.Empty<string>();

        public virtual void OnPlanning(CampaignRun run, TwistDef d, Game g, Player p) { }
        public virtual void OnSetup(CampaignRun run, TwistDef d, CombatSetup setup) { }
        public virtual void AfterFight(CampaignRun run, TwistDef d, bool won) { }

        public virtual bool ShopOpen(TwistDef d) => true;
        public virtual bool CellOpen(TwistDef d, int col, int row) => true;
        public virtual bool CanFight(TwistDef d, OwnedUnit u) => true;
        /// <summary>True if this foe isn't shown during planning.</summary>
        public virtual bool Hides(TwistDef d, PveUnit foe) => false;
        /// <summary>True if the next round's foes are shown too.</summary>
        public virtual bool Scouts => false;
    }

    /// <summary>All twists. Explicit list (no reflection) so it works under Unity IL2CPP. Any combat effect also works as a twist.</summary>
    public static class TwistRegistry
    {
        private static readonly Dictionary<string, Twist> ById = Build(
            new GuestsTwist(),
            new ChoiceTwist(),
            new TreasuresTwist(),
            new ClosedHexesTwist(),
            new PatronChangesTwist(),
            new AllianceTwist(),
            new NoShopTwist(),
            new LightUnitsTwist(),
            new HiddenFoesTwist(),
            new ScoutingTwist(),
            new EffectTwist("team_bonus"),
            new EffectTwist("hold_out", "ticks"),
            new EffectTwist("time_limit", "ticks"),
            new EffectTwist("flees", "at_pm"),
            new EffectTwist("late_arrivals", "at_tick"),
            new EffectTwist("dragonfire", "interval", "damage_pm"),
            new EffectTwist("creeping_ice", "interval", "hexes", "slow_pm"),
            new EffectTwist("choking_smoke", "interval", "damage_pm"),
            new EffectTwist("rough_seas", "interval"),
            new EffectTwist("shadow_presence", "interval", "damage", "growth"),
            new EffectTwist("boss_phases", "reduction_pm"),
            new EffectTwist("fire_shield", "hits", "reduction_pm", "down_ticks"),
            new EffectTwist("ranged_weakness", "reduction_pm"));

        public static bool Exists(string id) => ById.ContainsKey(id);
        public static Twist Get(string id) => ById.TryGetValue(id, out var t) ? t : throw new KeyNotFoundException($"Twist '{id}' is not registered");

        private static Dictionary<string, Twist> Build(params Twist[] twists)
        {
            var d = new Dictionary<string, Twist>(StringComparer.Ordinal);
            foreach (var t in twists) d.Add(t.Id, t);
            return d;
        }
    }

    /// <summary>A twist that is only a combat effect. Its units go along as numbers: "unit_0", "star_0", ... (see <see cref="TwistUnits"/>).</summary>
    public sealed class EffectTwist : Twist
    {
        public override string Id { get; }
        public override string[] Needs { get; }
        public EffectTwist(string id, params string[] needs) { Id = id; Needs = needs; }

        public override void OnSetup(CampaignRun run, TwistDef d, CombatSetup setup)
        {
            var values = TwistUnits.With(d.Values, d.Units, run);
            if (d.Holder == null) setup.AddEffect(d.V("foes") != 0 ? 1 : 0, new EffectRef(Id, values));
            else
                foreach (var foe in setup.Teams[1])
                    if (foe.UnitId == d.Holder) setup.AddEffect(1, new EffectRef(Id, values, 1, foe));
        }
    }

    /// <summary>Effects only take numbers, so units are passed as their index in the data, plus how strong foes are in this round.</summary>
    public static class TwistUnits
    {
        public static ValueTable With(ValueTable values, List<PveUnit> units, CampaignRun run)
        {
            var t = new ValueTable();
            foreach (var key in values.Keys.OrderBy(k => k, StringComparer.Ordinal))
                t.Set(key, Enumerable.Range(0, values.Length(key)).Select(i => values.Get(key, i)).ToArray());
            if (units.Count == 0) return t;
            t.Set("unit", units.Select(u => run.Data.Unit(u.UnitId).Index).ToArray());
            t.Set("star", units.Select(u => u.Star).ToArray());
            t.Set("col", units.Select(u => u.Col).ToArray());
            t.Set("row", units.Select(u => u.Row).ToArray());
            t.Set("power_pm", new[] { run.PowerPm });
            return t;
        }
    }

    /// <summary>
    /// Units the story lends you. They take no board slot and can't be sold or benched, but you may move them.
    /// "protect": how many must survive, or the fight is lost. "mortal": who falls doesn't come back.
    /// Units whose ability is "fixture" (a torch, a cart) stand still.
    /// </summary>
    public sealed class GuestsTwist : Twist
    {
        public override string Id => "guests";
        public override void OnPlanning(CampaignRun run, TwistDef d, Game g, Player p) => run.Lend(d, d.Units);

        public override void OnSetup(CampaignRun run, TwistDef d, CombatSetup setup)
        {
            if (d.V("protect") > 0) setup.AddEffect(0, new EffectRef("protect", TwistUnits.With(d.Values, d.Units, run)));
        }

        public override void AfterFight(CampaignRun run, TwistDef d, bool won)
        {
            if (d.V("mortal") != 0 && won) run.BuryGuests(d);
        }
    }

    /// <summary>
    /// The player picks one of several answers during planning (the first one if they don't).
    /// "once": an answer can be picked only once. "keep": its effect stays for the rest of the chapter.
    /// An answer can lend units, switch on a combat effect, give gold, or replace the round's foes by its own army.
    /// Its items are found when the round is won.
    /// </summary>
    public sealed class ChoiceTwist : Twist
    {
        public override string Id => "choice";

        public override void OnSetup(CampaignRun run, TwistDef d, CombatSetup setup)
        {
            foreach (var o in d.Options)
                if (o.Effect != null && run.HasEffectNow(d, o))
                    setup.AddEffect(o.Values.Has("foes") ? 1 : 0, new EffectRef(o.Effect, TwistUnits.With(o.Values, new List<PveUnit>(), run)));
        }
    }

    /// <summary>You find several treasures and can carry one ("items"): the same offer as a favor's, taken with "pick_item". Not repeated when a round is tried again.</summary>
    public sealed class TreasuresTwist : Twist
    {
        public override string Id => "treasures";
        public override void OnPlanning(CampaignRun run, TwistDef d, Game g, Player p)
        {
            if (!run.Retrying) p.ItemOffers.Add(d.Items.ToList());
        }
    }

    /// <summary>Some hexes on your side can't be used ("cells").</summary>
    public sealed class ClosedHexesTwist : Twist
    {
        public override string Id => "closed_hexes";
        public override bool CellOpen(TwistDef d, int col, int row) => !d.Cells.Contains((col, row));
    }

    /// <summary>You fight for another god each round ("gods", one per round). Your units stay; the shop and your god's power change.</summary>
    public sealed class PatronChangesTwist : Twist
    {
        public override string Id => "patron_changes";
        public override void OnPlanning(CampaignRun run, TwistDef d, Game g, Player p)
        {
            if (d.Gods.Count > 0) p.Patron = d.Gods[Math.Min(run.Round, d.Gods.Count - 1)];
        }
    }

    /// <summary>Several gods send their units to your shop ("gods").</summary>
    public sealed class AllianceTwist : Twist { public override string Id => "alliance"; }

    public sealed class NoShopTwist : Twist
    {
        public override string Id => "no_shop";
        public override bool ShopOpen(TwistDef d) => false;
    }

    /// <summary>Only units costing at most "max_cost" take part; the rest wait outside. Your champion always comes along.</summary>
    public sealed class LightUnitsTwist : Twist
    {
        public override string Id => "light_units";
        public override string[] Needs => new[] { "max_cost" };
        public override bool CanFight(TwistDef d, OwnedUnit u) => u.IsGuest || u.IsHero || u.Def.Cost <= d.V("max_cost");
    }

    /// <summary>Foes in columns from "from_col" on are hidden during planning.</summary>
    public sealed class HiddenFoesTwist : Twist
    {
        public override string Id => "hidden_foes";
        public override string[] Needs => new[] { "from_col" };
        public override bool Hides(TwistDef d, PveUnit foe) => foe.Col >= d.V("from_col");
    }

    /// <summary>You see the next army a round ahead.</summary>
    public sealed class ScoutingTwist : Twist
    {
        public override string Id => "scouting";
        public override bool Scouts => true;
    }
}
