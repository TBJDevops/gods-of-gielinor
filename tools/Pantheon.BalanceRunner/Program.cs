using System.Globalization;
using System.Text;
using Pantheon.Sim.Abilities;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Pantheon.Sim.GameLoop;
using Pantheon.Sim.Samples;
using Pantheon.Sim.Traits;

// Runs many bot-only games and reports how patrons, units, traits and champions perform.
// Usage: dotnet run -c Release --project tools/Pantheon.BalanceRunner -- [--games N] [--seed S] [--out DIR] [--players N] [--threads N] [--fights]
// Writes players.csv, patrons.csv, units.csv, traits.csv, items.csv and favors.csv to DIR (default: balance-out) and prints a summary.
// --fights also writes fights.csv (both boards and the outcome of every fight between players) and damage.csv (what each unit did);
// tools/Pantheon.BalanceRunner/analyse.py turns them into the strength of each unit and trait on boards of equal worth.
// Bot games are a rough signal: bots play simply, so treat results as "what's obviously off", not final balance.

int games = 200;
ulong firstSeed = 1;
string outDir = "balance-out";
int? players = null;
int threads = Environment.ProcessorCount;
bool withFights = false;
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--games": games = int.Parse(args[++i]); break;
        case "--seed": firstSeed = ulong.Parse(args[++i]); break;
        case "--out": outDir = args[++i]; break;
        case "--players": players = int.Parse(args[++i]); break;
        case "--threads": threads = int.Parse(args[++i]); break;
        case "--fights": withFights = true; break;
    }
}

var data = GameData.LoadFromDirectory(GameData.FindDataDirectory(AppContext.BaseDirectory));
var errors = data.Validate(AbilityRegistry.Exists, TraitRegistry.Exists);
if (errors.Count > 0)
{
    foreach (var e in errors) Console.Error.WriteLine("Data error: " + e);
    return 1;
}

var watch = System.Diagnostics.Stopwatch.StartNew();
var results = new Game[games];
Directory.CreateDirectory(outDir);
var fightLog = withFights ? new FightLog(Path.Combine(outDir, "fights.csv")) : null;
Parallel.For(0, games, new ParallelOptions { MaxDegreeOfParallelism = threads }, i =>
{
    ulong seed = firstSeed + (ulong)i;
    results[i] = fightLog == null ? GameRunner.RunBotGame(data, seed, players) : fightLog.Run(data, seed, players);
    foreach (var f in results[i].History[^1].Fights) f.Result = null; // the last round's combat logs are large
});
fightLog?.Finish(Path.Combine(outDir, "damage.csv"));
watch.Stop();

// ---------- Collect rows ----------
var rows = new List<Row>();
for (int g = 0; g < games; g++)
    foreach (var p in results[g].Players)
        rows.Add(new Row(g, firstSeed + (ulong)g, p, ActiveTraits(data, p.FinalBoard)));

var inv = CultureInfo.InvariantCulture;
string F(double v) => v.ToString("0.00", inv);

// players.csv
var sb = new StringBuilder("game,seed,player,placement,patron,champion,tier,renown,slayer_tasks,level,final_round,board,traits,items,favors\n");
foreach (var r in rows)
    sb.Append($"{r.Game},{r.Seed},{r.P.Id},{r.P.Placement},{r.P.Patron},{r.P.Champion?.Id ?? ""},{r.P.Tier},{r.P.Renown},{r.P.SlayerTasksCompleted},{r.P.Level},{r.P.FinalRound}," +
              $"{string.Join(" ", r.P.FinalBoard.Select(b => $"{b.unitId}*{b.star}"))},{string.Join(" ", r.Traits.Select(t => $"{t.id}:{t.tier}"))},{string.Join(" ", r.P.FinalItems.Select(i => $"{i.unitId}/{i.itemId}"))},{string.Join(" ", r.P.Favors.Select(f => f.Def.Id))}\n");
File.WriteAllText(Path.Combine(outDir, "players.csv"), sb.ToString());

// Grouped stats: (key) → count, avg placement, top-4 %, win %
List<(string key, int n, double avg, double top4, double win)> Group(IEnumerable<(string key, Row r)> items) =>
    items.GroupBy(x => x.key)
         .Select(g => (g.Key, g.Count(), g.Average(x => (double)x.r.P.Placement),
                       100.0 * g.Count(x => x.r.P.Placement <= 4) / g.Count(),
                       100.0 * g.Count(x => x.r.P.Placement == 1) / g.Count()))
         .OrderBy(x => x.Item3).ToList();

void WriteGroup(string file, string header, List<(string key, int n, double avg, double top4, double win)> stats)
{
    var csv = new StringBuilder($"{header},count,avg_placement,top4_pct,win_pct\n");
    foreach (var s in stats) csv.Append($"{s.key},{s.n},{F(s.avg)},{F(s.top4)},{F(s.win)}\n");
    File.WriteAllText(Path.Combine(outDir, file), csv.ToString());
}

