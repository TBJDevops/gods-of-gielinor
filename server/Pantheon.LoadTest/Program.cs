using System.Diagnostics;
using System.Globalization;
using Pantheon.Client.Net;
using Pantheon.LoadTest;

// Measures how much a match costs: starts matches full of simulated players on a running platform and samples its metrics.
// Usage: dotnet run -c Release --project server/Pantheon.LoadTest -- [--matches 5] [--seconds 300] [--hurry]
//        [--platform http://127.0.0.1:5100] [--metrics http://127.0.0.1:5101]
// The platform needs higher limits for this, as all players share one address: see docs/09-hosting.md.
string Arg(string name, string fallback) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback; }
int matches = int.Parse(Arg("--matches", "5")), seconds = int.Parse(Arg("--seconds", "300"));
string platform = Arg("--platform", "http://127.0.0.1:5100"), metrics = Arg("--metrics", "http://127.0.0.1:5101");
bool hurry = args.Contains("--hurry");
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
var players = new List<SimulatedPlayer>();
var failures = new List<string>();
int finished = 0;

async Task RunPlayer(int n)
{
    try
    {
        using var client = new PlatformClient(platform, new MemoryTokenStore());
        var profile = await client.CreateAccount("Load " + n);
        if (!profile.Ok) throw new InvalidOperationException("account: " + profile.Error);
        var match = await client.FindMatch(_ => { }, stop.Token);
        if (!match.Ok) throw new InvalidOperationException("queue: " + match.Error);
        using var player = new SimulatedPlayer(match.Value, "Load " + n, hurry, n);
        lock (players) players.Add(player);
        await player.Play(stop.Token);
        if (player.GameOver == null) throw new InvalidOperationException("connection: " + player.Connection.CloseReason);
        Interlocked.Increment(ref finished);
    }
    catch (OperationCanceledException) { }
    catch (Exception e) { lock (failures) failures.Add(e.Message); }
}

using var http = new HttpClient();
async Task<Dictionary<string, long>> ReadMetrics() =>
    (await http.GetStringAsync(metrics + "/metrics")).Split('\n').Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split(' '))
    .ToDictionary(p => p[0], p => long.Parse(p[1], CultureInfo.InvariantCulture));

var running = Enumerable.Range(0, matches * 8).Select(RunPlayer).ToList();
var all = Task.WhenAll(running);
var clock = Stopwatch.StartNew();
long lastCpu = 0, lastBytes = 0;
double lastTime = 0;
Console.WriteLine("seconds  matches  MB/match  CPU ms/s per match  KB/s per player");
while (!all.IsCompleted)
{
    await Task.WhenAny(all, Task.Delay(10000));
    var m = await ReadMetrics();
    long n = m["pantheon_matches_running"], cpu = m["pantheon_matches_cpu_milliseconds"], bytes;
    lock (players) bytes = players.Sum(p => p.Received);
    double now = clock.Elapsed.TotalSeconds;
    if (n > 0 && cpu >= lastCpu)
        Console.WriteLine($"{now,7:0}  {n,7}  {(m["pantheon_matches_memory_bytes"] >> 20) / (double)n,8:0}  {(cpu - lastCpu) / (now - lastTime) / n,18:0.0}  {(bytes - lastBytes) / 1024.0 / (now - lastTime) / (n * 8),15:0.0}");
    (lastCpu, lastBytes, lastTime) = (cpu, bytes, now);
}
Console.WriteLine($"{finished} of {matches * 8} players finished; {players.Sum(p => p.Received) / 1024.0 / Math.Max(1, players.Count):0} KB received each; failures: {(failures.Count == 0 ? "none" : string.Join("; ", failures.Distinct()))}");
return failures.Count == 0 ? 0 : 1;
