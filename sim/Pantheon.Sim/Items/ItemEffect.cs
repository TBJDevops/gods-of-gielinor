using System.Collections.Generic;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Traits;

namespace Pantheon.Sim.Items
{
    /// <summary>
    /// What one combined item does in a fight, for the unit that holds it. Numbers come from items.json; the sim applies its stats.
    /// A unit with two of the same item has two effects, but a status refreshes instead of stacking.
    /// </summary>
    public abstract class ItemEffect : CombatEffect
    {
        protected static CombatUnit Holder(ActiveEffect t) => t.Members[0];

        protected static bool IsAttackBy(CombatUnit holder, Hit hit) => hit.Source == holder && hit.From == DamageSource.Attack;
        protected static bool IsAttackBy(CombatUnit holder, DamageInfo info) => info.Source == holder && info.From == DamageSource.Attack;

        /// <summary>Shows a one-off effect to the players.</summary>
        protected void Show(CombatSim sim, ActiveEffect t, CombatUnit? on = null) =>
            sim.Emit(new CombatEvent { Type = "item_proc", Src = Holder(t).Id, Dst = on?.Id, Ability = Id });

        protected void HealHolder(CombatSim sim, ActiveEffect t, int amount) => sim.Heal(Holder(t), Holder(t), amount, Id);
    }

    /// <summary>All item effects. Explicit list (no reflection) so it works under Unity IL2CPP.</summary>
    public static class ItemRegistry
    {
        private static readonly Dictionary<string, CombatEffect> ById = EffectRegistry.Build(
            // Weapons
            new ArmadylGodsword(),
            new AbyssalWhip(),
            new BandosGodsword(),
            new Voidwaker(),
            new DharoksGreataxe(),
            new SaradominGodsword(),
            new OsmumtensFang(),
            new ToxicBlowpipe(),
            new CrystalBow(),
            new TwistedBow(),
            new ZaryteCrossbow(),
            new ToragsHammers(),
            new VeracsFlail(),
            new GuthansWarspear(),
            new ScytheOfVitur(),
            // Magic
            new StaffOfTheDead(),
            new HarmonisedStaff(),
            new EldritchStaff(),
            new AncestralRobes(),
            new SanguinestiStaff(),
            new TumekensShadow(),
            new KodaiWand(),
            new TomeOfFire(),
            new OccultNecklace(),
            // Armour and supplies
            new BerserkerRing(),
            new DinhsBulwark(),
            new JusticiarArmour(),
            new ArcaneSpiritShield(),
            new ElysianSpiritShield(),
            new SpectralSpiritShield(),
            new RingOfLife(),
            new SerpentineHelm(),
            new SaradominBrew(),
            new PhoenixNecklace(),
            new AmuletOfBloodFury(),
            new SuperRestore());

        /// <summary>The effect of an item, or null: components and symbols have none.</summary>
        public static CombatEffect? Find(string id) => ById.TryGetValue(id, out var e) ? e : null;
    }
}
