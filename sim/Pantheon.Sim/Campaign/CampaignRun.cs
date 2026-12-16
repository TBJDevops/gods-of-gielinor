using System;
using System.Collections.Generic;
using System.Linq;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Core;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;

namespace Pantheon.Sim.Campaign
{
    /// <summary>One attempt at a chapter: the <see cref="GameScript"/> that gives a normal <see cref="Game"/> its rounds, lives and twists.</summary>
    public sealed class CampaignRun : GameScript
    {
        public GameData Data { get; }
        public CampaignDef Campaign { get; }
        public ChapterDef Chapter { get; }
        public string Difficulty { get; }
        public bool Legend => Difficulty == Difficulties.Legend;

        /// <summary>0-based.</summary>
        public int Round { get; private set; }
        public RoundDef Now => Chapter.Rounds[Math.Min(Round, Chapter.Rounds.Count - 1)];
        public int MaxLives => Legend ? Campaign.LegendLives : Campaign.Lives;
        public int Lives { get; private set; }
        public bool Won { get; private set; }
        /// <summary>True while the current round is being tried again.</summary>
        public bool Retrying { get; private set; }
        public override bool Finished => Won || Lives <= 0;
        public Player Player { get; private set; } = null!;

        // What the stars need to know
        public int LivesLost { get; private set; }
        /// <summary>Lives lost in each round.</summary>
        public int[] LostIn { get; }
        /// <summary>New shops paid for.</summary>
        public int Rerolls { get; private set; }
        public int Sales { get; private set; }
        public int GuestsFallen { get; private set; }
        public int UnitsFallen { get; private set; }
        public int BossTicks { get; private set; }
        public int BossSurvivors { get; private set; }
        public List<OwnedUnit> BossBoard { get; private set; } = new List<OwnedUnit>();

        /// <summary>The latest fight with its log.</summary>
        public CombatResult? LastFight => _game.History.Count == 0 ? null : _game.History[_game.History.Count - 1].Fights[0].Result;

        private Game _game = null!;

        public CampaignRun(GameData data, CampaignDef campaign, ChapterDef chapter, string difficulty)
        {
            Data = data;
            Campaign = campaign;
            Chapter = chapter;
            LostIn = new int[chapter.Rounds.Count];
            Difficulty = difficulty;
            Lives = MaxLives;
            Economy = (data.Economy ?? throw new InvalidOperationException("economy.json is not loaded")).Copy();
            Economy.BaseIncome = chapter.Income;
        }

        // ---------------- The game's rounds ----------------

        public override EconomyConfig Economy { get; }
        /// <summary>"2-5": chapter 2, round 5.</summary>
        public override string RoundName => $"{Campaign.Chapters.IndexOf(Chapter) + 1}-{Math.Min(Round, Chapter.Rounds.Count - 1) + 1}";
        public override int Stage => Chapter.Stage + Round / 3;
        public override int RoundInStage => 1 + Round % 3 * 2;

        /// <summary>How strong foes are in this round, in per-mille.</summary>
        public int PowerPm => Pm.Of(Pm.Of(Chapter.PowerPm, Now.PowerPm), Legend ? Chapter.LegendPm : 1000);

        public override void OnStart(Game g)
        {
            _game = g;
            var p = Player = g.Players[0];
            p.Hp = Lives;
            p.Patron = Chapter.Patron;
            p.Level = Chapter.Level;
            p.Gold = Chapter.Gold;
            foreach (var u in Chapter.Units) g.AddUnit(p, Data.Unit(u.UnitId), u.Star, false, u.Col, u.Row).Items.AddRange(u.Items);
            foreach (var gift in Chapter.Items) g.GiveItem(p, gift.Item ?? g.DrawComponent(p));
            if (Chapter.Champion != null) g.ChooseChampion(p, Data.Champion(Chapter.Champion));
            if (p.Champion != null) SetTier(p);
        }

        private void SetTier(Player p)
        {
            p.Tier = Chapter.ChampionTier;
            p.Renown = p.Tier == 3 ? Economy.RenownForMaster : p.Tier == 2 ? Economy.RenownForVeteran : 0;
            if (p.Hero != null) p.Hero.Star = p.Tier;
        }

        public override void OnPlanning(Game g)
        {
            _choices.Clear();
            foreach (var (u, _, _) in _guests) { Player.Units.Remove(u); Player.GuestSlots--; }
            _guests.Clear();

            ClearClosedHexes(g);
            foreach (var t in Active) TwistRegistry.Get(t.Id).OnPlanning(this, t, g, Player);
            foreach (var t in Choices)
                if (t.V("keep") != 0)
                    foreach (var o in t.Options)
                        if (_picked.Contains((t, o))) Lend(t, o.Guests, 100 * (t.Options.IndexOf(o) + 1));

            if (Player.Champion == null && Player.ChampionOffer.Count == 0 && Round + 1 >= Chapter.ChampionRound)
                Player.ChampionOffer.AddRange(Chapter.ChampionOffer);
            if (Round + 1 == Chapter.FavorRound && !Retrying) g.OfferFavors(Player, Chapter.FavorTier, new List<FavorDef>());
        }

