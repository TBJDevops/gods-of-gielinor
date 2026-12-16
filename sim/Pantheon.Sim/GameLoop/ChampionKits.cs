using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.GameLoop
{
    /// <summary>
    /// What only one champion does, between fights. The part that works in combat is a <see cref="CombatEffect"/> with the same id
    /// (Traits/ChampionEffects.cs). Numbers are under "kit" in champions.json, one per champion tier.
    /// </summary>
    public abstract class ChampionKit
    {
        public abstract string Id { get; }

        /// <summary>When the champion is chosen and at the start of every planning phase after that.</summary>
        public virtual void OnPlanning(Game g, Player p) { }

        public virtual void AfterCombat(Game g, Player p, bool won, CombatResult result, int team) { }

        protected static int V(Player p, string key) => p.Champion!.KitValues.Get(key, p.Tier - 1);
    }

    /// <summary>One kit per champion. Explicit list (no reflection) so it works under Unity IL2CPP.</summary>
    public static class ChampionKits
    {
        private static readonly Dictionary<string, ChampionKit> ById = Build(
            new VannakaKit(),
            new KhazardKit(),
            new DharokKit(),
            new MontaiKit(),
            new LucienKit());

        public static bool Exists(string id) => ById.ContainsKey(id);
        public static ChampionKit Get(string id) => ById[id];

        private static Dictionary<string, ChampionKit> Build(params ChampionKit[] kits)
        {
            var d = new Dictionary<string, ChampionKit>(StringComparer.Ordinal);
            foreach (var k in kits) d.Add(k.Id, k);
            return d;
        }
    }

    /// <summary>Slayer tasks: each round brings new ones, and every completed task makes Vannaka stronger for good.</summary>
    public sealed class VannakaKit : ChampionKit
    {
        public override string Id => "vannaka";

        public static bool KnowsTask(string id) => id == "win_combat" || id == "slay" || id == "endure" || id == "hunt";

        public override void OnPlanning(Game g, Player p)
        {
            p.ActiveSlayerTasks.Clear();
            var options = p.Champion!.SlayerTasks.ToList();
            while (options.Count > 0 && p.ActiveSlayerTasks.Count < V(p, "tasks"))
            {
                int i = g.Rng.NextInt(options.Count);
                p.ActiveSlayerTasks.Add(options[i]);
                options.RemoveAt(i);
            }
        }

        public override void AfterCombat(Game g, Player p, bool won, CombatResult result, int team)
        {
            var hero = result.Units.First(u => u.Team == team && u.Def.Id == p.Champion!.HeroUnit);
            foreach (var task in p.ActiveSlayerTasks)
            {
                bool done = task.Id switch
                {
                    "win_combat" => won,
                    "slay" => result.KillsBy(team) >= task.Count,
                    "endure" => result.Survivors.Contains(hero),
                    "hunt" => result.Events.Any(e => e.Type == "death" && e.Src == hero.Id),
                    _ => false,
                };
                if (!done) continue;
                p.SlayerTasksCompleted++;
                p.HeroBonusHp += V(p, "hp");
                p.HeroBonusAttackDamage += V(p, "ad");
            }
            p.ActiveSlayerTasks.Clear();
        }
    }

    /// <summary>All of it happens in combat: see KhazardChallenge.</summary>
    public sealed class KhazardKit : ChampionKit
    {
        public override string Id => "general_khazard";
    }

    /// <summary>All of it happens in combat: see MontaiBallista.</summary>
    public sealed class MontaiKit : ChampionKit
    {
        public override string Id => "commander_montai";
    }

    /// <summary>The Barrows chest: every few fights a follower joins for free.</summary>
    public sealed class DharokKit : ChampionKit
    {
        public override string Id => "dharok";

        public override void AfterCombat(Game g, Player p, bool won, CombatResult result, int team)
        {
            if (++p.KitProgress < V(p, "fights")) return;
            p.KitProgress = 0;
            var options = g.UnlockedFollowers(p).Where(u => p.PrivatePool[u.Index] > 0).ToList();
            if (options.Count > 0) g.GiveUnit(p, options[g.Rng.NextInt(options.Count)]);
        }
    }

    /// <summary>The Staff of Armadyl: every enemy that falls makes Lucien's ability stronger for good.</summary>
    public sealed class LucienKit : ChampionKit
    {
        public override string Id => "lucien";

        public override void AfterCombat(Game g, Player p, bool won, CombatResult result, int team)
        {
            int kills = result.KillsBy(team);
            p.KitProgress += kills;
            p.HeroBonusAbilityPowerPm += kills * V(p, "power_pm");
        }
    }
}
