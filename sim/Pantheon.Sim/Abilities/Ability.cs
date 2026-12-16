using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;

namespace Pantheon.Sim.Abilities
{
    /// <summary>
    /// Behavior for one unit ability. Numbers come from the unit's JSON (<see cref="CombatUnit.AbilityValue"/>, per star).
    /// Abilities resolve instantly when cast. The building blocks below keep each one short; they read their numbers from
    /// fixed keys ("damage", "heal", "stun_ticks", "slow_pm", ...) so data files look alike.
    /// </summary>
    public abstract class Ability
    {
        public abstract string Id { get; }
        public abstract void Cast(CombatSim sim, CombatUnit caster);

        /// <summary>Units cast once their target is in attack range. Abilities that jump to an enemy don't wait for that.</summary>
        public virtual bool FromAnywhere => false;

        /// <summary>When a unit with this ability falls.</summary>
        public virtual void OnDeath(CombatSim sim, CombatUnit unit) { }

        // ---------------- Who ----------------

        /// <summary>The caster's current target if alive, otherwise the nearest enemy.</summary>
        protected static CombatUnit? CurrentOrNearest(CombatSim sim, CombatUnit caster) =>
            caster.Target != null && caster.Target.Alive ? caster.Target : sim.NearestEnemy(caster);

        protected static List<CombatUnit> NearestEnemies(CombatSim sim, CombatUnit caster, int count) =>
            sim.Enemies(caster).OrderBy(e => Core.Hex.Distance(caster.Pos, e.Pos)).ThenBy(e => e.Id).Take(count).ToList();

        protected static CombatUnit? RandomEnemy(CombatSim sim, CombatUnit caster)
        {
            var enemies = sim.Enemies(caster);
            return enemies.Count == 0 ? null : enemies[sim.Rng.NextInt(enemies.Count)];
        }

        protected static CombatUnit? LowestHpEnemy(CombatSim sim, CombatUnit caster) =>
            sim.Enemies(caster).OrderBy(e => e.Hp).ThenBy(e => e.Id).FirstOrDefault();

        protected static CombatUnit? HealthiestEnemy(CombatSim sim, CombatUnit caster) =>
            sim.Enemies(caster).OrderByDescending(e => e.Hp).ThenBy(e => e.Id).FirstOrDefault();

        /// <summary>The enemy with the most other enemies around it.</summary>
        protected static CombatUnit? Crowd(CombatSim sim, CombatUnit caster, int radius) =>
            sim.Enemies(caster).OrderByDescending(e => Around(sim, e, radius).Count).ThenBy(e => e.Id).FirstOrDefault();

        /// <summary>A unit and those on its side within a few hexes of it.</summary>
        protected static List<CombatUnit> Around(CombatSim sim, CombatUnit center, int radius) =>
            sim.UnitsNear(center.Pos, radius, center.Team);

        /// <summary>Allies with the lowest HP% (the caster included).</summary>
        protected static List<CombatUnit> MostWounded(CombatSim sim, CombatUnit caster, int count) =>
            sim.Allies(caster).OrderBy(a => a.HpPm).ThenBy(a => a.Id).Take(count).ToList();

        // ---------------- What ----------------

        /// <summary>One of the ability's numbers with the caster's ability power: for damage, healing and shields.</summary>
        protected static int Power(CombatSim sim, CombatUnit caster, string key) => sim.WithAbilityPower(caster, caster.AbilityValue(key));

        /// <summary>Deals "damage"; returns what was dealt after resistances.</summary>
        protected int Hit(CombatSim sim, CombatUnit caster, CombatUnit target, DamageKind kind, string key = "damage", bool forceCrit = false) =>
            sim.DealDamage(caster, target, Power(sim, caster, key), kind, DamageSource.Ability, Id, forceCrit);

        /// <summary>Heals for "heal".</summary>
        protected void Heal(CombatSim sim, CombatUnit caster, CombatUnit ally) => sim.Heal(caster, ally, Power(sim, caster, "heal"), Id);

