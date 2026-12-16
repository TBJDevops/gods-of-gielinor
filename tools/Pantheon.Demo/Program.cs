using Pantheon.Sim.Abilities;
using Pantheon.Sim.Combat;
using Pantheon.Sim.Data;
using Pantheon.Sim.Samples;
using Pantheon.Sim.Traits;

// M1 demo: a fixed Saradomin board fights a fixed Zamorak board and prints the event log.
// Usage: dotnet run --project tools/Pantheon.Demo -- [--seed N] [--json] [--sweep N]
//   --json      print the raw event log (JSON Lines)
//   --sweep N   run seeds 1..N and print win counts
//   --swap      put Zamorak on team 0 and Saradomin on team 1 (checks for side bias)

ulong seed = 42;
bool json = false;
int sweep = 0;
bool swap = false;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--seed" && i + 1 < args.Length) seed = ulong.Parse(args[++i]);
    else if (args[i] == "--json") json = true;
    else if (args[i] == "--sweep" && i + 1 < args.Length) sweep = int.Parse(args[++i]);
    else if (args[i] == "--swap") swap = true;
}

var data = GameData.LoadFromDirectory(GameData.FindDataDirectory(AppContext.BaseDirectory));
var errors = data.Validate(AbilityRegistry.Exists, TraitRegistry.Exists);
if (errors.Count > 0)
{
    Console.Error.WriteLine("Data errors:");
    foreach (var e in errors) Console.Error.WriteLine("  " + e);
    return 1;
}

if (sweep > 0)
{
    var wins = new int[3]; // Saradomin, Zamorak, draw
    long ticks = 0;
    for (ulong s = 1; s <= (ulong)sweep; s++)
    {
        var board = SampleBoards.SaradominVsZamorak(s);
        if (swap) board.Teams = new[] { board.Teams[1], board.Teams[0] };
        var r = new CombatSim(data, board).Run();
        int saradominTeam = swap ? 1 : 0;
        wins[r.Winner < 0 ? 2 : (r.Winner == saradominTeam ? 0 : 1)]++;
        ticks += r.Ticks;
    }
    Console.WriteLine($"{sweep} seeds: Saradomin {wins[0]}, Zamorak {wins[1]}, draws {wins[2]}; average length {ticks / (double)sweep / 20:0.0}s");
    return 0;
}

var setup = SampleBoards.SaradominVsZamorak(seed);
var result = new CombatSim(data, setup).Run();

if (json)
{
    Console.Write(result.ToJsonLines());
    return 0;
}

var names = new Dictionary<int, string>();
foreach (var e in result.Events.Where(e => e.Type == "spawn"))
    names[e.Src!.Value] = $"{data.Unit(e.Unit!).Name}{new string('*', e.Star!.Value)} [{(e.Team == 0 ? "Saradomin" : "Zamorak")}]";
string N(int? id) => id.HasValue && names.TryGetValue(id.Value, out var n) ? n : "the gods";

foreach (var e in result.Events)
{
    string time = $"{e.Tick / 20.0,5:0.00}s";
    string? line = e.Type switch
    {
        "spawn" => $"{N(e.Src)} enters at ({e.Col},{e.Row}) with {e.Amount} HP",
        "trait_active" => $"Team {(e.Team == 0 ? "Saradomin" : "Zamorak")}: {e.Trait} ({e.Count}) tier {e.Tier}",
        "leap" => $"{N(e.Src)} leaps to ({e.Col},{e.Row})",
        "dash" => $"{N(e.Src)} dashes to ({e.Col},{e.Row})",
        "cast" => $"{N(e.Src)} casts {e.Ability}",
        "damage" when e.Ability != null || e.Crit == true =>
            $"  {N(e.Src)} → {N(e.Dst)}: {e.Amount} {e.Kind}{(e.Crit == true ? " CRIT" : "")}{(e.Ability != null ? $" ({e.Ability})" : "")}",
        "heal" when e.Ability != "lifesteal" => $"  {N(e.Dst)} healed {e.Amount} ({e.Ability})",
        "shield" => $"  {N(e.Dst)} shielded for {e.Amount}",
        "death" => $"✝ {N(e.Dst)} falls{(e.Src.HasValue ? $" to {N(e.Src)}" : "")}",
        "combat_end" => e.Winner switch { 0 => "Saradomin wins", 1 => "Zamorak wins", _ => "Draw" },
        _ => null, // plain attacks, moves, statuses: use --json to see everything
    };
    if (line != null) Console.WriteLine($"{time}  {line}");
}

Console.WriteLine();
Console.WriteLine($"Seed {seed}: {result.Events.Count} events over {result.Ticks / 20.0:0.00}s. Survivors:");
foreach (var u in result.Survivors) Console.WriteLine($"  {N(u.Id)}: {u.Hp}/{u.MaxHp} HP");
return 0;
