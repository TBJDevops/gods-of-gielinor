using Pantheon.Platform;

// Usage: dotnet run --project server/Pantheon.Platform -- [--Platform:Port=5100] [--Platform:MaxMatches=20] ...   (see PlatformOptions)
//        --backup FILE    copies the database, also while the platform is running, and exits
//        --restore FILE   puts such a copy in its place and exits; stop the platform first
int command = Array.FindIndex(args, a => a is "--backup" or "--restore");
if (command >= 0 && command + 1 >= args.Length) { Console.Error.WriteLine(args[command] + " needs a file name"); return 2; }
var rest = command < 0 ? args : args.Where((_, i) => i != command && i != command + 1).ToArray();
var options = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(rest).Build()
    .GetSection("Platform").Get<PlatformOptions>(b => b.ErrorOnUnknownConfiguration = true) ?? new PlatformOptions();

// Hosting platforms say here where they expect the public API.
if (int.TryParse(Environment.GetEnvironmentVariable("PORT"), out int port)) options.Port = port;

if (command >= 0)
{
    var file = args[command + 1];
    if (args[command] == "--backup") Store.Backup(options.DatabasePath, file);
    else Store.Restore(file, options.DatabasePath);
    Console.WriteLine(args[command] == "--backup" ? $"Copied {options.DatabasePath} to {file}" : $"{options.DatabasePath} is now {file}");
    return 0;
}

var app = PlatformApp.Build(options);
Console.WriteLine($"Pantheon platform listening on http://{options.Bind}:{options.Port} (internal: {options.InternalPort}), state in {options.StateDir}");
app.Run();
return 0;
