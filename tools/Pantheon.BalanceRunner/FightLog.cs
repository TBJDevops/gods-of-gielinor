using System.Text;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;

/// <summary>Plays bot games like <see cref="GameRunner"/> and writes down every fight between players: both boards, and who won.</summary>
sealed class FightLog
{
    private sealed class Totals { public long Fights, Dealt, Taken, Healed, Kills, Survived; public double Share; }

    private readonly StreamWriter _out;
    private readonly Dictionary<(string unit, int star), Totals> _units = new();

    public FightLog(string file)
    {
        _out = new StreamWriter(file);
        // A side is: patron|power tier|champion|champion tier|level|favors|traits|units (id*star*items)
        _out.Write("seed,round,stage,ghost,score_a,ticks,a,b\n");
    }

    public Game Run(GameData data, ulong seed, int? players)
    {
        var game = new Game(data, seed, players);
        var bots = game.Players.Select(p => new Bot(p.Id, seed)).ToList();
        foreach (var b in bots) b.PickPatron(game);
        game.StartGame();
        var lines = new StringBuilder();
        var units = new Dictionary<(string, int), Totals>();
        while (game.Phase == GamePhase.Planning)
        {
            while (game.Exchange != null)
                foreach (int id in game.Exchange.Waiting) bots[id].PickFromExchange(game);
            foreach (var b in bots) b.Plan(game);
            int stage = game.Stage;
            var sides = game.Players.Select(p => p.Alive ? Side(data, p) : "").ToList();
            var round = game.EndPlanning();
            if (round.Pve) continue;
            foreach (var f in round.Fights)
            {
                string score = f.Winner == f.PlayerA ? "1" : f.Winner == -2 ? "0.5" : "0";
                // A ghost is the board its owner fought with this round; one who is already out has none.
                if (sides[f.PlayerA] != "" && sides[f.PlayerB] != "")
                    lines.Append($"{seed},{round.Round},{stage},{(f.Ghost ? 1 : 0)},{score},{f.Ticks},{sides[f.PlayerA]},{sides[f.PlayerB]}\n");
                if (f.Result != null) Count(f.Result, units);
            }
        }
        lock (_out)
        {
            _out.Write(lines);
            foreach (var (key, t) in units) Add(_units, key, t);
        }
        return game;
    }

    private static string Side(GameData data, Player p)
    {
        var board = p.Board.ToList();
        var traits = data.Traits.Select(t => (t.Id, tier: t.TierFor(p.TraitCount(board, t.Id)))).Where(t => t.tier > 0);
        return string.Join("|", p.Patron, p.GodPowerTier, p.Champion?.Id ?? "", p.Tier, p.Level,
            string.Join(" ", p.Favors.Select(f => f.Def.Id)),
            string.Join(" ", traits.Select(t => $"{t.Id}:{t.tier}")),
            string.Join(" ", board.Select(u => $"{u.Def.Id}*{u.Star}*{string.Join("+", u.Items.Select(i => i.Id))}")));
    }

    private static void Count(CombatResult result, Dictionary<(string, int), Totals> units)
    {
        var report = FightReport.Of(result);
        var team = new long[2];
        foreach (var r in report) team[r.Team] += r.Dealt;
        var alive = result.Survivors.Select(u => u.Id).ToHashSet();
        foreach (var r in report)
            Add(units, (r.UnitId, r.Star), new Totals
            {
                Fights = 1, Dealt = r.Dealt, Taken = r.Taken, Healed = r.Healed, Kills = r.Kills,
                Survived = alive.Contains(r.Id) ? 1 : 0, Share = team[r.Team] == 0 ? 0 : (double)r.Dealt / team[r.Team],
            });
    }

    private static void Add(Dictionary<(string, int), Totals> all, (string, int) key, Totals t)
    {
        if (!all.TryGetValue(key, out var sum)) all[key] = sum = new Totals();
        sum.Fights += t.Fights; sum.Dealt += t.Dealt; sum.Taken += t.Taken; sum.Healed += t.Healed;
        sum.Kills += t.Kills; sum.Survived += t.Survived; sum.Share += t.Share;
    }

    public void Finish(string damageFile)
    {
        _out.Dispose();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        using var w = new StreamWriter(damageFile);
        w.Write("unit,star,fights,dealt,taken,healed,kills,survived_pct,damage_share_pct\n");
        foreach (var ((unit, star), t) in _units.OrderBy(x => x.Key.unit, StringComparer.Ordinal).ThenBy(x => x.Key.star))
        {
            double n = t.Fights;
            w.Write(string.Create(inv, $"{unit},{star},{t.Fights},{t.Dealt / n:0.0},{t.Taken / n:0.0},{t.Healed / n:0.0},{t.Kills / n:0.000},{100 * t.Survived / n:0.0},{100 * t.Share / n:0.00}\n"));
        }
    }
}
