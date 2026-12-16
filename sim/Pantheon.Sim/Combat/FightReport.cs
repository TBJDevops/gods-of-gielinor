using System.Collections.Generic;

namespace Pantheon.Sim.Combat
{
    /// <summary>What one unit did in a fight. <see cref="Id"/> is its id in the event log.</summary>
    public sealed class UnitReport
    {
        public int Id;
        public int Team;
        public string UnitId = "";
        public int Star;
        /// <summary>Damage dealt after resistances, by type, including what shields took.</summary>
        public int Physical, Magic, True;
        /// <summary>Damage taken after resistances, including what its shields took.</summary>
        public int Taken;
        /// <summary>The part of it that its shields took.</summary>
        public int Shielded;
        /// <summary>Health it restored, to itself and to others.</summary>
        public int Healed;
        public int Kills;

        public int Dealt => Physical + Magic + True;
    }

    /// <summary>Adds up a fight's event log per unit (damage from gods, traits without a source and sudden death belongs to nobody).</summary>
    public static class FightReport
    {
        public static List<UnitReport> Of(CombatResult result)
        {
            var rows = new List<UnitReport>();
            foreach (var u in result.Units) rows.Add(new UnitReport { Id = u.Id, Team = u.Team, UnitId = u.Def.Id, Star = u.Star });
            foreach (var e in result.Events)
            {
                var src = e.Src is int s ? rows[s - 1] : null;
                var dst = e.Dst is int d ? rows[d - 1] : null;
                int amount = e.Amount ?? 0;
                switch (e.Type)
                {
                    case "damage":
                        dst!.Taken += amount;
                        dst.Shielded += e.Shielded ?? 0;
                        if (src == null) break;
                        if (e.Kind == "physical") src.Physical += amount;
                        else if (e.Kind == "magic") src.Magic += amount;
                        else src.True += amount;
                        break;
                    case "heal":
                        if (src != null) src.Healed += amount;
                        break;
                    case "death":
                        if (src != null) src.Kills++;
                        break;
                }
            }
            return rows;
        }
    }
}