        public override void OnSold(Player p) => Sales++;
        public override void OnPaidReroll(Player p) => Rerolls++;

        private void ClearClosedHexes(Game g)
        {
            foreach (var u in Player.Board.Where(u => !CellOpen(u.Col, u.Row)).ToList())
                (u.Col, u.Row) = Game.FreeBoardCell(Player, u.Row, CellOpen);
        }

        public override int Income(Game g, Player p) =>
            (Retrying ? Campaign.RetryGold : 0) + (g.RoundNumber == 1 ? 0 : Chapter.Income + g.Interest(p));

        /// <summary>Whoever didn't choose gets the first answer.</summary>
        public override void BeforeFight(Game g, Player p)
        {
            foreach (var t in Choices.ToList()) if (PickedNow(t) == null) Choose(t, Available(t).FirstOrDefault()?.Id ?? "");
        }

        public override void OnSetup(Game g, Player p, CombatSetup setup)
        {
            foreach (var foe in Foes(Round))
            {
                var def = Data.Unit(foe.UnitId);
                var place = new Placement(foe.UnitId, foe.Star, foe.Col, foe.Row);
                Strengthen(place, def, foe.Star, PowerPm);
                place.Items.AddRange(foe.Items);
                setup.Teams[1].Add(place);
            }
            setup.AddEffect(0, new EffectRef("fixtures", new ValueTable()));
            foreach (var t in Active) TwistRegistry.Get(t.Id).OnSetup(this, t, setup);
            _fought = p.Board.Where(CanFight).OrderBy(u => u.InstanceId).ToList();
        }

        internal static void Strengthen(Placement place, UnitDef def, int star, int powerPm)
        {
            int more = powerPm - 1000;
            place.With(StatKind.MaxHp, Pm.Of(Pm.Of(def.Stats.Hp, CombatRules.StarMultiplierPm[star - 1]), more))
                .With(StatKind.AttackDamage, Pm.Of(Pm.Of(def.Stats.AttackDamage, CombatRules.StarMultiplierPm[star - 1]), more))
                .With(StatKind.AbilityPowerPm, more);
        }

        private List<OwnedUnit> _fought = new List<OwnedUnit>();

        public override void AfterFight(Game g, Player p, FightRecord fight, CombatSetup setup)
        {
            bool won = fight.Winner == p.Id;
            Loot = null;
            var r = fight.Result!;
            _fellGuests.Clear();
            for (int i = 0; i < _fought.Count; i++)
            {
                // Units are numbered in turn: one of ours, one of theirs (see CombatSim).
                var after = r.Units[i + Math.Min(i, setup.Teams[1].Count)];
                if (after.Alive) continue;
                if (_fought[i].IsGuest) { _fellGuests.Add(_fought[i]); if (won) GuestsFallen++; }
                else if (won) UnitsFallen++;
            }
            foreach (var t in Active.ToList()) TwistRegistry.Get(t.Id).AfterFight(this, t, won);

            if (!won)
            {
                Lives--;
                LivesLost++;
                LostIn[Round]++;
                p.Hp = Lives;
                Retrying = true;
                // An answer given for a lost round can be given again.
                foreach (var pick in _choices) _picked.Remove(pick);
                return;
            }
            Retrying = false;
            Loot = new LootRecord { PlayerId = p.Id, Gold = Now.Gold };
            foreach (var gift in Now.Items.Concat(Choices.SelectMany(t => PickedNow(t)?.Items ?? new List<ItemGift>()))) Loot.Items.Add(gift.Item ?? g.DrawComponent(p));
            p.Gold += Loot.Gold;
            foreach (var item in Loot.Items) g.GiveItem(p, item);
            if (Loot.Gold == 0 && Loot.Items.Count == 0) Loot = null;
            if (Round == Chapter.Rounds.Count - 1)
            {
                BossTicks = fight.Ticks;
                BossBoard = _fought;
                BossSurvivors = r.Survivors.Count(u => u.Team == 0);
                Won = true;
            }
            else Round++;
        }

        // ---------------- Twists ----------------

        public IEnumerable<TwistDef> Active => Chapter.Twists.Where(t => t.ActiveIn(Round + 1));

