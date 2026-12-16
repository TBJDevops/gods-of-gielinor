using System;
using System.Collections.Generic;
using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Traits
{
    /// <summary>
    /// Behavior for one trait. Numbers come from traits.json via <see cref="ActiveEffect.V"/>; code only decides how they apply.
    /// The hooks are those of every <see cref="CombatEffect"/>.
    /// </summary>
    public abstract class TraitBehavior : CombatEffect { }

    /// <summary>All implemented trait behaviors. Explicit list (no reflection) so it works under Unity IL2CPP.</summary>
    public static class TraitRegistry
    {
        private static readonly Dictionary<string, CombatEffect> ById = EffectRegistry.Build(
            // Domains
            new HolyLightTrait(),
            new ChaosTrait(),
            new WarfareTrait(),
            new ShadowTrait(),
            new TempestTrait(),
            // Classes
            new KnightTrait(),
            new BruteTrait(),
            new BerserkerTrait(),
            new RangerTrait(),
            new RogueTrait(),
            new MageTrait(),
            new PriestTrait(),
            new CommanderTrait(),
            new BeastTrait(),
            new SlayerTrait(),
            // Kin
            new HumanTrait(),
            new DemonTrait(),
            new GoblinoidTrait(),
            new GiantTrait(),
            new WingedTrait(),
            new UndeadTrait(),
            new MahjarratTrait(),
            // Factions
            new DragonkinTrait(),
            new WildernessTrait(),
            new VarrockTrait(),
            new MorytaniaTrait(),
            new FremennikTrait(),
            new KharidianTrait(),
            new TzhaarTrait(),
            new ElvesTrait(),
            new DwarvesTrait(),
            new GnomesTrait());

        public static CombatEffect? Find(string id) => ById.TryGetValue(id, out var b) ? b : null;
        public static bool Exists(string id) => ById.ContainsKey(id);
    }

    /// <summary>Effects a team brings besides its traits (<see cref="CombatSetup.Effects"/>): god powers, champion kits and favors.</summary>
    public static class EffectRegistry
    {
        private static readonly Dictionary<string, CombatEffect> ById = Build(
            new SaradominPower(),
            new ZamorakPower(),
            new BandosPower(),
            new ZarosPower(),
            new ArmadylPower(),
            new KhazardChallenge(),
            new MontaiBallista(),
            new SecondWind(),
            new PrayerGroup());

        static EffectRegistry()
        {
            foreach (var e in Campaign.CampaignEffect.All()) ById.Add(e.Id, e);
        }

        public static bool Exists(string id) => ById.ContainsKey(id);
        public static CombatEffect Get(string id) =>
            ById.TryGetValue(id, out var e) ? e : throw new KeyNotFoundException($"Effect '{id}' is not registered");

        internal static Dictionary<string, CombatEffect> Build(params CombatEffect[] effects)
        {
            var d = new Dictionary<string, CombatEffect>(StringComparer.Ordinal);
            foreach (var e in effects) d.Add(e.Id, e);
            return d;
        }
    }
}
