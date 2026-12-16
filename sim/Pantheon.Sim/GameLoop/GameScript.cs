using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.GameLoop
{
    /// <summary>
    /// Replaces the normal rounds of a <see cref="Game"/>: one human seat, scripted enemies and a story's own rules.
    /// Everything else (shop, levels, board, combat) is the normal game. The campaign implements it
    /// (<see cref="Campaign.CampaignRun"/>); a normal game has none.
    /// </summary>
    public abstract class GameScript
    {
        /// <summary>Used instead of economy.json (usually a changed copy of it).</summary>
        public abstract EconomyConfig Economy { get; }
        public abstract string RoundName { get; }
        /// <summary>What the normal game's stage would be about now (bots level by it).</summary>
        public abstract int Stage { get; }
        public abstract int RoundInStage { get; }
        public abstract bool Finished { get; }

        /// <summary>Before the first round: patron, champion, level, gold and units.</summary>
        public abstract void OnStart(Game g);
        /// <summary>At the start of each planning phase, before income and the shop.</summary>
        public abstract void OnPlanning(Game g);
        public abstract int Income(Game g, Player p);
        /// <summary>When planning is over, before the player's board is read.</summary>
        public virtual void BeforeFight(Game g, Player p) { }
        /// <summary>Adds the enemy army and the round's twists. The player's own side (team 0) is already there.</summary>
        public abstract void OnSetup(Game g, Player p, CombatSetup setup);
        public abstract void AfterFight(Game g, Player p, FightRecord fight, CombatSetup setup);

        /// <summary>What the last fight left behind, already given to the player; shown with the round's result. Null: nothing.</summary>
        public LootRecord? Loot { get; protected set; }
        public virtual void OnSold(Player p) { }
        /// <summary>The player paid for a new shop (free ones don't count).</summary>
        public virtual void OnPaidReroll(Player p) { }

        public virtual bool ShopOpen => true;
        public virtual bool CellOpen(int col, int row) => true;
        public virtual bool CanFight(OwnedUnit u) => true;
        /// <summary>True for god units that turn up in the shop as if they were the patron's.</summary>
        public virtual bool SoldByPatron(Game g, Player p, UnitDef u) => g.Data.GodOfUnit(u) == p.Patron;
    }
}