var patronStats = Group(rows.Select(r => (r.P.Patron!, r)));
var unitStats = Group(rows.SelectMany(r => r.P.FinalBoard.Select(b => b.unitId).Distinct().Select(u => (u, r))));
var traitStats = Group(rows.SelectMany(r => r.Traits.Select(t => ($"{t.id}:{t.tier}", r))));
var tierStats = Group(rows.Select(r => ($"tier{r.P.Tier}", r)));
WriteGroup("patrons.csv", "patron", patronStats);
WriteGroup("units.csv", "unit", unitStats);
WriteGroup("traits.csv", "trait_tier", traitStats);
// Whoever lasts longer has more items, so compare items with each other, not with the average place of 4.5.
var itemStats = Group(rows.SelectMany(r => r.P.FinalItems.Select(i => i.itemId).Distinct().Select(i => (i, r))));
var favorStats = Group(rows.SelectMany(r => r.P.Favors.Select(f => (f.Def.Id, r))));
WriteGroup("items.csv", "item", itemStats);
WriteGroup("favors.csv", "favor", favorStats);

// ---------- Summary ----------
int n = players ?? data.Economy!.Players;
Console.WriteLine($"{games} games × {n} bots in {watch.Elapsed.TotalSeconds:0.0}s. Average placement is {F((n + 1) / 2.0)} by definition.");
Console.WriteLine($"Average game length: {F(results.Average(g => g.History.Count))} rounds; last round reached: " +
                  string.Join(", ", results.GroupBy(g => g.History[^1].Round).OrderByDescending(x => x.Count()).Take(3).Select(x => $"{x.Key} ({x.Count()})")));
Console.WriteLine();
void Print(string title, IEnumerable<(string key, int n, double avg, double top4, double win)> stats)
{
    Console.WriteLine($"{title,-24} {"count",7} {"avg place",10} {"top4 %",8} {"win %",7}");
    foreach (var s in stats) Console.WriteLine($"  {s.key,-22} {s.n,7} {F(s.avg),10} {F(s.top4),8} {F(s.win),7}");
    Console.WriteLine();
}
Print("Patron", patronStats);
Print("Champion tier at end", tierStats);
Print("Trait:tier at end", traitStats);
Print("Unit on final board", unitStats);
Print("Item on final board", itemStats);
Print("Favor", favorStats);

// Monster rounds: how many players beat them. A boss should be a fight that can be lost, not a wall.
Console.WriteLine("Monster rounds            fights   won %   ended in time %   ticks");
foreach (var m in results.SelectMany(g => g.History).Where(h => h.Pve).GroupBy(h => h.Round + (h.Boss == null ? "" : " " + h.Boss)).OrderBy(m => m.Key, StringComparer.Ordinal))
{
    var fought = m.SelectMany(h => h.Fights).ToList();
    Console.WriteLine($"  {m.Key,-24} {fought.Count,5} {F(100.0 * fought.Count(f => f.Winner >= 0) / fought.Count),7} {F(100.0 * fought.Count(f => f.Winner != -2) / fought.Count),10} {F(fought.Average(f => f.Ticks)),14}");
}
Console.WriteLine("Bosses slain, in %, by god and champion");
for (int by = 0; by < 2; by++)
    Console.WriteLine("  " + string.Join("  ", results.SelectMany(g => g.History.Where(h => h.Boss != null).SelectMany(h => h.Fights).Select(f => (p: g.Players[f.PlayerA], won: f.Winner == f.PlayerA)))
        .GroupBy(x => (by == 0 ? x.p.Patron : x.p.Champion?.Id) ?? "none").OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} {100.0 * x.Count(y => y.won) / x.Count():0}")));
Console.WriteLine();

// The fixed M1 sample fight, as a quick check on raw unit balance.
int saradomin = 0, zamorak = 0;
for (ulong s = 1; s <= 1000; s++)
{
    var w = new CombatSim(data, SampleBoards.SaradominVsZamorak(s)).Run().Winner;
    if (w == 0) saradomin++; else if (w == 1) zamorak++;
}
Console.WriteLine($"Sample fight (all-Saradomin vs all-Zamorak, 1000 seeds): Saradomin {saradomin}, Zamorak {zamorak}, draws {1000 - saradomin - zamorak}");
Console.WriteLine($"CSV files written to {Path.GetFullPath(outDir)}");
return 0;

static List<(string id, int tier)> ActiveTraits(GameData data, List<(string unitId, int star)> board)
{
    var defs = board.Select(b => data.Unit(b.unitId)).ToList();
    var list = new List<(string, int)>();
    foreach (var t in data.Traits)
    {
        int count = defs.Where(d => d.AllTraits().Contains(t.Id)).Select(d => d.Id).Distinct().Count();
        int tier = t.TierFor(count);
        if (tier > 0) list.Add((t.Id, tier));
    }
    return list;
}

record Row(int Game, ulong Seed, Player P, List<(string id, int tier)> Traits);