        /// <summary>Shields for "shield" during "duration".</summary>
        protected void Shield(CombatSim sim, CombatUnit caster, CombatUnit ally, Action<CombatSim>? onBreak = null) =>
            sim.AddShield(ally, Id, Power(sim, caster, "shield"), caster.AbilityValue("duration"), onBreak);

        /// <summary>"{key}_per_second" damage that ignores resistances, during "{key}_ticks". The key is the status' id unless given.</summary>
        protected static void DamageOverTime(CombatSim sim, CombatUnit caster, CombatUnit target, string status, string? key = null) =>
            sim.AddStatus(target, status, StatusKind.Bleed, Power(sim, caster, (key ?? status) + "_per_second"), caster.AbilityValue((key ?? status) + "_ticks"), caster);

        protected static void Stun(CombatSim sim, CombatUnit caster, CombatUnit target) =>
            sim.AddStatus(target, "stun", StatusKind.Stun, 0, caster.AbilityValue("stun_ticks"), caster);

        protected static void Root(CombatSim sim, CombatUnit caster, CombatUnit target) =>
            sim.AddStatus(target, "root", StatusKind.Root, 0, caster.AbilityValue("root_ticks"), caster);

        protected static void Silence(CombatSim sim, CombatUnit caster, CombatUnit target) =>
            sim.AddStatus(target, "silence", StatusKind.Silence, 0, caster.AbilityValue("silence_ticks"), caster);

        /// <summary>Attacks slower by "slow_pm".</summary>
        protected static void Slow(CombatSim sim, CombatUnit caster, CombatUnit target) =>
            sim.AddStatus(target, "slow", StatusKind.AttackSpeed, -caster.AbilityValue("slow_pm"), caster.AbilityValue("slow_ticks"), caster);

        /// <summary>Deals "weaken_pm" less damage.</summary>
        protected static void Weaken(CombatSim sim, CombatUnit caster, CombatUnit target) =>
            sim.AddStatus(target, "weaken", StatusKind.DamageAmp, -caster.AbilityValue("weaken_pm"), caster.AbilityValue("weaken_ticks"), caster);

        /// <summary>Loses "sunder_pm" of its armor.</summary>
        protected static void Sunder(CombatSim sim, CombatUnit caster, CombatUnit target) =>
            sim.AddStatus(target, "sunder", StatusKind.ArmorShred, caster.AbilityValue("sunder_pm"), caster.AbilityValue("sunder_ticks"), caster);

        /// <summary>Enemies within "taunt_radius" must fight the caster.</summary>
        protected static void Taunt(CombatSim sim, CombatUnit caster)
        {
            foreach (var e in sim.UnitsNear(caster.Pos, caster.AbilityValue("taunt_radius"), 1 - caster.Team))
                sim.AddStatus(e, "taunt", StatusKind.Taunt, 0, caster.AbilityValue("taunt_ticks"), caster);
        }
    }

