using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;

namespace Pantheon.Sim.Samples
{
    /// <summary>Fixed boards for the demo, golden replay tests and (later) client playback testing.</summary>
    public static class SampleBoards
    {
        /// <summary>Six Saradomin units against six of Zamorak. Both sides reach their Domain's top tier.</summary>
        public static CombatSetup SaradominVsZamorak(ulong seed) => new CombatSetup(seed)
            // Saradomin: front line, then casters and ranger behind (col, row; row 0 = front)
            .Add(0, "saradomin_knight", 2, 3, 0)
            .Add(0, "justiciar_zachariah", 1, 2, 0)
            .Add(0, "starlight", 1, 5, 1)
            .Add(0, "abbot_langley", 1, 3, 2)
            .Add(0, "saradomin_priest", 1, 2, 3)
            .Add(0, "saradomin_ranger", 2, 4, 3)
            // Zamorak
            .Add(1, "bloodveld", 2, 3, 0)
            .Add(1, "tstanon_karlak", 1, 4, 0)
            .Add(1, "imp", 2, 1, 1)
            .Add(1, "zamorak_monk", 1, 3, 2)
            .Add(1, "zakln_gritch", 1, 2, 3)
            .Add(1, "zamorak_ranger", 2, 4, 3);

        /// <summary>Bandos against Zaros with both gods' powers: shields, pushes, stuns, shades and every ancient spell.</summary>
        public static CombatSetup BandosVsZaros(GameData data, ulong seed) => new CombatSetup(seed)
            .Add(0, "hobgoblin", 2, 2, 0)
            .Add(0, "cyclops", 2, 4, 0)
            .Add(0, "general_graardor", 1, 3, 0)
            .Add(0, "sergeant_strongstack", 1, 5, 0)
            .Add(0, "sergeant_steelwill", 1, 2, 3)
            .Add(0, "sergeant_grimspike", 1, 4, 3)
            .AddEffect(0, new EffectRef("bandos", data.God("bandos")!.Values))
            .Add(1, "zaros_warrior", 2, 2, 0)
            .Add(1, "blood_reaver", 2, 4, 0)
            .Add(1, "nex", 1, 3, 0)
            .Add(1, "glacies", 1, 3, 1)
            .Add(1, "fumus", 1, 2, 3)
            .Add(1, "cruor", 1, 4, 3)
            .AddEffect(1, new EffectRef("zaros", data.God("zaros")!.Values));
    }
}
