using System.Text.RegularExpressions;
using Pantheon.Sim.Abilities;
using Pantheon.Sim.Campaign;
using Pantheon.Sim.Data;
using Pantheon.Sim.Traits;

// Lets the bot play campaign chapters over many seeds and prints how often it finishes them.
// Usage: dotnet run -c Release --project tools/Pantheon.CampaignRunner -- [--runs N] [--seed S] [--only <campaign or chapter id>] [--difficulty adventurer|legend]
//        [--rounds]   shows where lives are lost
//        [--tune]     finds power_pm of every round (a steady climb inside the chapter), then power_pm and legend_pm of the chapter for its target,
//                     and writes them into data/campaigns/*.json. Do this after units or rules have changed. Nothing else is needed:
//                     it uses 100 runs per step if --runs isn't given, checks its result with 300 new seeds and lists what still needs a look.
// Exit code: 0 fine, 1 broken data, 2 a chapter is out of bounds (Legend below 3%, Adventurer below 50%, or a third star nobody got).
// Adventurer targets fall through a campaign (docs/12-campaign.md); the bot is a simple player, so people do better.

int runs = 0;
ulong seed = 1;
string only = "", difficulty = "";
bool showRounds = false, tune = false;
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--runs": runs = int.Parse(args[++i]); break;
        case "--seed": seed = ulong.Parse(args[++i]); break;
        case "--only": only = args[++i]; break;
        case "--difficulty": difficulty = args[++i]; break;
        case "--rounds": showRounds = true; break;
        case "--tune": tune = true; break;
    }
}

if (runs == 0) runs = tune ? 100 : 200;
const int checkRuns = 300;
var clock = System.Diagnostics.Stopwatch.StartNew();
var problems = new List<string>();

int[] adventurerTargets = { 85, 80, 76, 72, 68, 64 };
const int tutorialTarget = 95, legendTarget = 7, legendLeast = 3, adventurerLeast = 50;

string dir = GameData.FindDataDirectory(AppContext.BaseDirectory);
var data = GameData.LoadFromDirectory(dir);
var errors = data.Validate(AbilityRegistry.Exists, TraitRegistry.Exists);
if (errors.Count > 0)
{
    foreach (var e in errors) Console.Error.WriteLine("Data error: " + e);
    return 1;
}

CampaignRun[] PlayAll(CampaignDef c, ChapterDef ch, string d, int n, ulong from)
{
    var result = new CampaignRun[n];
    Parallel.For(0, n, i => result[i] = CampaignPlayer.Play(data, c, ch, d, from + (ulong)i));
    return result;
}

double Finished(CampaignDef c, ChapterDef ch, string d) => 100.0 * PlayAll(c, ch, d, runs, seed).Count(r => r.Won) / runs;

// Stronger foes mean fewer wins, so the right strength can be found by halving.
int Search(int lo, int hi, double target, Func<int, double> finished)
{
    while (hi - lo > 10)
    {
        int mid = (lo + hi) / 2;
        if (finished(mid) >= target) lo = mid; else hi = mid;
    }
    return (lo + hi) / 2 / 5 * 5;
}