    /// <summary>All implemented abilities. Explicit list (no reflection) so it works under Unity IL2CPP.</summary>
    public static class AbilityRegistry
    {
        private static readonly Dictionary<string, Ability> ById = Build(
            // Saradomin
            new HolyShield(),
            new BlessedArrow(),
            new SaradominStrike(),
            new UnicornCharge(),
            new ZealotsSlam(),
            new MonasteryBlessing(),
            new HolyRoar(),
            new LightOfSaradomin(),
            // Zamorak
            new BloodFrenzy(),
            new UnholyVolley(),
            new ImpAmbush(),
            new DarkPrayer(),
            new DemonicBarrage(),
            new InfernalCommand(),
            new Hellfire(),
            new PrayerSmash(),
            // Bandos
            new WarCry(),
            new GodsMercy(),
            new HeavyBlow(),
            new CyclopsStomp(),
            new WitheringCurse(),
            new Flurry(),
            new SkewerShot(),
            new GeneralsSlam(),
            // Zaros
            new DeathlessWard(),
            new BloodBite(),
            new SmokeBarrage(),
            new ShadowBarrage(),
            new BloodBarrage(),
            new IceBarrage(),
            new JudgementOfZaros(),
            new AncientMagicks(),
            // Armadyl
            new GuardiansOath(),
            new PiercingBolt(),
            new WingBuffet(),
            new Updraft(),
            new HowlingGale(),
            new DeathFromAbove(),
            new FeatherStorm(),
            new Whirlwind(),
            // Neutral
            new HerbalBrew(),
            new Pickpocket(),
            new Reassemble(),
            new BattleRage(),
            new MossySlam(),
            new SlayersDart(),
            new OldTricks(),
            new DarkCore(),
            // Vannaka and followers
            new SlayersCleave(),
            new PetrifyingGaze(),
            new SlayerSupplies(),
            new StoneSkin(),
            new SlayerTactics(),
            new FoulStench(),
            new BeastCharge(),
            // General Khazard and followers
            new WarlordsFury(),
            new CloseRanks(),
            new VenomousSting(),
            new ClubSwing(),
            new RallyingBlow(),
            new SavagePounce(),
            new HazeelsRite(),
            // Dharok and followers
            new WretchedStrength(),
            new StickyWeb(),
            new Corruption(),
            new Defiler(),
            new TaintedBolts(),
            new Infestation(),
            new BlightedAura(),
            // Commander Montai and followers
            new HoldTheLine(),
            new SplitShot(),
            new PeckAndRun(),
            new Entangle(),
            new Decoy(),
            new AncientWisdom(),
            new Withdraw(),
            // Lucien and followers
            new StaffOfArmadyl(),
            new DirtyFighting(),
            new Enfeeble(),
            new WallOfFire(),
            new StolenSecrets(),
            new BlackGuard(),
            new TormentedFire(),
            // Dragonkin
            new GrowthSpurt(),
            new RunicDischarge(),
            new DragonkinFire(),
            new DeadlyFirebomb(),
            // Wilderness
            new TeleBlock(),
            new RainOfKnowledge(),
            new CallistosRoar(),
            new PrimalChaos(),
            // Varrock
            new ShieldWall(),
            new EssenceTeleport(),
            new CaptainsOrders(),
            new RoyalDecree(),
            // Morytania
            new Rend(),
            new BloodTithe(),
            new Darkness(),
            new CrimsonTornadoes(),
            // Fremennik
            new GloryStrike(),
            new SpineVolley(),
            new TrialOfCombat(),
            new ToastToTheFallen(),
            // Kharidian Desert
            new Sandstorm(),
            new ScarabSwarm(),
            new HopAndShoot(),
            new KalphiteBarbs(),
            // TzHaar
            new ObsidianRing(),
            new ObsidianMaul(),
            new MoltenBlessing(),
            new JadsWrath(),
            // Elves
            new LongShot(),
            new CrystalHalberd(),
            new CrystalSong(),
            new CrystalTornadoes(),
            // Dwarves
            new DwarvenSteel(),
            new HaveAKebab(),
            new WhirlingAxe(),
            new FireAtWill(),
            new GraniteShot(),
            // Gnomes
            new HitAndHide(),
            new BlurberrySpecial(),
            new PassAndTackle(),
            new RootsOfTheGrandTree(),
            // Monsters
            new NoAbility(),
            new GoblinRage(),
            new DarkCurse(),
            new CowKick(),
            new Gnaw(),
            new GustOfWind(),
            new SpiderBite(),
            new GroundPound(),
            new RockThrow(),
            new DemonFireball(),
            new AbyssalLeap(),
            new DragonBreath(),
            new Burrow(),
            new SoulLeech());

        public static bool Exists(string id) => ById.ContainsKey(id);

        public static Ability Get(string id) =>
            ById.TryGetValue(id, out var a) ? a : throw new KeyNotFoundException($"Ability '{id}' is not registered");

        private static Dictionary<string, Ability> Build(params Ability[] abilities)
        {
            var d = new Dictionary<string, Ability>(StringComparer.Ordinal);
            foreach (var a in abilities) d.Add(a.Id, a);
            foreach (var a in CampaignAbilities.All()) d.Add(a.Id, a);
            return d;
        }
    }
}
