using Pantheon.Server;

// Usage: dotnet run --project server/Pantheon.Server -- [--port 5080] [--data path] [--fill-wait-ms 15000] [--planning-ms 60000]
//        --host: many matches for the platform, settings from the environment (see HostApp)
//        --match: one match for the platform, config on standard input (see MatchApp)
var options = new ServerOptions();
bool match = false, host = false;
for (int i = 0; i < args.Length; i++)
{
    string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
    switch (args[i])
    {
        case "--match": match = true; break;
        case "--host": host = true; break;
        case "--port": options.Port = int.Parse(Next()); break;
        case "--data": options.DataDir = Next(); break;
        case "--fill-wait-ms": options.FillWaitMs = int.Parse(Next()); break;
        case "--planning-ms": options.Lobby.PlanningMs = int.Parse(Next()); break;
        default: Console.Error.WriteLine($"Unknown option {args[i]}"); return 2;
    }
}
if (host) return await HostApp.Run(options.DataDir);
if (match) return await MatchApp.Run(options.DataDir);

var app = ServerApp.Build(options);
Console.WriteLine($"Pantheon server listening on ws://localhost:{options.Port}/ws");
app.Run();
return 0;