foreach (var c in data.Campaigns)
{
    var chapters = c.Chapters.Where(x => only == "" || only == c.Id || only == x.Id).ToList();
    if (chapters.Count == 0) continue;
    Console.WriteLine($"\n{c.Name} ({c.Id})");
    Console.WriteLine($"  {"chapter",-28} {"power",6} {"adventurer",11} {"lives lost",11} {"tries",6} {"challenge",10} {"3 stars",8} {"level",6}   {"legend",6} {"won",6}");
    foreach (var ch in chapters)
    {
        if (tune)
        {
            int index = c.Chapters.IndexOf(ch);
            ch.PowerPm = 1000;
            for (int r = 0; r < ch.Rounds.Count; r++)
            {
                // Share of players who lose this round at least once, climbing to the boss.
                bool tutorial = c.Order == 1 && index == 0;
                double hard = tutorial ? 1 + 3.0 * r : r == ch.Rounds.Count - 1 ? 45 : 4 + 22.0 * r / (ch.Rounds.Count - 2);
                int round = r;
                ch.Rounds[r].PowerPm = Search(300, tutorial && r < 2 ? 1000 : 3000, 100 - hard, p =>
                {
                    ch.Rounds[round].PowerPm = p;
                    var results = new CampaignRun[runs];
                    Parallel.For(0, runs, i => results[i] = CampaignPlayer.Play(data, c, ch, Difficulties.Adventurer, seed + (ulong)i, round + 1));
                    var reached = results.Where(x => x.Round >= round).ToList();
                    return 100.0 * reached.Count(x => x.LostIn[round] == 0) / Math.Max(1, reached.Count);
                });
            }
            // A chapter always starts with the same army, so its first fights tip over suddenly: leave some room there.
            for (int r = 0; r < ch.Rounds.Count / 2; r++) ch.Rounds[r].PowerPm = ch.Rounds[r].PowerPm * 92 / 100;
            ch.PowerPm = Search(300, c.Order == 1 && index == 0 ? 1000 : 3000, c.Order == 1 && index == 0 ? tutorialTarget : adventurerTargets[index], p => { ch.PowerPm = p; return Finished(c, ch, Difficulties.Adventurer); });
            ch.LegendPm = Search(1000, 2500, legendTarget, p => { ch.LegendPm = p; return Finished(c, ch, Difficulties.Legend); });
            // One life is hard enough where much is left to luck. If even the same armies are too much for it, the whole chapter is.
            // Checked with more seeds of its own: a few per cent of 100 runs is mostly noise.
            while (ch.PowerPm > 300 && 100.0 * PlayAll(c, ch, Difficulties.Legend, checkRuns, seed + 50000).Count(r => r.Won) / checkRuns < legendTarget - 1)
                if (ch.LegendPm >= 1010) ch.LegendPm -= 10; else ch.PowerPm -= 10;
            string path = Path.Combine(dir, "campaigns", c.Id + ".json"), text = File.ReadAllText(path);
            int at = text.IndexOf($"\"id\": \"{ch.Id}\"", text.IndexOf("\"chapters\": ["));
            // In the file the chapter's own power_pm comes first, then one for each round.
            int no = 0;
            text = text[..at] + new Regex("\"legend_pm\": \\d+").Replace(new Regex("\"power_pm\": \\d+").Replace(text[at..],
                _ => $"\"power_pm\": {(no++ == 0 ? ch.PowerPm : ch.Rounds[no - 2].PowerPm)}", ch.Rounds.Count + 1), $"\"legend_pm\": {ch.LegendPm}", 1);
            File.WriteAllText(path, text);
        }
        var a = difficulty == Difficulties.Legend ? Array.Empty<CampaignRun>() : PlayAll(c, ch, Difficulties.Adventurer, tune ? checkRuns : runs, tune ? seed + 100000 : seed);
        var l = difficulty == Difficulties.Adventurer ? Array.Empty<CampaignRun>() : PlayAll(c, ch, Difficulties.Legend, tune ? checkRuns : runs, tune ? seed + 100000 : seed);
        string Pct(CampaignRun[] rs, Func<CampaignRun, bool> f) => rs.Length == 0 ? "-" : (100.0 * rs.Count(f) / rs.Length).ToString("0") + "%";
        string Avg(CampaignRun[] rs, Func<CampaignRun, double> f) => rs.Length == 0 ? "-" : rs.Average(f).ToString("0.0");
        Console.WriteLine($"  {ch.Id,-28} {ch.PowerPm,6} {Pct(a, r => r.Won),11} {Avg(a, r => r.LivesLost),11} {Avg(a, r => r.Round + (r.Won ? 1 : 0) + r.LivesLost),6} {Pct(a.Where(r => r.Won).ToArray(), r => r.Stars[2]),10} {Pct(a, r => r.Stars.All(s => s)),8} {Avg(a, r => r.Player.Level),6}   {ch.LegendPm,6} {Pct(l, r => r.Won),6}");
        double Share(CampaignRun[] rs, Func<CampaignRun, bool> f) => 100.0 * rs.Count(f) / rs.Length;
        if (l.Length > 0 && Share(l, r => r.Won) < legendLeast) problems.Add($"{ch.Id}: Legend won by {Share(l, r => r.Won):0.0}%");
        if (a.Length > 0 && Share(a, r => r.Won) < adventurerLeast) problems.Add($"{ch.Id}: Adventurer won by {Share(a, r => r.Won):0}%");
        // The bot never saves, so a challenge about gold is tried by one that stops spending near the end.
        bool reached = a.Concat(l).Any(r => r.Stars[2]);
        if (!reached && ch.Challenge.Id == "treasure")
        {
            int saved = Enumerable.Range(0, checkRuns).AsParallel().Count(i => CampaignPlayer.Play(data, c, ch, Difficulties.Adventurer, seed + (ulong)i, saveFrom: ch.Rounds.Count - 2).Stars[2]);
            Console.WriteLine($"      saving in the last two rounds: third star in {100.0 * saved / checkRuns:0}% of runs");
            reached = saved > 0;
        }
        if (a.Length > 0 && !reached) problems.Add($"{ch.Id}: nobody got the third star ({ch.Challenge.Text})");
        if (showRounds)
            foreach (var (name, rs) in new[] { ("adventurer", a), ("legend", l) })
                if (rs.Length > 0)
                    Console.WriteLine($"      {name}: lives lost per round " + string.Join("  ", Enumerable.Range(0, ch.Rounds.Count).Select(r => $"{r + 1}:{rs.Sum(x => x.LostIn[r]) / (double)rs.Length:0.00}")));
    }
}
Console.WriteLine($"\n{clock.Elapsed.TotalMinutes:0.0} minutes." + (problems.Count == 0 ? " Every chapter is within bounds." : " Needs a look:"));
foreach (var p in problems) Console.WriteLine("  " + p);
return problems.Count == 0 ? 0 : 2;
