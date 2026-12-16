using System.Collections.Generic;
using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Data
{
    public enum ItemKind
    {
        /// <summary>Half an item: gives its stat, and two of them make a combined item.</summary>
        Component,
        Combined,
        /// <summary>Its holder also counts for a god's domain.</summary>
        Symbol,
        /// <summary>Used on a unit instead of held: takes its items off.</summary>
        Sack,
    }

    /// <summary>One item from data/items.json.</summary>
    public sealed class ItemDef
    {
        public string Id = "";
        public string Name = "";
        public ItemKind Kind;
        /// <summary>The two components it is made of (combined items only).</summary>
        public List<string> Recipe = new List<string>();
        /// <summary>Everything it adds to its holder's stats. A combined item includes both components'.</summary>
        public List<StatBonus> Stats = new List<StatBonus>();
        /// <summary>Combined items: who wants it most, as a hint for players and bots ("fighter", "caster", "tank"), best first.</summary>
        public List<string> GoodOn = new List<string>();
        /// <summary>Symbols: the domain the holder counts for.</summary>
        public string? Domain;
        /// <summary>What it does besides its stats, for players. See <see cref="Describe.Item"/>.</summary>
        public string Text = "";
        public ValueTable Values = new ValueTable();

        public override string ToString() => Id;
    }

    /// <summary>Items and their limits, from data/items.json.</summary>
    public sealed class ItemsConfig
    {
        public int UnitSlots = 3;
        public int InventorySlots = 10;
        public List<ItemDef> All = new List<ItemDef>();

        public ItemDef Get(string id) => Find(id) ?? throw new KeyNotFoundException($"Unknown item '{id}'");
        public ItemDef? Find(string id) => All.Find(i => i.Id == id);
        public List<ItemDef> Of(ItemKind kind) => All.FindAll(i => i.Kind == kind);

        /// <summary>What two components make, or null if they aren't two components.</summary>
        public ItemDef? Combine(ItemDef a, ItemDef b) =>
            a.Kind != ItemKind.Component || b.Kind != ItemKind.Component ? null
                : All.Find(i => i.Kind == ItemKind.Combined && (i.Recipe[0] == a.Id && i.Recipe[1] == b.Id || i.Recipe[0] == b.Id && i.Recipe[1] == a.Id));
    }
}