        public override bool ShopOpen => Active.All(t => TwistRegistry.Get(t.Id).ShopOpen(t));
        public override bool CellOpen(int col, int row) => Active.All(t => TwistRegistry.Get(t.Id).CellOpen(t, col, row));
        public override bool CanFight(OwnedUnit u) => Active.All(t => TwistRegistry.Get(t.Id).CanFight(t, u));
        public override bool SoldByPatron(Game g, Player p, UnitDef u)
        {
            var alliance = Active.FirstOrDefault(t => t.Id == "alliance");
            return alliance == null ? base.SoldByPatron(g, p, u) : alliance.Gods.Contains(g.Data.GodOfUnit(u) ?? "");
        }

        /// <summary>The army of a round, as the player's choices left it.</summary>
        public List<PveUnit> Foes(int round)
        {
            if (round == Round)
                foreach (var t in Choices)
                    if (PickedNow(t)?.Army.Count > 0) return PickedNow(t)!.Army;
            return Chapter.Rounds[round].Units;
        }

        public bool Hides(PveUnit foe) => Active.Any(t => TwistRegistry.Get(t.Id).Hides(t, foe));
        public bool Scouts => Active.Any(t => TwistRegistry.Get(t.Id).Scouts);

        // Guests: the unit, and which one of which twist it is
        private readonly List<(OwnedUnit unit, TwistDef twist, int index)> _guests = new List<(OwnedUnit, TwistDef, int)>();
        private readonly List<OwnedUnit> _fellGuests = new List<OwnedUnit>();
        private readonly List<(TwistDef twist, int index)> _buried = new List<(TwistDef, int)>();

        internal void Lend(TwistDef t, List<PveUnit> units, int firstIndex = 0)
        {
            for (int i = 0; i < units.Count; i++)
            {
                if (_buried.Contains((t, firstIndex + i))) continue;
                var u = units[i];
                _guests.Add((_game.AddUnit(Player, Data.Unit(u.UnitId), u.Star, true, u.Col, u.Row), t, firstIndex + i));
            }
        }

        internal void BuryGuests(TwistDef t)
        {
            foreach (var (u, twist, index) in _guests)
                if (twist == t && _fellGuests.Contains(u)) _buried.Add((t, index));
        }

        // Choices: answers given this round, and all answers so far
        private readonly List<(TwistDef twist, TwistOption option)> _choices = new List<(TwistDef, TwistOption)>();
        private readonly List<(TwistDef twist, TwistOption option)> _picked = new List<(TwistDef, TwistOption)>();

        public IEnumerable<TwistDef> Choices => Active.Where(t => t.Id == "choice");

        public TwistOption? PickedNow(TwistDef t) => _choices.Find(c => c.twist == t).option;

        public IEnumerable<TwistOption> Available(TwistDef t) =>
            t.Options.Where(o => PickedNow(t) == o || t.V("once") == 0 && t.V("keep") == 0 || !_picked.Contains((t, o)));

        internal bool HasEffectNow(TwistDef t, TwistOption o) => PickedNow(t) == o || t.V("keep") != 0 && _picked.Contains((t, o));

        /// <summary>Answers one of the round's choices; can be changed until the fight starts.</summary>
        public ActionError Choose(string optionId)
        {
            foreach (var t in Choices)
                if (t.Options.Exists(o => o.Id == optionId)) return Choose(t, optionId);
            return ActionError.NotOffered;
        }

        private ActionError Choose(TwistDef t, string optionId)
        {
            var option = Available(t).FirstOrDefault(o => o.Id == optionId);
            if (option == null) return ActionError.NotOffered;
            int first = 100 * (t.Options.IndexOf(option) + 1);
            var old = PickedNow(t);
            if (old == option) return ActionError.None;
            if (old != null && Player.Gold < old.Gold) return ActionError.NotEnoughGold; // already spent
            if (old != null)
            {
                int oldFirst = 100 * (t.Options.IndexOf(old) + 1);
                foreach (var g in _guests.Where(g => g.twist == t && g.index / 100 * 100 == oldFirst).ToList())
                {
                    Player.Units.Remove(g.unit);
                    Player.GuestSlots--;
                    _guests.Remove(g);
                }
                Player.Gold -= old.Gold;
                _choices.Remove((t, old));
                _picked.Remove((t, old));
            }
            _choices.Add((t, option));
            _picked.Add((t, option));
            Player.Gold += option.Gold;
            Lend(t, option.Guests, first);
            return ActionError.None;
        }

        // ---------------- Stars ----------------

        /// <summary>Finished · no life lost · the challenge.</summary>
        public bool[] Stars => new[] { Won, Won && LivesLost == 0, Won && Challenges.Met(this) };

        internal int TraitTierAtBoss(string traitId) =>
            Data.HasTrait(traitId) ? Data.Trait(traitId).TierFor(Player.TraitCount(BossBoard, traitId)) : 0;
    }
}
